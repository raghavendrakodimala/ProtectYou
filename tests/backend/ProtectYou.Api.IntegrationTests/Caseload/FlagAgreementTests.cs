using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Api.IntegrationTests.Persistence;
using ProtectYou.Application.Caseload;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Claims.Flags;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.RepairerNetwork;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Caseload;
using ProtectYou.Infrastructure.Persistence;

namespace ProtectYou.Api.IntegrationTests.Caseload;

/// <summary>
/// Task T5.01 (RK-2 prototype; LLD-2.8, LD-10, HLD-9.9, ADR-0006, SA-05; US-52, FR-96…FR-102, DOM-36, NFR-14, VN-02):
/// the flag facts are an EF-translatable projection, and the seven predicates of <see cref="FlagRules"/>, composed
/// onto it and run in PostgreSQL, give the same booleans as the same predicates compiled and run in memory on the
/// materialised facts. Covered: every claim of the demo data (reseeded first) and claims arranged through the Domain
/// commands for the facts the demo data may not hold (reply owed, failed payment with and without retry, reopened
/// with Indemnity paid), each at fake clocks on both sides of every cut-off, with per-market thresholds. Every fact
/// translated, so the SA-05 fallback (hand-written SQL) is not used.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class FlagAgreementTests(TestDatabase database) : IAsyncLifetime
{
    private static readonly TimeSpan Microsecond = TimeSpan.FromTicks(10);
    private static readonly MarketCode India = new("IN");

    private readonly WorkbenchFactory factory = new(database);

    private PersistenceScenario scenario = null!;
    private ClaimNumber lodged = null!;
    private ClaimNumber requested = null!;
    private ClaimNumber failedUnretried = null!;
    private ClaimNumber failedRetried = null!;
    private ClaimNumber threads = null!;
    private ClaimNumber reopenedPaid = null!;
    private ClaimNumber outOfCover = null!;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await factory.ReseedAsync();
        scenario = await PersistenceScenario.CreateAsync(factory.Services);

        lodged = await scenario.LodgeAsync(ClaimStage.Lodged);
        requested = await scenario.LodgeAsync(ClaimStage.PaymentRequested);

        failedUnretried = await scenario.LodgeAsync(ClaimStage.PaymentRequested);
        await scenario.StepAsync(failedUnretried, (c, t, x) => c.SimulateBankRejection(scenario.Adjuster, 1, x));

        failedRetried = await scenario.LodgeAsync(ClaimStage.PaymentRequested);
        await scenario.StepAsync(failedRetried, (c, t, x) => c.SimulateBankRejection(scenario.Adjuster, 1, x));
        await scenario.StepAsync(failedRetried, (c, t, x) => c.RequestPayment(
            scenario.Adjuster,
            new PaymentInstruction(CostType.Indemnity, PayeeType.Claimant, c.Claimant.Id, null, "20000.00", RetryOfPaymentNumber: 1),
            new PayeeInfo(PayeeType.Claimant, c.Claimant.Id, India, null),
            t,
            x));

        threads = await scenario.LodgeAsync(ClaimStage.PickedUp);
        await ArrangeThreadsAsync(threads);

        outOfCover = await LodgeOutOfCoverAsync();

        reopenedPaid = await scenario.LodgeAsync(ClaimStage.PaymentRequested);
        await scenario.StepAsync(reopenedPaid, (c, t, x) => c.SendPayment(scenario.Adjuster, 1, "FLAG-" + Guid.NewGuid().ToString("N"), null, t, x));
        await scenario.StepAsync(reopenedPaid, (c, t, x) => c.Close(
            scenario.Adjuster, new CloseRequest(ClosureOutcome.Settled, null, null, "Settled for the flag test.", null), t, null, x));
        await scenario.StepAsync(reopenedPaid, (c, t, x) => c.Reopen(scenario.Adjuster, "Reopened for the flag test reason.", x));
    }

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public async Task Sql_flags_equal_the_in_memory_predicates_for_every_claim_at_every_clock_and_threshold()
    {
        var rows = await FactsAsync();
        Assert.True(rows.Count >= 13 + 7, "Every seeded claim and the seven arranged claims are expected.");
        Assert.Equal(await CountClaimsAsync(), rows.Count);

        var clocks = new SortedSet<DateTimeOffset> { DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(30) };
        foreach (var hours in new[] { 24, 48, 72 })
        {
            foreach (var instant in rows.SelectMany(r => new[] { r.Facts.ReportedAt, r.Facts.OldestRequestedPaymentAt }).OfType<DateTimeOffset>())
            {
                var boundary = instant.AddHours(hours);
                clocks.Add(boundary);
                clocks.Add(boundary - Microsecond);
                clocks.Add(boundary + Microsecond);
            }
        }

        // Different thresholds per market, so the CASE over the market code is exercised (DOM-36, VN-02).
        var snapshots = new[]
        {
            Snapshot(("UK", 48, 48), ("IE", 48, 48), ("FR", 48, 48), ("AU", 48, 48), ("US", 48, 48), ("IN", 48, 48)),
            Snapshot(("UK", 24, 72), ("IE", 72, 24), ("FR", 24, 24), ("AU", 72, 72), ("US", 48, 24), ("IN", 24, 24)),
        };

        var anyFlag = new bool[7];
        foreach (var snapshot in snapshots)
        {
            foreach (var now in clocks)
            {
                var rules = new FlagRules(FlagEvaluationContext.Create(now, BusinessCalendar.Today(now, snapshot.Markets.Values.First()), snapshot));

                var evaluate = Compiled(rules);
                var inSql = (await SqlFlagsAsync(rules)).ToDictionary(f => f.ClaimId);
                Assert.Equal(rows.Count, inSql.Count);
                foreach (var row in rows)
                {
                    var expected = evaluate(row.Facts);
                    var actual = inSql[row.ClaimId];
                    Assert.True(expected.SequenceEqual(Values(actual)), $"Claim {row.ClaimId} at {now:O}: SQL {string.Join(",", Values(actual))} differs from memory {string.Join(",", expected)}.");
                    for (var i = 0; i < 7; i++)
                    {
                        anyFlag[i] |= expected[i];
                    }
                }
            }
        }

        // The run is not vacuous: every flag was on for some claim at some clock.
        Assert.All(anyFlag, on => Assert.True(on));
    }

    [Fact]
    public async Task Is_flagged_filters_and_orders_in_the_database_flagged_first()
    {
        var snapshot = Snapshot(("UK", 48, 48), ("IE", 48, 48), ("FR", 48, 48), ("AU", 48, 48), ("US", 48, 48), ("IN", 48, 48));
        var now = DateTimeOffset.UtcNow;
        var rules = new FlagRules(FlagEvaluationContext.Create(now, BusinessCalendar.Today(now, snapshot.Markets.Values.First()), snapshot));
        var rows = await FactsAsync();
        var expectedFlagged = rows.Where(r => rules.IsFlagged.Compile()(r.Facts)).Select(r => r.ClaimId).Order().ToList();
        Assert.NotEmpty(expectedFlagged);
        Assert.True(expectedFlagged.Count < rows.Count, "Some claims are expected to be unflagged.");

        await using var scope = factory.Services.CreateAsyncScope();
        var flags = scope.ServiceProvider.GetRequiredService<EfFlagFactsQuery>().Flags(rules);

        var filtered = await flags.Where(f => f.IsFlagged).Select(f => f.ClaimId).ToListAsync(Cancellation);
        Assert.Equal(expectedFlagged, filtered.Order().ToList());

        // ORDER BY the flag (flagged first), then paged, as the list queries will.
        var ordered = await flags.OrderByDescending(f => f.IsFlagged).ThenBy(f => f.ClaimId).Skip(0).Take(rows.Count).Select(f => f.ClaimId).ToListAsync(Cancellation);
        Assert.Equal(rows.Count, ordered.Count);
        Assert.Equal(expectedFlagged.Count, ordered.TakeWhile(expectedFlagged.Contains).Count());

        // Filtering on one flag, a fact-level filter composed in the same statement.
        var pickUp = await flags.Where(f => f.PickUpOverdue).CountAsync(Cancellation);
        Assert.Equal(rows.Count(r => rules.PickUpOverdue.Compile()(r.Facts)), pickUp);
    }

    [Fact]
    public async Task Port_facts_and_flags_agree_with_the_in_memory_predicates_and_are_empty_for_an_unknown_id()
    {
        var rows = await FactsAsync();
        var snapshot = Snapshot(("UK", 24, 72), ("IE", 72, 24), ("FR", 24, 24), ("AU", 72, 72), ("US", 48, 24), ("IN", 24, 24));
        var now = DateTimeOffset.UtcNow.AddDays(30);
        var context = FlagEvaluationContext.Create(now, BusinessCalendar.Today(now, snapshot.Markets.Values.First()), snapshot);
        var evaluate = Compiled(new FlagRules(context));

        await using var scope = factory.Services.CreateAsyncScope();
        var port = scope.ServiceProvider.GetRequiredService<IFlagFactsQuery>();
        Assert.IsType<EfFlagFactsQuery>(port);

        var seen = new HashSet<NeedsAttentionFlag>();
        foreach (var row in rows)
        {
            var facts = await port.GetFactsAsync(row.ClaimId, Cancellation);
            Assert.Equal(row.Facts, facts);

            var expected = evaluate(row.Facts);
            var expectedFlags = Enum.GetValues<NeedsAttentionFlag>().Where(f => expected[(int)f]).ToList();
            var actual = await port.GetFlagsAsync(row.ClaimId, context, Cancellation);
            Assert.Equal(expectedFlags, actual);
            seen.UnionWith(actual);
        }

        Assert.NotEmpty(seen);

        var unknown = Guid.CreateVersion7();
        Assert.Null(await port.GetFactsAsync(unknown, Cancellation));
        Assert.Empty(await port.GetFlagsAsync(unknown, context, Cancellation));
    }

    [Fact]
    public async Task Facts_of_the_arranged_claims_are_what_their_rows_say()
    {
        var byNumber = await FactsByNumberAsync();

        var lodgedFacts = byNumber[lodged.Value];
        Assert.Equal(ClaimStatus.Lodged, lodgedFacts.Status);
        Assert.Equal("IN", lodgedFacts.Market);
        Assert.False(lodgedFacts.HasThreadAwaitingReply);
        Assert.Null(lodgedFacts.LastHandoverAt);
        Assert.Null(lodgedFacts.LastIndemnityMovementAt);
        Assert.Equal(0m, lodgedFacts.IndemnityPaid);
        Assert.False(lodgedFacts.HasUnretriedFailedPayment);
        Assert.Null(lodgedFacts.OldestRequestedPaymentAt);

        var requestedFacts = byNumber[requested.Value];
        Assert.NotNull(requestedFacts.OldestRequestedPaymentAt);
        Assert.NotNull(requestedFacts.LastHandoverAt);
        Assert.NotNull(requestedFacts.LastIndemnityMovementAt);
        Assert.False(requestedFacts.HasUnretriedFailedPayment);

        // A Failed payment with no retry, and its Requested retry (which is itself waiting).
        var unretried = byNumber[failedUnretried.Value];
        Assert.True(unretried.HasUnretriedFailedPayment);
        Assert.Null(unretried.OldestRequestedPaymentAt);
        var retried = byNumber[failedRetried.Value];
        Assert.False(retried.HasUnretriedFailedPayment);
        Assert.NotNull(retried.OldestRequestedPaymentAt);

        // Settled, then reopened: the paid Indemnity (net, Confirmed) and the reopen count; the Release at close is not
        // an Indemnity movement for flag g.
        var reopened = byNumber[reopenedPaid.Value];
        Assert.Equal(1, reopened.ReopenCount);
        Assert.Equal(ClaimStatus.InAssessment, reopened.Status);
        // Gross 20,000.00 less the policy's INR 5,000.00 excess.
        Assert.Equal(15000m, reopened.IndemnityPaid);
        Assert.NotNull(reopened.LastHandoverAt);
        Assert.True(reopened.LastIndemnityMovementAt < reopened.LastHandoverAt);
    }

    [Fact]
    public async Task Reply_owed_follows_the_latest_message_of_each_repairer_thread()
    {
        var facts = (await FactsByNumberAsync())[threads.Value];

        // Thread 1: outbound then inbound (awaiting); thread 2: inbound then outbound (answered).
        Assert.True(facts.HasThreadAwaitingReply);

        // A later outbound message to the first repairer answers it, so no thread awaits a reply.
        await AddMessageAsync(threads, 0, MessageDirection.Outbound, DateTimeOffset.UtcNow.AddMinutes(-1));
        Assert.False((await FactsByNumberAsync())[threads.Value].HasThreadAwaitingReply);

        // Two messages at the same instant: the higher sequence (inserted later) is the latest.
        var same = DateTimeOffset.UtcNow;
        await AddMessageAsync(threads, 1, MessageDirection.Outbound, same);
        await AddMessageAsync(threads, 1, MessageDirection.Inbound, same);
        Assert.True((await FactsByNumberAsync())[threads.Value].HasThreadAwaitingReply);
    }

    [Fact]
    public async Task A_claimant_email_never_creates_or_clears_reply_owed()
    {
        // S3 (FR-143): the claimant email has no repairer thread, so it neither owes a reply nor answers one.
        Assert.True((await FactsByNumberAsync())[threads.Value].HasThreadAwaitingReply);

        await AddClaimantEmailAsync(threads, DateTimeOffset.UtcNow);

        Assert.True((await FactsByNumberAsync())[threads.Value].HasThreadAwaitingReply);
        Assert.False((await FactsByNumberAsync())[lodged.Value].HasThreadAwaitingReply);

        await AddClaimantEmailAsync(lodged, DateTimeOffset.UtcNow);

        Assert.False((await FactsByNumberAsync())[lodged.Value].HasThreadAwaitingReply);
    }

    [Fact]
    public async Task Pick_up_flag_is_strict_at_the_cutoff_and_uses_the_configured_hours_of_the_market()
    {
        var reportedAt = (await FactsByNumberAsync())[lodged.Value].ReportedAt;

        // Exactly 48 h after the report: not overdue; one microsecond later: overdue (DOM-36(c), strict).
        await AssertPickUpAsync(Snapshot(("IN", 48, 48), ("UK", 48, 48)), reportedAt.AddHours(48), expectedOn: false);
        await AssertPickUpAsync(Snapshot(("IN", 48, 48), ("UK", 48, 48)), reportedAt.AddHours(48) + Microsecond, expectedOn: true);

        // VN-02: with 24 h configured for the market, a claim reported 25 h ago shows (c); with 48 h it does not.
        await AssertPickUpAsync(Snapshot(("IN", 24, 48), ("UK", 48, 48)), reportedAt.AddHours(25), expectedOn: true);
        await AssertPickUpAsync(Snapshot(("IN", 48, 48), ("UK", 48, 48)), reportedAt.AddHours(25), expectedOn: false);

        // Another market's threshold does not move this claim (the CASE is per market code).
        await AssertPickUpAsync(Snapshot(("IN", 48, 48), ("UK", 1, 48)), reportedAt.AddHours(25), expectedOn: false);
    }

    [Fact]
    public async Task Payment_flag_is_strict_at_the_cutoff_and_uses_the_configured_hours_of_the_market()
    {
        var requestedAt = (await FactsByNumberAsync())[requested.Value].OldestRequestedPaymentAt!.Value;
        var snapshot = Snapshot(("IN", 24, 24), ("UK", 48, 48));

        await AssertPaymentAsync(snapshot, requestedAt.AddHours(24), expectedOn: false);
        await AssertPaymentAsync(snapshot, requestedAt.AddHours(24) + Microsecond, expectedOn: true);
        await AssertPaymentAsync(Snapshot(("IN", 48, 48), ("UK", 48, 48)), requestedAt.AddHours(25), expectedOn: false);
    }

    private async Task AssertPickUpAsync(BusinessDefaultsSnapshot snapshot, DateTimeOffset now, bool expectedOn)
    {
        var flags = await FlagsAtAsync(snapshot, now, lodged);
        Assert.Equal(expectedOn, flags.Sql.PickUpOverdue);
        Assert.Equal(expectedOn, flags.Memory[2]);
        Assert.True(flags.Memory.SequenceEqual(Values(flags.Sql)));
    }

    private async Task AssertPaymentAsync(BusinessDefaultsSnapshot snapshot, DateTimeOffset now, bool expectedOn)
    {
        var flags = await FlagsAtAsync(snapshot, now, requested);
        Assert.Equal(expectedOn, flags.Sql.PaymentNeedsAction);
        Assert.Equal(expectedOn, flags.Memory[6]);
        Assert.True(flags.Memory.SequenceEqual(Values(flags.Sql)));
    }

    private async Task<(ClaimFlags Sql, bool[] Memory)> FlagsAtAsync(BusinessDefaultsSnapshot snapshot, DateTimeOffset now, ClaimNumber number)
    {
        var rules = new FlagRules(FlagEvaluationContext.Create(now, BusinessCalendar.Today(now, snapshot.Markets.Values.First()), snapshot));
        var id = await ClaimIdAsync(number);
        var sql = (await SqlFlagsAsync(rules)).Single(f => f.ClaimId == id);
        var facts = (await FactsAsync()).Single(r => r.ClaimId == id).Facts;
        return (sql, InMemory(rules, facts));
    }

    // ---- Arrangement --------------------------------------------------------------------------------------------

    /// <summary>A Lodged claim whose date of loss is before the policy's inception (flag e).</summary>
    private async Task<ClaimNumber> LodgeOutOfCoverAsync()
    {
        var number = ClaimNumber.Normalize($"IN-MOT-{Random.Shared.Next(900_000, 999_999):D6}");
        var ctx = scenario.Ctx();
        var facts = new LodgeFacts(
            number,
            scenario.Terms.PolicyId,
            new Claimant(Guid.CreateVersion7(), "Cover Claimant", "+91 00000 00000", "claimant@example.invalid", "1 Test Road"),
            new LossEvent("Damage before the cover started.", scenario.Terms.InceptionDate.AddDays(-10), "Test car park"),
            ctx.Now.AddDays(-1));
        var claim = PersistenceScenario.Ok(Claim.Lodge(facts, scenario.Terms, ctx));

        await using var scope = factory.Services.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.BeginAsync(CancellationToken.None);
        scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>().Add(claim);
        Assert.Equal(SaveOutcome.Saved, await unitOfWork.CommitAsync(CancellationToken.None));
        return number;
    }

    /// <summary>Two repairer threads on one claim: thread 0 outbound then inbound, thread 1 inbound then outbound.</summary>
    private async Task ArrangeThreadsAsync(ClaimNumber number)
    {
        var now = DateTimeOffset.UtcNow;
        await AddMessageAsync(number, 0, MessageDirection.Outbound, now.AddHours(-5));
        await AddMessageAsync(number, 0, MessageDirection.Inbound, now.AddHours(-4));
        await AddMessageAsync(number, 1, MessageDirection.Inbound, now.AddHours(-3));
        await AddMessageAsync(number, 1, MessageDirection.Outbound, now.AddHours(-2));
    }

    private async Task AddMessageAsync(ClaimNumber number, int repairerIndex, MessageDirection direction, DateTimeOffset at)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>();
        var claim = await context.Set<Claim>().AsNoTracking().SingleAsync(c => c.Number == number, Cancellation);
        var repairer = (await context.Set<Repairer>().Where(r => r.Market == India).OrderBy(r => r.Name).ToListAsync(Cancellation))[repairerIndex];
        var ctx = new CommandContext(at, DateOnly.FromDateTime(at.UtcDateTime), scenario.Defaults);
        var result = direction == MessageDirection.Inbound
            ? Message.LogInbound(claim.Id, claim.Market, repairer, "A reply for the flag test.", scenario.Adjuster, ctx)
            : Message.CreateOutbound(claim.Id, claim.Market, repairer, "A message for the flag test.", scenario.Adjuster, ctx);
        context.Add(PersistenceScenario.Ok(result));
        await context.SaveChangesAsync(Cancellation);
    }

    private async Task AddClaimantEmailAsync(ClaimNumber number, DateTimeOffset at)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>();
        var claim = await context.Set<Claim>().AsNoTracking().SingleAsync(c => c.Number == number, Cancellation);
        var ctx = new CommandContext(at, DateOnly.FromDateTime(at.UtcDateTime), scenario.Defaults);
        var result = Message.CreateClaimantEmail(claim.Id, "A subject for the flag test.", "An email for the flag test.", scenario.Adjuster, ctx);
        context.Add(PersistenceScenario.Ok(result));
        await context.SaveChangesAsync(Cancellation);
    }

    // ---- Queries ------------------------------------------------------------------------------------------------

    private async Task<List<ClaimFlagFactsRow>> FactsAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<EfFlagFactsQuery>().Facts().ToListAsync(Cancellation);
    }

    private async Task<Dictionary<string, ClaimFlagFacts>> FactsByNumberAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>();
        var numbers = await context.Set<Claim>().AsNoTracking().Select(c => new { c.Id, c.Number }).ToListAsync(Cancellation);
        var facts = await scope.ServiceProvider.GetRequiredService<EfFlagFactsQuery>().Facts().ToListAsync(Cancellation);
        return numbers.ToDictionary(n => n.Number.Value, n => facts.Single(f => f.ClaimId == n.Id).Facts);
    }

    private async Task<Guid> ClaimIdAsync(ClaimNumber number)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>().Set<Claim>()
            .AsNoTracking().Where(c => c.Number == number).Select(c => c.Id).SingleAsync(Cancellation);
    }

    private async Task<int> CountClaimsAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>().Set<Claim>().CountAsync(Cancellation);
    }

    /// <summary>The seven predicates and their OR, evaluated in PostgreSQL in one statement.</summary>
    private async Task<List<ClaimFlags>> SqlFlagsAsync(FlagRules rules)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<EfFlagFactsQuery>().Flags(rules).ToListAsync(Cancellation);
    }

    private static bool[] InMemory(FlagRules rules, ClaimFlagFacts facts) => Compiled(rules)(facts);

    /// <summary>The eight predicates compiled once (the same trees PostgreSQL translates), run on one fact row.</summary>
    private static Func<ClaimFlagFacts, bool[]> Compiled(FlagRules rules)
    {
        Func<ClaimFlagFacts, bool>[] all =
        [
            rules.FollowUpOverdue.Compile(), rules.ReplyOwed.Compile(), rules.PickUpOverdue.Compile(), rules.CoverageAlert.Compile(),
            rules.NoReserveSet.Compile(), rules.NoFollowUpDate.Compile(), rules.PaymentNeedsAction.Compile(), rules.IsFlagged.Compile(),
        ];
        return facts => [.. all.Select(f => f(facts))];
    }

    // ---- Support ------------------------------------------------------------------------------------------------

    private static BusinessDefaultsSnapshot Snapshot(params (string Code, int PickUpHours, int PaymentHours)[] markets)
    {
        var currencies = new Dictionary<string, string>
        {
            ["UK"] = "GBP", ["IE"] = "EUR", ["FR"] = "EUR", ["AU"] = "AUD", ["US"] = "USD", ["IN"] = "INR",
        };
        return new BusinessDefaultsSnapshot(
            new CurrencyTable(currencies.Values.Distinct().ToDictionary(c => c, _ => 2)),
            markets.ToDictionary(
                m => new MarketCode(m.Code),
                m => new MarketDefaults(new MarketCode(m.Code), new Currency(currencies[m.Code]), BusinessCalendar.UtcRule, m.PickUpHours, m.PaymentHours)),
            new LengthRule(10, 1000),
            new LengthRule(1, 4000),
            new LengthRule(1, 4000),
            [],
            [],
            ["Pdf", "Jpeg", "Png"],
            10_485_760,
            5,
            new HashSet<string>(),
            10);
    }

    private static bool[] Values(ClaimFlags f) =>
        [f.FollowUpOverdue, f.ReplyOwed, f.PickUpOverdue, f.CoverageAlert, f.NoReserveSet, f.NoFollowUpDate, f.PaymentNeedsAction, f.IsFlagged];
}
