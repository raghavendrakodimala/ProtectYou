using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Infrastructure.Configuration;
using ProtectYou.Infrastructure.Persistence;
using static ProtectYou.Api.IntegrationTests.Persistence.PersistenceScenario;

namespace ProtectYou.Api.IntegrationTests.Persistence;

/// <summary>
/// Task T3.09: <see cref="EfIdempotencyStore"/> against <c>protectyou_test</c> (LD-05, SA-Q1, CP-3, CP-7, CP-8; "T3.09
/// blocker ruling" items 1 and 2). A record added in the unit of work round-trips through the commit with the outcome
/// reference only; <c>Add</c> refuses in the ruled guard order; the cleanup deletes only expired records and logs 9003
/// once with the count. The app's own registrations, one scope per request; unique actors and keys per test.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class EfIdempotencyStoreTests(TestDatabase database)
{
    private const int IdempotencyRecordsPurged = 9003;

    private static readonly string Hash = new('a', 64);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_added_record_is_saved_by_the_commit_and_found_with_its_outcome_reference_only()
    {
        await using var factory = new WorkbenchFactory(database);
        var scenario = await CreateAsync(factory.Services);
        var key = Guid.NewGuid().ToString("N");
        var outcome = new IdempotencyOutcome(
            Hash,
            201,
            Guid.CreateVersion7(),
            ClaimNumber.Normalize("in-mot-000150"),
            IdempotencyResourceType.Payment,
            "4",
            12);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            await unitOfWork.BeginAsync(CancellationToken.None);
            scope.ServiceProvider.GetRequiredService<IIdempotencyStore>().Add(scenario.Adjuster.UserId, key, outcome);
            Assert.Equal(SaveOutcome.Saved, await unitOfWork.CommitAsync(CancellationToken.None));
        }

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var store = scope.ServiceProvider.GetRequiredService<IIdempotencyStore>();
            var found = await store.FindAsync(scenario.Adjuster.UserId, key, Cancellation);

            Assert.NotNull(found);
            Assert.Equal(outcome.FingerprintHash, found.FingerprintHash);
            Assert.Equal(outcome.ResponseStatus, found.ResponseStatus);
            Assert.Equal(outcome.ClaimId, found.ClaimId);
            Assert.Equal("IN-MOT-000150", found.ClaimNumber?.Value);
            Assert.Equal(IdempotencyResourceType.Payment, found.ResourceType);
            Assert.Equal("4", found.ResourceRef);
            Assert.Equal(12, found.CommittedVersion);

            // Exact, ordinal match on actor and key.
            Assert.Null(await store.FindAsync(scenario.Adjuster.UserId, key.ToUpperInvariant(), Cancellation));
            Assert.Null(await store.FindAsync(Guid.CreateVersion7(), key, Cancellation));
        }

        await using var connection = await database.OpenConnectionAsync();
        Assert.Equal(
            "Payment",
            await TestDatabase.ScalarAsync(
                connection,
                null,
                "select resource_type from platform.idempotency_records where actor_id = @actor and idempotency_key = @key",
                ("actor", scenario.Adjuster.UserId),
                ("key", key)));
    }

    [Fact]
    public async Task A_record_without_claim_or_resource_round_trips()
    {
        await using var factory = new WorkbenchFactory(database);
        var scenario = await CreateAsync(factory.Services);
        var key = Guid.NewGuid().ToString("N");

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            await unitOfWork.BeginAsync(CancellationToken.None);
            scope.ServiceProvider.GetRequiredService<IIdempotencyStore>()
                .Add(scenario.Adjuster.UserId, key, new IdempotencyOutcome(Hash, 200, null, null, null, null, null));
            Assert.Equal(SaveOutcome.Saved, await unitOfWork.CommitAsync(CancellationToken.None));
        }

        await using var read = factory.Services.CreateAsyncScope();
        var found = await read.ServiceProvider.GetRequiredService<IIdempotencyStore>().FindAsync(scenario.Adjuster.UserId, key, Cancellation);
        Assert.Equal(new IdempotencyOutcome(Hash, 200, null, null, null, null, null), found);
    }

    [Fact]
    public async Task A_parallel_twin_with_the_same_key_surfaces_as_a_duplicate_key_at_commit()
    {
        await using var factory = new WorkbenchFactory(database);
        var scenario = await CreateAsync(factory.Services);
        var key = Guid.NewGuid().ToString("N");
        var outcome = new IdempotencyOutcome(Hash, 200, null, null, null, null, null);

        await using var winner = factory.Services.CreateAsyncScope();
        await using var loser = factory.Services.CreateAsyncScope();
        var winnerUnit = winner.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var loserUnit = loser.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await winnerUnit.BeginAsync(CancellationToken.None);
        await loserUnit.BeginAsync(CancellationToken.None);
        winner.ServiceProvider.GetRequiredService<IIdempotencyStore>().Add(scenario.Adjuster.UserId, key, outcome);
        loser.ServiceProvider.GetRequiredService<IIdempotencyStore>().Add(scenario.Adjuster.UserId, key, outcome);

        Assert.Equal(SaveOutcome.Saved, await winnerUnit.CommitAsync(CancellationToken.None));
        Assert.Equal(SaveOutcome.DuplicateIdempotencyKey, await loserUnit.CommitAsync(CancellationToken.None));

        // The CP-8 re-lookup on the loser's (cleared) scope sees the committed twin.
        Assert.Empty(loser.ServiceProvider.GetRequiredService<WorkbenchDbContext>().ChangeTracker.Entries());
        Assert.NotNull(await loser.ServiceProvider.GetRequiredService<IIdempotencyStore>()
            .FindAsync(scenario.Adjuster.UserId, key, CancellationToken.None));
    }

    [Fact]
    public async Task Add_refuses_in_the_ruled_order()
    {
        await using var factory = new WorkbenchFactory(database);
        await using var scope = factory.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IIdempotencyStore>();
        var actor = Guid.CreateVersion7();
        var claimId = Guid.CreateVersion7();
        var number = ClaimNumber.Normalize("IN-MOT-000150");

        // No transaction: refused first, even with null arguments.
        Assert.Throws<InvalidOperationException>(() => store.Add(actor, null!, null!));

        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.BeginAsync(CancellationToken.None);
        try
        {
            Assert.Throws<ArgumentNullException>(() => store.Add(actor, null!, new IdempotencyOutcome(Hash, 200, null, null, null, null, null)));
            Assert.Throws<ArgumentNullException>(() => store.Add(actor, "k", null!));
            Assert.Throws<ArgumentNullException>(() => store.Add(actor, "k", new IdempotencyOutcome(null!, 200, null, null, null, null, null)));

            Assert.Throws<ArgumentException>(() => store.Add(actor, "k", new IdempotencyOutcome(Hash, 200, null, null, IdempotencyResourceType.Payment, null, null)));
            Assert.Throws<ArgumentException>(() => store.Add(actor, "k", new IdempotencyOutcome(Hash, 200, null, null, null, "4", null)));
            Assert.Throws<ArgumentException>(() => store.Add(actor, "k", new IdempotencyOutcome(Hash, 200, claimId, null, null, null, null)));
            Assert.Throws<ArgumentException>(() => store.Add(actor, "k", new IdempotencyOutcome(Hash, 200, null, number, null, null, null)));

            Assert.Throws<ArgumentOutOfRangeException>(() => store.Add(actor, "k", new IdempotencyOutcome(Hash, 199, null, null, null, null, null)));
            Assert.Throws<ArgumentOutOfRangeException>(() => store.Add(actor, "k", new IdempotencyOutcome(Hash, 300, null, null, null, null, null)));
            Assert.Throws<ArgumentOutOfRangeException>(() => store.Add(actor, "k", new IdempotencyOutcome(Hash, 412, claimId, number, null, null, 3)));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                store.Add(actor, "k", new IdempotencyOutcome(Hash, 201, claimId, number, (IdempotencyResourceType)99, "4", 3)));

            // Nothing was tracked by the refused calls.
            Assert.Empty(scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>().ChangeTracker.Entries());
        }
        finally
        {
            await unitOfWork.RollbackAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task The_cleanup_deletes_only_expired_records_and_logs_the_count_once()
    {
        var logs = new CapturingLoggerProvider();
        await using var root = new WorkbenchFactory(database);
        await using var factory = root.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<ILoggerProvider>(logs)));
        var scenario = await CreateAsync(factory.Services);
        var window = TimeSpan.FromHours(ReplayWindowHours(factory.Services));
        var now = DateTimeOffset.UtcNow;
        var expiredKey = "expired-" + Guid.NewGuid().ToString("N");
        var freshKey = "fresh-" + Guid.NewGuid().ToString("N");

        await using (var seed = factory.Services.CreateAsyncScope())
        {
            var context = seed.ServiceProvider.GetRequiredService<WorkbenchDbContext>();
            context.AddRange(
                new IdempotencyRecord(Guid.CreateVersion7(), scenario.Adjuster.UserId, expiredKey, Hash, 200, null, null, null, null, null, now - window - TimeSpan.FromMinutes(5)),
                new IdempotencyRecord(Guid.CreateVersion7(), scenario.Adjuster.UserId, freshKey, Hash, 200, null, null, null, null, null, now - window + TimeSpan.FromMinutes(5)));
            await context.SaveChangesAsync(Cancellation);
        }

        int purged;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            purged = await scope.ServiceProvider.GetRequiredService<EfIdempotencyStore>().PurgeExpiredAsync(Cancellation);
        }

        Assert.True(purged >= 1);
        await using (var read = factory.Services.CreateAsyncScope())
        {
            var store = read.ServiceProvider.GetRequiredService<IIdempotencyStore>();
            Assert.Null(await store.FindAsync(scenario.Adjuster.UserId, expiredKey, Cancellation));
            Assert.NotNull(await store.FindAsync(scenario.Adjuster.UserId, freshKey, Cancellation));
        }

        var entry = Assert.Single(logs.Entries, e => e.EventId.Id == IdempotencyRecordsPurged);
        Assert.Equal(LogLevel.Information, entry.Level);
        var value = Assert.Single(entry.State, pair => pair.Key != "{OriginalFormat}");
        Assert.Equal(purged, value.Value);
        Assert.DoesNotContain(expiredKey, entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_port_and_the_concrete_store_are_one_instance_per_scope()
    {
        await using var factory = new WorkbenchFactory(database);
        await using var scope = factory.Services.CreateAsyncScope();

        Assert.Same(
            scope.ServiceProvider.GetRequiredService<EfIdempotencyStore>(),
            scope.ServiceProvider.GetRequiredService<IIdempotencyStore>());
    }

    private static int ReplayWindowHours(IServiceProvider services) =>
        services.GetRequiredService<IOptions<BusinessDefaultsOptions>>().Value.ReplayWindowHours;
}
