using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Claims;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Persistence;
using static ProtectYou.Api.IntegrationTests.Persistence.PersistenceScenario;

namespace ProtectYou.Api.IntegrationTests.Persistence;

/// <summary>
/// Task T3.08: <see cref="EfUnitOfWork"/> against <c>protectyou_test</c> (CP-7, CP-8, SAR-4-01, M-13; "Port
/// signatures of T3.08", B-3). Each case provokes one failure a parallel command can cause and checks the translated
/// <see cref="SaveOutcome"/>, the cleared change tracker and that a fresh load sees only committed state; an unrelated
/// constraint violation propagates. The insert-order case proves M-10 (G1-1). Every unit of work runs through the
/// app's own DI registrations, one scope per request.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class EfUnitOfWorkTests(TestDatabase database)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_stale_version_update_is_a_concurrency_conflict()
    {
        await using var factory = new WorkbenchFactory(database);
        var scenario = await CreateAsync(factory.Services);
        var number = await scenario.LodgeAsync(ClaimStage.Lodged);

        await using var loser = factory.Services.CreateAsyncScope();
        var stale = await Load(loser, number);

        // The winner picks the claim up and commits (version 1 → 2).
        await scenario.StepAsync(number, (c, _, ctx) => c.PickUp(scenario.Adjuster, ctx));

        // The loser's copy still holds version 1: its UPDATE … WHERE version = 1 matches no row.
        Ok(stale.Claim.PickUp(scenario.Adjuster, scenario.Ctx()));
        var unitOfWork = loser.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.BeginAsync(CancellationToken.None);

        Assert.Equal(SaveOutcome.ConcurrencyConflict, await unitOfWork.SaveAsync(CancellationToken.None));

        AssertTrackerEmpty(loser);
        var committed = await LoadFresh(factory, number);
        Assert.Equal(2, committed.Claim.Version);
        Assert.Equal(ClaimStatus.InAssessment, committed.Claim.Status);
        Assert.Equal(1, await CountAsync("select count(*) from audit.audit_events where claim_id = @id", committed.Claim.Id));
    }

    [Fact]
    public async Task A_duplicate_audit_event_for_a_claim_version_is_a_concurrency_conflict()
    {
        await using var factory = new WorkbenchFactory(database);
        var scenario = await CreateAsync(factory.Services);
        var number = await scenario.LodgeAsync(ClaimStage.PickedUp);

        await using var scope = factory.Services.CreateAsyncScope();
        var loaded = await Load(scope, number);
        var ctx = scenario.Ctx();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.BeginAsync(CancellationToken.None);

        // A second event at the committed version 2 (the PickedUp event holds it): ux_audit_claim_version.
        unitOfWork.Add(AuditEvent.Create(
            Guid.CreateVersion7(ctx.Now),
            loaded.Claim.Id,
            AuditEventType.FollowUpDateSet,
            scenario.Adjuster.UserId,
            ctx.Now,
            loaded.Claim.Version,
            new AuditSummaryBuilder(ctx.Defaults.Currencies).Build(),
            reason: null,
            new LinkedEntity(LinkedEntityType.Claim, loaded.Claim.Id),
            relatedEventId: null));

        Assert.Equal(SaveOutcome.ConcurrencyConflict, await unitOfWork.CommitAsync(CancellationToken.None));

        AssertTrackerEmpty(scope);
        Assert.Equal(1, await CountAsync("select count(*) from audit.audit_events where claim_id = @id", loaded.Claim.Id));
        Assert.Equal(2, (await LoadFresh(factory, number)).Claim.Version);
    }

    [Fact]
    public async Task A_duplicate_payment_number_is_a_concurrency_conflict()
    {
        await using var factory = new WorkbenchFactory(database);
        var scenario = await CreateAsync(factory.Services);
        var number = await scenario.LodgeAsync(ClaimStage.Approved);

        await using var loser = factory.Services.CreateAsyncScope();
        var stale = await Load(loser, number);
        var version = stale.Claim.Version;

        // The twin's payment #1 is committed without bumping the claim version (only the payment, its state change and
        // its audit event are inserted), so the loser's claim UPDATE still matches and the payment insert itself fails
        // on ux_payments_number.
        await using (var twin = database.CreateContext())
        {
            var twinClaim = await twin.Set<Claim>()
                .Include(c => c.Claimant).Include(c => c.ReserveMovements).Include(c => c.Payments).ThenInclude(p => p.History)
                .AsSplitQuery()
                .SingleAsync(c => c.Number == number, Cancellation);
            var ctx = scenario.Ctx();
            var paymentEvent = Ok(scenario.RequestIndemnityPayment(twinClaim, scenario.Terms, ctx));
            twin.ChangeTracker.DetectChanges();
            twin.Entry(twinClaim).State = EntityState.Unchanged;
            twin.ChangeTracker.AutoDetectChangesEnabled = false;
            twin.Add(AuditEvent.Create(
                paymentEvent.AuditEventId,
                twinClaim.Id,
                paymentEvent.Type,
                scenario.Adjuster.UserId,
                ctx.Now,
                version + 100,
                paymentEvent.Summary,
                paymentEvent.Reason,
                paymentEvent.Link,
                relatedEventId: null));
            await twin.SaveChangesAsync(Cancellation);
        }

        var loserCtx = scenario.Ctx();
        var loserEvent = Ok(scenario.RequestIndemnityPayment(stale.Claim, stale.Terms, loserCtx));
        var unitOfWork = loser.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.BeginAsync(CancellationToken.None);
        unitOfWork.Add(AuditEventFactory.ForClaimEvent(stale.Claim, loserEvent, scenario.Adjuster, loserCtx));

        Assert.Equal(SaveOutcome.ConcurrencyConflict, await unitOfWork.CommitAsync(CancellationToken.None));

        AssertTrackerEmpty(loser);
        var committed = await LoadFresh(factory, number);
        Assert.Equal(version, committed.Claim.Version);
        var payment = Assert.Single(committed.Claim.Payments);
        Assert.Equal(1, payment.Number);
        Assert.Equal(0, await CountAsync("select count(*) from audit.audit_events where id = @id", loserEvent.AuditEventId));
    }

    [Fact]
    public async Task A_second_idempotency_record_for_the_same_actor_and_key_is_a_duplicate_key()
    {
        await using var factory = new WorkbenchFactory(database);
        var scenario = await CreateAsync(factory.Services);
        var key = "key-" + Guid.NewGuid().ToString("N");

        await using (var first = factory.Services.CreateAsyncScope())
        {
            var unitOfWork = first.ServiceProvider.GetRequiredService<IUnitOfWork>();
            await unitOfWork.BeginAsync(CancellationToken.None);
            first.ServiceProvider.GetRequiredService<WorkbenchDbContext>().Add(Record(scenario, key));
            Assert.Equal(SaveOutcome.Saved, await unitOfWork.CommitAsync(CancellationToken.None));
        }

        await using var second = factory.Services.CreateAsyncScope();
        var secondUnitOfWork = second.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await secondUnitOfWork.BeginAsync(CancellationToken.None);
        second.ServiceProvider.GetRequiredService<WorkbenchDbContext>().Add(Record(scenario, key));

        Assert.Equal(SaveOutcome.DuplicateIdempotencyKey, await secondUnitOfWork.CommitAsync(CancellationToken.None));

        AssertTrackerEmpty(second);
        Assert.Equal(
            1,
            await CountAsync("select count(*) from platform.idempotency_records where actor_id = @id and idempotency_key = @key", scenario.Adjuster.UserId, key));
    }

    [Fact]
    public async Task An_unrelated_constraint_violation_propagates()
    {
        await using var factory = new WorkbenchFactory(database);
        var scenario = await CreateAsync(factory.Services);
        var number = await scenario.LodgeAsync(ClaimStage.Lodged);

        await using var scope = factory.Services.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.BeginAsync(CancellationToken.None);

        // A second claim with the same number: 23505 on ux_claims_number, not a parallel-command conflict.
        var ctx = scenario.Ctx();
        var twin = Ok(Claim.Lodge(
            new LodgeFacts(
                number,
                scenario.Terms.PolicyId,
                new Claimant(Guid.CreateVersion7(), "Persistence Claimant", "+91 00000 00000", "claimant@example.invalid", "1 Test Road"),
                new LossEvent("Rear bumper damaged in a car park.", ctx.Today.AddDays(-5), "Test car park"),
                ctx.Now.AddDays(-1)),
            scenario.Terms,
            ctx));
        scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>().Add(twin);

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => unitOfWork.SaveAsync(CancellationToken.None));
        var postgres = Assert.IsType<PostgresException>(failure.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, postgres.SqlState);
        Assert.Equal("ux_claims_number", postgres.ConstraintName);

        // The pipeline's catch (CP-9): roll back token-free, then rethrow. Safe to call twice.
        await unitOfWork.RollbackAsync(CancellationToken.None);
        await unitOfWork.RollbackAsync(CancellationToken.None);
        AssertTrackerEmpty(scope);
        Assert.Equal(1, await CountAsync("select count(*) from claims.claims where claim_number = @id", number.Value));
    }

    [Fact]
    public async Task A_payment_already_moved_by_a_parallel_command_is_a_concurrency_conflict()
    {
        await using var factory = new WorkbenchFactory(database);
        var scenario = await CreateAsync(factory.Services);
        var number = await scenario.LodgeAsync(ClaimStage.PaymentRequested);

        await using var loser = factory.Services.CreateAsyncScope();
        var stale = await Load(loser, number);
        Assert.Equal(PaymentStatus.Requested, Assert.Single(stale.Claim.Payments).Status);

        // The winner confirms payment #1 and commits.
        var reference = loser.ServiceProvider.GetRequiredService<IPaymentReferenceGenerator>().NextReference(number, 1);
        await scenario.StepAsync(number, (c, terms, ctx) => c.SendPayment(scenario.Adjuster, 1, reference, null, terms, ctx));

        // The loser's copy still says Requested: its payment UPDATE … WHERE status = 'Requested' matches no row (M-13).
        var ctxLoser = scenario.Ctx();
        var loserEvent = Ok(stale.Claim.SendPayment(scenario.Adjuster, 1, reference, null, stale.Terms, ctxLoser))
            ?? throw new InvalidOperationException("The send changed nothing.");
        var unitOfWork = loser.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.BeginAsync(CancellationToken.None);
        unitOfWork.Add(AuditEventFactory.ForClaimEvent(stale.Claim, loserEvent, scenario.Adjuster, ctxLoser));

        Assert.Equal(SaveOutcome.ConcurrencyConflict, await unitOfWork.CommitAsync(CancellationToken.None));

        AssertTrackerEmpty(loser);
        var committed = await LoadFresh(factory, number);
        var payment = Assert.Single(committed.Claim.Payments);
        Assert.Equal(PaymentStatus.Confirmed, payment.Status);
        Assert.Equal(reference, payment.Reference);
        Assert.Equal(2, payment.History.Count);
    }

    [Fact]
    public async Task Reserve_movement_and_payment_state_change_insert_after_their_audit_event()
    {
        await using var factory = new WorkbenchFactory(database);
        var scenario = await CreateAsync(factory.Services);
        var number = await scenario.LodgeAsync(ClaimStage.Approved);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var loaded = await Load(scope, number);
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            await unitOfWork.BeginAsync(CancellationToken.None);

            var ctx = scenario.Ctx();
            var reserveEvent = Ok(loaded.Claim.SetReserve(scenario.Adjuster, CostType.Expense, "1000.00", "Persistence test reason text.", ctx))
                ?? throw new InvalidOperationException("The reserve changed nothing.");
            var reserveAudit = AuditEventFactory.ForClaimEvent(loaded.Claim, reserveEvent, scenario.Adjuster, ctx);
            unitOfWork.Add(reserveAudit);

            var paymentEvent = Ok(scenario.RequestIndemnityPayment(loaded.Claim, loaded.Terms, ctx));
            var paymentAudit = AuditEventFactory.ForClaimEvent(loaded.Claim, paymentEvent, scenario.Adjuster, ctx);
            unitOfWork.Add(paymentAudit);

            Assert.Equal(SaveOutcome.Saved, await unitOfWork.CommitAsync(CancellationToken.None));

            var movement = Assert.Single(loaded.Claim.ReserveMovements, m => m.CostType == CostType.Expense);
            var stateChange = Assert.Single(Assert.Single(loaded.Claim.Payments).History);
            Assert.Equal(reserveAudit.Id, movement.AuditEventId);
            Assert.Equal(paymentAudit.Id, stateChange.AuditEventId);
            Assert.Equal(reserveAudit.Id, await ScalarAsync("select audit_event_id from claims.reserve_movements where id = @id", movement.Id));
            Assert.Equal(paymentAudit.Id, await ScalarAsync("select audit_event_id from claims.payment_state_changes where id = @id", stateChange.Id));
            Assert.Equal(loaded.Claim.Version - 1, await ScalarAsync("select claim_version from audit.audit_events where id = @id", reserveAudit.Id));
            Assert.Equal(loaded.Claim.Version, await ScalarAsync("select claim_version from audit.audit_events where id = @id", paymentAudit.Id));
        }
    }

    [Fact]
    public async Task Rollback_discards_pending_changes_and_empties_the_tracker()
    {
        await using var factory = new WorkbenchFactory(database);
        var scenario = await CreateAsync(factory.Services);
        var number = await scenario.LodgeAsync(ClaimStage.Lodged);

        await using var scope = factory.Services.CreateAsyncScope();
        var loaded = await Load(scope, number);
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.BeginAsync(CancellationToken.None);
        var ctx = scenario.Ctx();
        var pickedUp = Ok(loaded.Claim.PickUp(scenario.Adjuster, ctx));
        unitOfWork.Add(AuditEventFactory.ForClaimEvent(loaded.Claim, pickedUp, scenario.Adjuster, ctx));
        Assert.Equal(SaveOutcome.Saved, await unitOfWork.SaveAsync(CancellationToken.None));

        await unitOfWork.RollbackAsync(CancellationToken.None);
        await unitOfWork.RollbackAsync(CancellationToken.None);

        AssertTrackerEmpty(scope);
        var committed = await LoadFresh(factory, number);
        Assert.Equal(1, committed.Claim.Version);
        Assert.Equal(ClaimStatus.Lodged, committed.Claim.Status);
        Assert.Equal(0, await CountAsync("select count(*) from audit.audit_events where claim_id = @id", committed.Claim.Id));
    }

    [Fact]
    public async Task Begin_twice_and_work_without_a_transaction_are_refused()
    {
        await using var factory = new WorkbenchFactory(database);
        await using var scope = factory.Services.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.SaveAsync(CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.CommitAsync(CancellationToken.None));
        Assert.Throws<InvalidOperationException>(() => unitOfWork.Add((Letter)null!));

        // A rollback with nothing open is a no-op; a new Begin after a commit is allowed.
        await unitOfWork.RollbackAsync(CancellationToken.None);
        await unitOfWork.BeginAsync(CancellationToken.None);
        await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.BeginAsync(CancellationToken.None));
        Assert.Equal(SaveOutcome.Saved, await unitOfWork.CommitAsync(CancellationToken.None));
        await unitOfWork.BeginAsync(CancellationToken.None);
        await unitOfWork.RollbackAsync(CancellationToken.None);
    }

    private static async Task<LoadedClaim> Load(AsyncServiceScope scope, ClaimNumber number) =>
        await scope.ServiceProvider.GetRequiredService<IClaimStore>().LoadAsync(number, Cancellation)
        ?? throw new InvalidOperationException("The claim was not found.");

    private static async Task<LoadedClaim> LoadFresh(WorkbenchFactory factory, ClaimNumber number)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await Load(scope, number);
    }

    private static void AssertTrackerEmpty(AsyncServiceScope scope) =>
        Assert.Empty(scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>().ChangeTracker.Entries());

    private static IdempotencyRecord Record(PersistenceScenario scenario, string key) =>
        new(Guid.CreateVersion7(), scenario.Adjuster.UserId, key, new string('a', 64), 200, null, null, null, null, null, DateTimeOffset.UtcNow);

    private async Task<long> CountAsync(string sql, object id, string? key = null) =>
        (long)(await ScalarAsync(sql, id, key) ?? 0L);

    private async Task<object?> ScalarAsync(string sql, object id, string? key = null)
    {
        await using var connection = await database.OpenConnectionAsync();
        return key is null
            ? await TestDatabase.ScalarAsync(connection, null, sql, ("id", id))
            : await TestDatabase.ScalarAsync(connection, null, sql, ("id", id), ("key", key));
    }
}
