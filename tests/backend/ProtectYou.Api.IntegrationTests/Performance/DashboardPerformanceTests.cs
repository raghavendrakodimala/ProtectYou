using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Performance;

/// <summary>
/// Task TS1.02: the S1 dashboard read on the D1 seed (NFR-12e dashboard target p95 at most 1 s; design.md migration plan
/// <c>0003_S1_DashboardIndexes</c>, "only if the S1 performance test shows need"). Run on demand in Release with the T8.09
/// harness: 20 warm-up calls, then 200 timed calls, as the signed-in Manager, for the default filters and for one market
/// and line. The figures go to the test output; when p95 exceeds 1 s the measurement is the record that justifies the
/// <c>ix_audit_type_time</c> index of migration 0003, which is added then and not before. Excluded from default and CI runs by
/// the category. The same read on D2 is measured by the stress run (T8.10).
/// </summary>
[Collection(TestDatabase.Collection)]
[Trait("Category", "Performance")]
public sealed class DashboardPerformanceTests(TestDatabase database) : IAsyncLifetime
{
    private readonly WorkbenchFactory factory = new(database);

    private WorkbenchApiSession api = null!;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await factory.ReseedAsync();
        var password = factory.Services.GetRequiredService<IConfiguration>()["Demo:Password"]!;
        api = await WorkbenchApiSession.SignInAsync(factory.CreateClient(), "manager", password, Cancellation);
    }

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Theory]
    [InlineData("/api/dashboard")]
    [InlineData("/api/dashboard?market=UK&line=Motor")]
    public async Task The_dashboard_meets_NFR_12e(string path)
    {
        var stats = await PerformanceHarness.MeasureAsync(() => api.GetAsync(path, Cancellation), HttpStatusCode.OK, PerformanceHarness.ReadPace, Cancellation);

        PerformanceHarness.Report(path, stats);
        Assert.True(stats.P95 <= 1000, $"{path}: p95 {stats.P95:F1} ms exceeds 1000 ms; record it and add migration 0003 (TS1.02).");
        await PerformanceHarness.RefillAsync(Cancellation);
    }
}
