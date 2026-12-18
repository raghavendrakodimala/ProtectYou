using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Infrastructure.Seeding;

namespace ProtectYou.Api.IntegrationTests.Infrastructure;

/// <summary>
/// The D2 collection fixture (Task T8.10, TB-03; NFR-12e): takes the <see cref="TestDatabase"/> (advisory lock, reset,
/// migrated), then runs <c>reseed --dataset d2</c> once against <c>protectyou_test</c>. The classes of the
/// <see cref="Collection"/> never reseed D1 between them, so the default fixture can never wipe D2. Only the D2 classes
/// (<c>Category=Performance</c>, <c>Dataset=D2</c>) use it; it runs serially like the default collection.
/// </summary>
public sealed class StressDatabaseFixture : IAsyncLifetime
{
    /// <summary>The name of the serial test collection that shares this fixture.</summary>
    public const string Collection = "Stress database";

    /// <summary>The checked <c>protectyou_test</c> database, held under the advisory lock for the collection's run.</summary>
    public TestDatabase Database { get; } = new();

    /// <summary>Resets, migrates and seeds D2 once.</summary>
    /// <returns>A task that completes when D2 is committed.</returns>
    public async ValueTask InitializeAsync()
    {
        await Database.InitializeAsync();
        await ReseedD2Async();
    }

    /// <summary>Runs the D2 reseed (the work of <c>reseed --dataset d2</c>) against <c>protectyou_test</c>.</summary>
    /// <returns>A task that completes when D2 is committed.</returns>
    public async Task ReseedD2Async()
    {
        await using var factory = new WorkbenchFactory(Database);
        TestDatabase.EnsureTestTarget(factory.Services.GetRequiredService<IConfiguration>().GetConnectionString("Workbench") ?? string.Empty);

        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ReseedCommand>().RunAsync(includeStressDataset: true, TestContext.Current.CancellationToken);
    }

    /// <summary>Releases the database lock.</summary>
    /// <returns>A task that completes when the lock is released.</returns>
    public ValueTask DisposeAsync() => Database.DisposeAsync();
}

/// <summary>The serial collection of the D2 classes; it shares one <see cref="StressDatabaseFixture"/>.</summary>
[CollectionDefinition(StressDatabaseFixture.Collection, DisableParallelization = true)]
public sealed class StressDatabaseCollection : ICollectionFixture<StressDatabaseFixture>;
