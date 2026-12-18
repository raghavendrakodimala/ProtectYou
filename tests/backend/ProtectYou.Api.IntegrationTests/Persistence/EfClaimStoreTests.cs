using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Infrastructure.Persistence;
using static ProtectYou.Api.IntegrationTests.Persistence.PersistenceScenario;

namespace ProtectYou.Api.IntegrationTests.Persistence;

/// <summary>
/// Task T3.08: <see cref="EfClaimStore"/> against <c>protectyou_test</c> (CP-4, SAR-1-11; "Port signatures of T3.08",
/// B-2): the tracked aggregate with its policy terms, the untracked duplicate candidate, and the row lock held inside the
/// unit-of-work transaction.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class EfClaimStoreTests(TestDatabase database)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Load_returns_null_for_an_unknown_number()
    {
        await using var factory = new WorkbenchFactory(database);
        await using var scope = factory.Services.CreateAsyncScope();

        Assert.Null(await scope.ServiceProvider.GetRequiredService<IClaimStore>().LoadAsync(ClaimNumber.Normalize("IN-MOT-999999"), Cancellation));
    }

    [Fact]
    public async Task Load_returns_the_tracked_aggregate_with_its_policy_terms()
    {
        await using var factory = new WorkbenchFactory(database);
        var scenario = await CreateAsync(factory.Services);
        var number = await scenario.LodgeAsync(ClaimStage.PaymentRequested);

        await using var scope = factory.Services.CreateAsyncScope();
        var loaded = await scope.ServiceProvider.GetRequiredService<IClaimStore>().LoadAsync(number, Cancellation);

        Assert.NotNull(loaded);
        Assert.Equal(number, loaded.Claim.Number);
        Assert.Equal(scenario.Terms, loaded.Terms);
        Assert.Equal("Persistence Claimant", loaded.Claim.Claimant.Name);
        Assert.Single(loaded.Claim.ReserveMovements);
        var payment = Assert.Single(loaded.Claim.Payments);
        Assert.Single(payment.History);

        // The claim is tracked (CP-7 saves it); the policy is not.
        var context = scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>();
        Assert.Equal(EntityState.Unchanged, context.Entry(loaded.Claim).State);
        Assert.DoesNotContain(context.ChangeTracker.Entries(), e => e.Entity is ProtectYou.Domain.Policy.Policy);
    }

    [Fact]
    public async Task Find_duplicate_candidate_projects_the_four_members_untracked()
    {
        await using var factory = new WorkbenchFactory(database);
        var scenario = await CreateAsync(factory.Services);
        var number = await scenario.LodgeAsync(ClaimStage.Lodged);

        await using var scope = factory.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IClaimStore>();
        var candidate = await store.FindDuplicateCandidateAsync(number, Cancellation);

        Assert.NotNull(candidate);
        Assert.Equal(number, candidate.Number);
        Assert.Equal(scenario.Terms.PolicyId, candidate.PolicyId);
        Assert.Null(candidate.CurrentOutcome);
        Assert.NotEqual(Guid.Empty, candidate.ClaimId);
        Assert.Empty(scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>().ChangeTracker.Entries());
        Assert.Null(await store.FindDuplicateCandidateAsync(ClaimNumber.Normalize("IN-MOT-999998"), Cancellation));
    }

    [Fact]
    public async Task Lock_duplicate_candidate_needs_an_open_transaction()
    {
        await using var factory = new WorkbenchFactory(database);
        await using var scope = factory.Services.CreateAsyncScope();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            scope.ServiceProvider.GetRequiredService<IClaimStore>().LockDuplicateCandidateAsync(Guid.CreateVersion7(), CancellationToken.None));
    }

    [Fact]
    public async Task Lock_duplicate_candidate_blocks_other_writers_and_reads_the_committed_outcome()
    {
        await using var factory = new WorkbenchFactory(database);
        var scenario = await CreateAsync(factory.Services);
        var number = await scenario.LodgeAsync(ClaimStage.PickedUp);

        await using var scope = factory.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IClaimStore>();
        var found = await store.FindDuplicateCandidateAsync(number, Cancellation);
        Assert.NotNull(found);
        Assert.Null(found.CurrentOutcome);

        // The original is closed after it was found and before it is locked: the locked re-read sees that commit.
        await scenario.StepAsync(number, (c, terms, ctx) => c.Close(
            scenario.Adjuster, new CloseRequest(ClosureOutcome.Withdrawn, null, null, "The claimant withdrew the claim.", null), terms, null, ctx));

        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.BeginAsync(CancellationToken.None);
        var locked = await store.LockDuplicateCandidateAsync(found.ClaimId, CancellationToken.None);
        Assert.Equal(found with { CurrentOutcome = ClosureOutcome.Withdrawn }, locked);
        Assert.Null(await store.LockDuplicateCandidateAsync(Guid.CreateVersion7(), CancellationToken.None));

        // While the lock is held, a second connection's UPDATE of the row waits and gives up at its lock_timeout.
        var blocked = await Assert.ThrowsAsync<PostgresException>(() => TryUpdateAsync(found.ClaimId));
        Assert.Equal(PostgresErrorCodes.LockNotAvailable, blocked.SqlState);

        // Once the transaction ends, the same UPDATE goes through.
        await unitOfWork.RollbackAsync(CancellationToken.None);
        Assert.Equal(1, await TryUpdateAsync(found.ClaimId));
    }

    /// <summary>
    /// A no-op UPDATE of the claim row on its own connection and transaction (rolled back), which needs the row lock;
    /// <c>lock_timeout</c> turns a wait into <c>55P03</c>.
    /// </summary>
    private async Task<int> TryUpdateAsync(Guid claimId)
    {
        await using var connection = await database.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync(Cancellation);
        try
        {
            await TestDatabase.ExecuteAsync(connection, transaction, "set local lock_timeout = '500ms'");
            return await TestDatabase.ExecuteAsync(connection, transaction, "update claims.claims set version = version where id = @id", ("id", claimId));
        }
        finally
        {
            await transaction.RollbackAsync(Cancellation);
        }
    }
}