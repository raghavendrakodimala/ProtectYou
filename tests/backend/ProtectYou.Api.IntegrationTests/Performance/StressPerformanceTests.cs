using System.Globalization;
using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Performance;

/// <summary>
/// Task T8.10: the NFR-12e measurements on D2 (5,000 claims, about 50 events each; [SDN] 6.1). Report only: no timing
/// assertion; p95 and p99 go to the test output for the README (20 warm-up calls, then 200 timed calls, as in T8.09; the
/// harness still requires the expected status). Reads and commands are measured; the dashboard is added once TS1 exists.
/// Uses the D2 fixture, which seeds D2 once and never reseeds D1.
/// </summary>
[Collection(StressDatabaseFixture.Collection)]
[Trait("Category", "Performance")]
[Trait("Dataset", "D2")]
public sealed class StressPerformanceTests(StressDatabaseFixture fixture) : IAsyncLifetime
{
    /// <summary>The first stress claim (a UK motor claim, Settled, with about 50 events).</summary>
    private const string StressClaimNumber = "UK-MOT-500000";

    private readonly WorkbenchFactory factory = new(fixture.Database);

    private WorkbenchApiSession api = null!;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        var password = factory.Services.GetRequiredService<IConfiguration>()["Demo:Password"]!;
        api = await WorkbenchApiSession.SignInAsync(factory.CreateClient(), "adjuster.a", password, Cancellation);
    }

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Theory]
    [InlineData("/api/caseload/mine?page=1&pageSize=50")]
    [InlineData("/api/caseload/unassigned?page=1&pageSize=50")]
    [InlineData("/api/caseload/open?page=1&pageSize=50")]
    [InlineData("/api/caseload/closed?page=1&pageSize=50")]
    [InlineData("/api/caseload/open/summary")]
    [InlineData("/api/claims/" + StressClaimNumber)]
    [InlineData("/api/claims/" + StressClaimNumber + "/history?order=newest&limit=50")]
    public async Task Reads_on_D2_are_reported(string path)
    {
        var stats = await PerformanceHarness.MeasureAsync(() => api.GetAsync(path, Cancellation), HttpStatusCode.OK, PerformanceHarness.ReadPace, Cancellation);

        PerformanceHarness.Report($"D2 {path}", stats);
        await PerformanceHarness.RefillAsync(Cancellation);
    }

    [Fact]
    public async Task Follow_up_date_and_reserve_commands_on_D2_are_reported()
    {
        // UK-MOT-000124 (D1 seed rows kept in D2) is InAssessment and assigned to adjuster.a; each call changes the figure.
        const string number = "UK-MOT-000124";
        var version = (await api.GetAsync($"/api/claims/{number}", Cancellation)).Version;

        var followUp = await PerformanceHarness.MeasureAsync(
            async i =>
            {
                var date = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1 + i).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var response = await api.PostAsync($"/api/claims/{number}/follow-up-date", new { followUpDate = date }, version, Cancellation);
                version = response.Status == HttpStatusCode.OK ? response.Version : version;
                return response;
            },
            [HttpStatusCode.OK],
            PerformanceHarness.CommandPace,
            Cancellation);
        PerformanceHarness.Report("D2 follow-up date", followUp);
        await PerformanceHarness.RefillAsync(Cancellation);

        var reserve = await PerformanceHarness.MeasureAsync(
            async i =>
            {
                var total = (2600 + i).ToString("F2", CultureInfo.InvariantCulture);
                var response = await api.PostAsync($"/api/claims/{number}/reserves", new { costType = "Indemnity", newTotal = total, reason = "Reserve revised after the repairer's updated estimate." }, version, Cancellation);
                version = response.Status == HttpStatusCode.OK ? response.Version : version;
                return response;
            },
            [HttpStatusCode.OK],
            PerformanceHarness.CommandPace,
            Cancellation);
        PerformanceHarness.Report("D2 set reserve", reserve);
    }
}
