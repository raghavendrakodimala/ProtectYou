using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.Documents;
using ProtectYou.Domain.Identity;
using ProtectYou.Domain.Policy;
using ProtectYou.Domain.RepairerNetwork;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Persistence;
using static ProtectYou.Api.IntegrationTests.Infrastructure.TestDatabase;
using DomainPolicy = ProtectYou.Domain.Policy.Policy;

namespace ProtectYou.Api.IntegrationTests.Migrations;

/// <summary>
/// Task T1.08: the mapped rows round-trip through the migrated schema of <c>protectyou_test</c> (design.md "Mapping
/// rules"): M-1 case-insensitive username uniqueness; M-3 proof (b) with every row, the policies included, written
/// through EF (F1 applied, migration <c>0002a</c>); M-8 closure columns per outcome and after a reopen; M-11 message
/// attachments; M-12 audit summaries. Each test works inside one transaction that it rolls back, so nothing is left.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class MappingRoundTripTests(TestDatabase database)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    // ---- M-1 -----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Usernames_are_unique_regardless_of_case()
    {
        await using var connection = await database.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync(Cancellation);
        const string insert = "insert into identity.users (id, username, display_name, role, password_hash) values (@id, @username, 'Adjuster A', 'Adjuster', 'not-a-hash')";

        // Generated, never a seeded name (design.md "Demo data in integration tests": class order is not fixed).
        var username = "m1." + Guid.NewGuid().ToString("N");
        await ExecuteAsync(connection, transaction, insert, ("id", Guid.NewGuid()), ("username", username));
        var duplicate = await Assert.ThrowsAsync<PostgresException>(() =>
            ExecuteAsync(connection, transaction, insert, ("id", Guid.NewGuid()), ("username", username.ToUpperInvariant())));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, duplicate.SqlState);
        Assert.Equal("ux_users_username", duplicate.ConstraintName);
        await transaction.RollbackAsync(Cancellation);
    }

    // ---- M-3 F1: ck_policies_sum_insured (code audit T1.08 D1; Task T1.08a) ------------------------------------

    private const string InsertPolicyholder = "insert into policy.policyholders (id, name) values (@id, 'Check Holder')";

    private const string InsertPolicy =
        "insert into policy.policies (id, policy_number, line, market, currency, inception_date, expiry_date, policyholder_id, "
        + "excess_amount, risk_kind, vehicle_registration, vehicle_make, vehicle_model, sum_insured_amount, sum_insured_currency) "
        + "values (@id, @number, 'Motor', 'IN', 'INR', @inception, @expiry, @holder, 0, 'Vehicle', 'CK 01 AB 0001', 'Maruti', 'Swift', "
        + "@amount, @sumCurrency)";

    [Theory]
    [InlineData(250000, null)]
    [InlineData(250000, "USD")]
    [InlineData(null, "INR")]
    public async Task The_sum_insured_check_rejects_a_currency_that_is_missing_or_differs(int? amount, string? sumCurrency)
    {
        var failure = await Assert.ThrowsAsync<PostgresException>(() => InsertPolicyAsync(amount, sumCurrency));

        Assert.Equal(PostgresErrorCodes.CheckViolation, failure.SqlState);
        Assert.Equal("ck_policies_sum_insured", failure.ConstraintName);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(250000, "INR")]
    public async Task The_sum_insured_check_accepts_no_sum_insured_or_one_in_the_policy_currency(int? amount, string? sumCurrency) =>
        await InsertPolicyAsync(amount, sumCurrency);

    /// <summary>
    /// Inserts a policyholder and a motor policy with constant parameterised SQL inside a transaction that is always
    /// rolled back, so nothing is left; only the two sum insured columns vary.
    /// </summary>
    private async Task InsertPolicyAsync(int? amount, string? sumCurrency)
    {
        await using var connection = await database.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync(Cancellation);
        try
        {
            var holderId = Guid.CreateVersion7();
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            await ExecuteAsync(connection, transaction, InsertPolicyholder, ("id", holderId));
            await ExecuteAsync(
                connection,
                transaction,
                InsertPolicy,
                ("id", Guid.CreateVersion7()),
                ("number", "CK-" + Guid.NewGuid().ToString("N")),
                ("inception", today.AddDays(-100)),
                ("expiry", today.AddDays(265)),
                ("holder", holderId),
                ("amount", amount is { } value ? (decimal)value : null),
                ("sumCurrency", sumCurrency));
        }
        finally
        {
            await transaction.RollbackAsync(Cancellation);
        }
    }

    // ---- Round trip through the migrated schema (M-3 proof (b), M-8, M-11, M-12) ------------------------------

    [Fact]
    public async Task Mapped_rows_round_trip_through_the_migrated_schema()
    {
        BusinessDefaultsSnapshot defaults;
        await using (var factory = new WorkbenchFactory(database))
        {
            defaults = factory.Services.GetRequiredService<IBusinessDefaults>().Current;
        }

        await using var connection = await database.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync(Cancellation);
        var scenario = new Scenario(defaults);

        await using (var writer = TestDatabase.CreateContext(connection, transaction))
        {
            await scenario.WriteAsync(writer, connection, transaction);
        }

        await using (var reader = TestDatabase.CreateContext(connection, transaction))
        {
            await scenario.AssertReadBackAsync(reader, connection, transaction);
        }

        await transaction.RollbackAsync(Cancellation);
    }

    /// <summary>
    /// Writes reference rows, claims driven through the Domain methods (Lodge, PickUp, SetReserve, Approve,
    /// RequestPayment, SendPayment, Close, Reopen), their audit events (summaries through the M-12 converter) and a
    /// message with two attachments (M-11), all through <see cref="WorkbenchDbContext"/>; then reads them back through a
    /// second context and checks the stored columns with SQL where the question is what the row holds.
    /// </summary>
    private sealed class Scenario(BusinessDefaultsSnapshot defaults)
    {
        private const string Reason = "Round-trip test reason text.";
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static readonly Currency Inr = new("INR");
        private static readonly MarketCode India = new("IN");

        private readonly DateTimeOffset now = DateTimeOffset.UtcNow;
        private readonly List<(AuditEvent Row, ClaimDomainEvent Event)> audit = [];
        private readonly Dictionary<Guid, int> versionsRecorded = [];

        private User adjusterUser = null!;
        private Actor adjuster = null!;
        private DomainPolicy policyWithoutSumInsured = null!;
        private DomainPolicy policyWithSumInsured = null!;
        private Repairer repairer = null!;
        private Claim settled = null!;
        private Claim declined = null!;
        private Claim withdrawn = null!;
        private Claim duplicate = null!;
        private Claim approval = null!;
        private ClosureDetails settledClosure = null!;
        private Payment payment = null!;
        private List<ReserveMovement> movements = null!;
        private Message message = null!;
        private List<Guid> attachedDocumentIds = null!;

        private CommandContext Ctx => new(now, DateOnly.FromDateTime(now.UtcDateTime), defaults);

        public async Task WriteAsync(WorkbenchDbContext writer, NpgsqlConnection connection, NpgsqlTransaction transaction)
        {
            WriteReferenceData(writer);
            await writer.SaveChangesAsync(Cancellation);

            var terms = policyWithoutSumInsured.ToTerms();

            // Settled, then reopened (M-8): reserve, payment with automatic excess, confirmation, release on close.
            settled = Lodge(terms);
            writer.Add(settled);
            await writer.SaveChangesAsync(Cancellation);
            await StepAsync(writer, settled, settled.PickUp(adjuster, Ctx));
            await StepAsync(writer, settled, settled.SetReserve(adjuster, CostType.Indemnity, "50000.00", Reason, Ctx));
            await StepAsync(writer, settled, settled.Approve(adjuster, terms, null, Ctx));
            var claimantId = settled.Claimant.Id;
            await StepAsync(writer, settled, settled.RequestPayment(
                adjuster,
                new PaymentInstruction(CostType.Indemnity, PayeeType.Claimant, claimantId, null, "20000.00", null),
                new PayeeInfo(PayeeType.Claimant, claimantId, India, null),
                terms,
                Ctx));
            await StepAsync(writer, settled, settled.SendPayment(adjuster, 1, "SIM-" + Guid.NewGuid().ToString("N"), null, terms, Ctx));
            await StepAsync(writer, settled, settled.Close(adjuster, new CloseRequest(ClosureOutcome.Settled, null, null, null, null), terms, null, Ctx));
            settledClosure = settled.Closure!;
            payment = Assert.Single(settled.Payments);
            movements = [.. settled.ReserveMovements];
            Assert.Contains(movements, m => m.Kind == ReserveMovementKind.Release);

            // The closed row holds the Settled closure before the reopen clears it.
            Assert.Equal(
                new string?[] { "Settled", null, null, null, null },
                await ClosureColumnsAsync(connection, transaction, settled.Id));
            await StepAsync(writer, settled, settled.Reopen(adjuster, Reason, Ctx));

            // One claim per other outcome (M-8: each outcome's columns).
            declined = await LodgeAndPickUpAsync(writer, terms);
            await StepAsync(writer, declined, declined.Close(
                adjuster, new CloseRequest(ClosureOutcome.Declined, "NotCovered", "The loss is not covered by this policy.", null, null), terms, null, Ctx));
            withdrawn = await LodgeAndPickUpAsync(writer, terms);
            await StepAsync(writer, withdrawn, withdrawn.Close(
                adjuster, new CloseRequest(ClosureOutcome.Withdrawn, null, null, "The claimant withdrew the claim.", null), terms, null, Ctx));
            duplicate = await LodgeAndPickUpAsync(writer, terms);
            var original = new DuplicateCandidate(settled.Id, settled.PolicyId, settled.Closure?.Outcome, settled.Number);
            await StepAsync(writer, duplicate, duplicate.Close(
                adjuster, new CloseRequest(ClosureOutcome.Duplicate, null, null, "Same loss as the original claim.", settled.Number.Value), terms, original, Ctx));

            // Stretch 2 (migration 0004): two payments over the INR threshold, one approved and one rejected, so the
            // decision money (threshold in force, amount at decision) is written with and without a value.
            var manager = new Actor(adjuster.UserId, "Round-trip manager", Role.Manager);
            approval = await LodgeAndPickUpAsync(writer, terms);
            await StepAsync(writer, approval, approval.SetReserve(adjuster, CostType.Indemnity, "2000000.00", Reason, Ctx));
            await StepAsync(writer, approval, approval.Approve(adjuster, terms, null, Ctx));
            var approvalClaimantId = approval.Claimant.Id;
            for (var i = 0; i < 2; i++)
            {
                await StepAsync(writer, approval, approval.RequestPayment(
                    adjuster,
                    new PaymentInstruction(CostType.Indemnity, PayeeType.Claimant, approvalClaimantId, null, "600000.00", null),
                    new PayeeInfo(PayeeType.Claimant, approvalClaimantId, India, null),
                    terms,
                    Ctx));
            }

            await StepAsync(writer, approval, approval.ApprovePayment(manager, 1, Ctx));
            await StepAsync(writer, approval, approval.RejectPayment(manager, 2, "The invoice does not match the estimate.", Ctx));

            // A message with two attachments (M-11, OwnsMany).
            var documents = new List<DocumentRecord>
            {
                Ok(DocumentRecord.Create(settled.Id, settled.Number, settled.Number.Value, DocumentType.Photo, new FileFacts("front.jpg", 1024, DetectedFileKind.Jpeg, "rt-" + Guid.NewGuid().ToString("N")), adjuster, Ctx)),
                Ok(DocumentRecord.Create(settled.Id, settled.Number, settled.Number.Value, DocumentType.RepairEstimate, new FileFacts("estimate.pdf", 2048, DetectedFileKind.Pdf, "rt-" + Guid.NewGuid().ToString("N")), adjuster, Ctx)),
            };
            writer.AddRange(documents);
            message = Ok(Message.CreateOutbound(settled.Id, settled.Market, repairer, "Please send the repair estimate.", adjuster, Ctx));
            message.AttachDocuments(documents, defaults);
            attachedDocumentIds = [.. documents.Select(d => d.Id)];
            writer.Add(message);
            await writer.SaveChangesAsync(Cancellation);
        }

        public async Task AssertReadBackAsync(WorkbenchDbContext reader, NpgsqlConnection connection, NpgsqlTransaction transaction)
        {
            // M-3 (b): the optional money reads back null, and an amount as Money(amount, currency).
            var policies = await reader.Policies.AsNoTracking()
                .Where(p => p.Id == policyWithoutSumInsured.Id || p.Id == policyWithSumInsured.Id)
                .ToDictionaryAsync(p => p.Id, Cancellation);
            Assert.Null(policies[policyWithoutSumInsured.Id].SumInsured);
            Assert.Equal(new Money(5000m, Inr), policies[policyWithoutSumInsured.Id].Excess);
            Assert.Equal(new Money(250000m, Inr), policies[policyWithSumInsured.Id].SumInsured);
            Assert.Equal(new Money(7500m, Inr), policies[policyWithSumInsured.Id].Excess);
            // Both policies were inserted through EF (F1): the null sum insured stores both of its columns null, the amount
            // stores its currency in sum_insured_currency, equal to currency (ck_policies_sum_insured).
            Assert.Null(await ScalarAsync(connection, transaction, "select sum_insured_amount from policy.policies where id = @id", ("id", policyWithoutSumInsured.Id)));
            Assert.Null(await ScalarAsync(connection, transaction, "select sum_insured_currency from policy.policies where id = @id", ("id", policyWithoutSumInsured.Id)));
            Assert.Equal("INR", await ScalarAsync(connection, transaction, "select sum_insured_currency from policy.policies where id = @id", ("id", policyWithSumInsured.Id)));
            Assert.Equal("INR", await ScalarAsync(connection, transaction, "select currency from policy.policies where id = @id", ("id", policyWithoutSumInsured.Id)));
            Assert.Equal(policyWithSumInsured.RiskObject, policies[policyWithSumInsured.Id].RiskObject);

            // M-3 (b): a payment and the reserve movements, every Money in the row's currency.
            var claim = await reader.Set<Claim>().AsNoTracking()
                .Include(c => c.Claimant)
                .Include(c => c.ReserveMovements)
                .Include(c => c.Payments).ThenInclude(p => p.History)
                .SingleAsync(c => c.Id == settled.Id, Cancellation);
            var readPayment = Assert.Single(claim.Payments);
            Assert.Equal(payment.Gross, readPayment.Gross);
            Assert.Equal(payment.ExcessApplied, readPayment.ExcessApplied);
            Assert.Equal(payment.Net, readPayment.Net);
            Assert.True(readPayment.ExcessApplied.IsPositive());
            Assert.All(new[] { readPayment.Gross, readPayment.ExcessApplied, readPayment.Net }, m => Assert.Equal(Inr, m.Currency));
            Assert.Equal(PaymentStatus.Confirmed, readPayment.Status);
            Assert.Equal(payment.Reference, readPayment.Reference);
            Assert.Equal(payment.History.Select(h => (h.Id, h.From, h.To, h.AuditEventId)).Order(), readPayment.History.Select(h => (h.Id, h.From, h.To, h.AuditEventId)).Order());
            Assert.Equal(movements.Count, claim.ReserveMovements.Count);
            foreach (var written in movements)
            {
                var read = Assert.Single(claim.ReserveMovements, m => m.Id == written.Id);
                Assert.Equal(written.Delta, read.Delta);
                Assert.Equal(written.ResultingTotal, read.ResultingTotal);
                Assert.Equal(Inr, read.Delta.Currency);
                Assert.Equal(Inr, read.ResultingTotal.Currency);
                Assert.Equal(written.Kind, read.Kind);
                Assert.Equal(written.AuditEventId, read.AuditEventId);
            }

            // Stretch 2: the decision money round trips in the one shared currency column; a state change without a
            // decision keeps both columns null.
            var readApproval = await reader.Set<Claim>().AsNoTracking()
                .Include(c => c.Payments).ThenInclude(p => p.History)
                .SingleAsync(c => c.Id == approval.Id, Cancellation);
            foreach (var written in approval.Payments)
            {
                var read = Assert.Single(readApproval.Payments, p => p.Number == written.Number);
                Assert.True(read.RequiresApproval);
                Assert.Equal(written.ApprovalTrigger, read.ApprovalTrigger);
                Assert.Equal(written.Status, read.Status);
                Assert.Equal(
                    written.History.OrderBy(h => h.Id).Select(h => (h.To, h.ThresholdInForce, h.AmountAtDecision)),
                    read.History.OrderBy(h => h.Id).Select(h => (h.To, h.ThresholdInForce, h.AmountAtDecision)));
                var decision = Assert.Single(read.History, h => h.To is PaymentStatus.Authorised or PaymentStatus.Rejected);
                Assert.Equal(Inr, decision.ThresholdInForce!.Currency);
                Assert.Equal(Inr, decision.AmountAtDecision!.Currency);
                Assert.Equal(read.Net, decision.AmountAtDecision);
                var requested = Assert.Single(read.History, h => h.To == PaymentStatus.Requested);
                Assert.Null(requested.ThresholdInForce);
                Assert.Null(requested.AmountAtDecision);
            }

            Assert.Equal(PaymentStatus.Authorised, readApproval.Payments.Single(p => p.Number == 1).Status);
            Assert.Equal(PaymentStatus.Rejected, readApproval.Payments.Single(p => p.Number == 2).Status);

            Assert.Equal(settled.Claimant.Name, claim.Claimant.Name);
            Assert.Equal(settled.Loss, claim.Loss);
            Assert.Equal(settled.Number, claim.Number);

            // M-8: the reopen cleared all five closure columns; each closed outcome reads back with its own columns.
            Assert.Null(claim.Closure);
            Assert.Equal(ClaimStatus.InAssessment, claim.Status);
            Assert.Equal(1, claim.ReopenCount);
            Assert.Equal(settled.Version, claim.Version);
            Assert.Equal(
                new string?[] { null, null, null, null, null },
                await ClosureColumnsAsync(connection, transaction, settled.Id));
            Assert.Equal(ClosureOutcome.Settled, settledClosure.Outcome);

            foreach (var closed in new[] { declined, withdrawn, duplicate })
            {
                var read = await reader.Set<Claim>().AsNoTracking().SingleAsync(c => c.Id == closed.Id, Cancellation);
                Assert.Equal(ClaimStatus.Closed, read.Status);
                Assert.Equal(closed.Closure, read.Closure);
            }

            Assert.Equal(
                new string?[] { "Declined", "NotCovered", "The loss is not covered by this policy.", null, null },
                await ClosureColumnsAsync(connection, transaction, declined.Id));
            Assert.Equal(
                new string?[] { "Withdrawn", null, null, "The claimant withdrew the claim.", null },
                await ClosureColumnsAsync(connection, transaction, withdrawn.Id));
            Assert.Equal(
                new string?[] { "Duplicate", null, null, "Same loss as the original claim.", settled.Id.ToString() },
                await ClosureColumnsAsync(connection, transaction, duplicate.Id));

            // M-12: every summary written through the converter reads back with the same changes and facts.
            var claimIds = new[] { settled.Id, declined.Id, withdrawn.Id, duplicate.Id, approval.Id };
            var events = await reader.Set<AuditEvent>().AsNoTracking()
                .Where(e => claimIds.Contains(e.ClaimId))
                .ToDictionaryAsync(e => e.Id, Cancellation);
            Assert.Equal(audit.Count, events.Count);
            foreach (var (row, domainEvent) in audit)
            {
                var read = events[row.Id];
                Assert.Equal(domainEvent.Type, read.Type);
                Assert.Equal(row.ClaimVersion, read.ClaimVersion);
                Assert.Equal(domainEvent.Link, read.Link);
                Assert.Equal(domainEvent.Summary.Changes, read.Summary.Changes);
                Assert.Equal(
                    domainEvent.Summary.Facts.OrderBy(f => f.Key, StringComparer.Ordinal),
                    read.Summary.Facts.OrderBy(f => f.Key, StringComparer.Ordinal));
            }

            var reopened = audit.Single(a => a.Event.Type == AuditEventType.Reopened).Row.Id;
            var storedSummary = (string?)await ScalarAsync(connection, transaction, "select summary::text from audit.audit_events where id = @id", ("id", reopened));
            Assert.NotNull(storedSummary);
            Assert.Contains("\"changes\":", storedSummary, StringComparison.Ordinal);
            Assert.Contains("\"facts\":", storedSummary, StringComparison.Ordinal);

            // M-11: the attachments read back through the get-only DocumentId, keyed by (message_id, document_id).
            var readMessage = await reader.Set<Message>().AsNoTracking().SingleAsync(m => m.Id == message.Id, Cancellation);
            Assert.Equal(attachedDocumentIds.Order(), readMessage.Attachments.Select(a => a.DocumentId).Order());
            Assert.Equal(
                2L,
                await ScalarAsync(connection, transaction, "select count(*) from communications.message_attachments where message_id = @id", ("id", message.Id)));
            Assert.True(readMessage.Sequence > 0);
        }

        private static T Ok<T>(Result<T> result)
        {
            Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : $"Refused with {result.Error.Code}.");
            return result.Value;
        }

        /// <summary>Creates a Domain object through its private parameterless constructor and private setters (LD-15).</summary>
        private static T Build<T>(params (string Property, object? Value)[] values)
            where T : class
        {
            var instance = (T)(typeof(T).GetConstructor(Members, Type.EmptyTypes)
                ?? throw new InvalidOperationException($"{typeof(T).Name} has no parameterless constructor.")).Invoke(null);
            foreach (var (property, value) in values)
            {
                var setter = typeof(T).GetProperty(property, Members)?.GetSetMethod(nonPublic: true)
                    ?? throw new InvalidOperationException($"{typeof(T).Name}.{property} has no setter.");
                setter.Invoke(instance, [value]);
            }

            return instance;
        }

        private static async Task<string?[]> ClosureColumnsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid claimId)
        {
            await using var command = new NpgsqlCommand(
                "select closure_outcome, decline_reason, customer_explanation, closure_text, duplicate_of_claim_id::text from claims.claims where id = @id",
                connection,
                transaction);
            command.Parameters.AddWithValue("id", claimId);
            await using var row = await command.ExecuteReaderAsync(Cancellation);
            Assert.True(await row.ReadAsync(Cancellation));
            return [.. Enumerable.Range(0, 5).Select(i => row.IsDBNull(i) ? null : row.GetString(i))];
        }

        private void WriteReferenceData(WorkbenchDbContext writer)
        {
            var today = DateOnly.FromDateTime(now.UtcDateTime);
            adjusterUser = Build<User>(
                (nameof(User.Id), Guid.CreateVersion7()),
                (nameof(User.Username), "rt-" + Guid.NewGuid().ToString("N")),
                (nameof(User.DisplayName), "Round Trip Adjuster"),
                (nameof(User.Role), Role.Adjuster),
                (nameof(User.PasswordHash), "not-a-hash"));
            adjuster = new Actor(adjusterUser.Id, adjusterUser.DisplayName, Role.Adjuster);

            var holder = Build<Policyholder>((nameof(Policyholder.Id), Guid.CreateVersion7()), (nameof(Policyholder.Name), "Round Trip Holder"));
            policyWithoutSumInsured = Policy(holder.Id, today, excess: 5000m, sumInsured: null);
            policyWithSumInsured = Policy(holder.Id, today, excess: 7500m, sumInsured: 250000m);
            repairer = Build<Repairer>(
                (nameof(Repairer.Id), Guid.CreateVersion7()),
                (nameof(Repairer.Name), "Round Trip Motors"),
                (nameof(Repairer.Type), RepairerType.MotorRepairer),
                (nameof(Repairer.Market), India));

            writer.AddRange(adjusterUser, holder, policyWithoutSumInsured, policyWithSumInsured, repairer);
        }

        private static DomainPolicy Policy(Guid holderId, DateOnly today, decimal excess, decimal? sumInsured) =>
            Build<DomainPolicy>(
                (nameof(DomainPolicy.Id), Guid.CreateVersion7()),
                (nameof(DomainPolicy.PolicyNumber), "RT-" + Guid.NewGuid().ToString("N")),
                (nameof(DomainPolicy.Line), LineOfBusiness.Motor),
                (nameof(DomainPolicy.Market), India),
                (nameof(DomainPolicy.Currency), Inr),
                (nameof(DomainPolicy.InceptionDate), today.AddDays(-100)),
                (nameof(DomainPolicy.ExpiryDate), today.AddDays(265)),
                (nameof(DomainPolicy.Excess), new Money(excess, Inr)),
                (nameof(DomainPolicy.SumInsured), sumInsured is { } amount ? new Money(amount, Inr) : null),
                (nameof(DomainPolicy.PolicyholderId), holderId),
                (nameof(DomainPolicy.RiskObject), Build<RiskObject>(
                    (nameof(RiskObject.Kind), RiskObjectKind.Vehicle),
                    (nameof(RiskObject.Registration), "RT 01 AB 1234"),
                    (nameof(RiskObject.Make), "Maruti"),
                    (nameof(RiskObject.Model), "Swift"))));

        private Claim Lodge(PolicyTerms terms)
        {
            var number = ClaimNumber.Normalize($"IN-MOT-{Random.Shared.Next(0, 1_000_000):D6}");
            var facts = new LodgeFacts(
                number,
                terms.PolicyId,
                new Claimant(Guid.CreateVersion7(), "Round Trip Claimant", "+91 00000 00000", "claimant@example.invalid", "1 Test Road"),
                new LossEvent("Rear bumper damaged in a car park.", DateOnly.FromDateTime(now.UtcDateTime).AddDays(-5), "Test car park"),
                now.AddDays(-1));
            var claim = Ok(Claim.Lodge(facts, terms, Ctx));
            versionsRecorded[claim.Id] = claim.Version;
            return claim;
        }

        private async Task<Claim> LodgeAndPickUpAsync(WorkbenchDbContext writer, PolicyTerms terms)
        {
            var claim = Lodge(terms);
            writer.Add(claim);
            await writer.SaveChangesAsync(Cancellation);
            await StepAsync(writer, claim, claim.PickUp(adjuster, Ctx));
            return claim;
        }

        /// <summary>
        /// Records the command's audit event (the row the ledger rows reference; its summary goes through the M-12
        /// converter) and saves the claim. The claim version goes on the event only when the command bumped it (LD-03).
        /// </summary>
        private async Task StepAsync<TEvent>(WorkbenchDbContext writer, Claim claim, Result<TEvent> result)
            where TEvent : ClaimDomainEvent?
        {
            var domainEvent = Ok(result) ?? throw new InvalidOperationException("The command changed nothing.");
            int? version = claim.Version != versionsRecorded[claim.Id] ? claim.Version : null;
            versionsRecorded[claim.Id] = claim.Version;

            var row = Build<AuditEvent>(
                (nameof(AuditEvent.Id), domainEvent.AuditEventId),
                (nameof(AuditEvent.ClaimId), claim.Id),
                (nameof(AuditEvent.Type), domainEvent.Type),
                (nameof(AuditEvent.ActorId), adjuster.UserId),
                (nameof(AuditEvent.OccurredAt), now),
                (nameof(AuditEvent.ClaimVersion), version),
                (nameof(AuditEvent.Summary), domainEvent.Summary),
                (nameof(AuditEvent.Reason), domainEvent.Reason),
                (nameof(AuditEvent.Link), domainEvent.Link));
            audit.Add((row, domainEvent));
            writer.Add(row);
            await writer.SaveChangesAsync(Cancellation);
        }
    }
}
