using System.Diagnostics;
using System.Globalization;
using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Performance;

/// <summary>
/// Task T8.09: API read performance on the D1 seed (NFR-12a, NFR-12b, NFR-12c; [SDN] 6.2 and 6.3; HLD-8.3). Run on demand
/// in Release: 20 warm-up calls, then 200 timed calls per endpoint, p95 and p99 asserted. Reads (lists, claim summary,
/// history page): p95 at most 200 ms, p99 at most 400 ms. Search by claim number (the claim summary read, LD-01): p95 at
/// most 300 ms. All open claims summary: p95 at most 300 ms. Excluded from default and CI runs by the category.
/// The D2 tests (<c>Dataset=D2</c>, T8.10) are a separate set.
/// </summary>
[Collection(TestDatabase.Collection)]
[Trait("Category", "Performance")]
public sealed class ReadPerformanceTests(TestDatabase database) : IAsyncLifetime
{
    private readonly WorkbenchFactory factory = new(database);

    private WorkbenchApiSession api = null!;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await factory.ReseedAsync();
        var password = factory.Services.GetRequiredService<IConfiguration>()["Demo:Password"]!;
        api = await WorkbenchApiSession.SignInAsync(factory.CreateClient(), "adjuster.a", password, Cancellation);
    }

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Theory]
    [InlineData("/api/caseload/mine?page=1&pageSize=50")]
    [InlineData("/api/caseload/unassigned?page=1&pageSize=50")]
    [InlineData("/api/caseload/open?page=1&pageSize=50")]
    [InlineData("/api/caseload/closed?page=1&pageSize=50")]
    [InlineData("/api/claims/UK-MOT-000101/history?order=newest&limit=50")]
    public async Task Lists_and_history_meet_NFR_12a(string path)
    {
        var stats = await PerformanceHarness.MeasureAsync(() => api.GetAsync(path, Cancellation), HttpStatusCode.OK, PerformanceHarness.ReadPace, Cancellation);

        PerformanceHarness.Report(path, stats);
        Assert.True(stats.P95 <= 200, $"{path}: p95 {stats.P95:F1} ms exceeds 200 ms.");
        Assert.True(stats.P99 <= 400, $"{path}: p99 {stats.P99:F1} ms exceeds 400 ms.");
        await PerformanceHarness.RefillAsync(Cancellation);
    }

    [Fact]
    public async Task Claim_summary_meets_NFR_12a()
    {
        var stats = await PerformanceHarness.MeasureAsync(() => api.GetAsync("/api/claims/UK-MOT-000101", Cancellation), HttpStatusCode.OK, PerformanceHarness.ReadPace, Cancellation);

        PerformanceHarness.Report("claim summary", stats);
        Assert.True(stats.P95 <= 200, $"claim summary: p95 {stats.P95:F1} ms exceeds 200 ms.");
        Assert.True(stats.P99 <= 400, $"claim summary: p99 {stats.P99:F1} ms exceeds 400 ms.");
        await PerformanceHarness.RefillAsync(Cancellation);
    }

    [Fact]
    public async Task Search_by_claim_number_meets_NFR_12b()
    {
        // Search is the claim summary read; the number is typed in lower case and padded, as a user would (LD-01).
        var stats = await PerformanceHarness.MeasureAsync(() => api.GetAsync("/api/claims/uk-mot-000123", Cancellation), HttpStatusCode.OK, PerformanceHarness.ReadPace, Cancellation);

        PerformanceHarness.Report("search", stats);
        Assert.True(stats.P95 <= 300, $"search: p95 {stats.P95:F1} ms exceeds 300 ms.");
        await PerformanceHarness.RefillAsync(Cancellation);
    }

    [Fact]
    public async Task All_open_claims_summary_meets_NFR_12c()
    {
        var stats = await PerformanceHarness.MeasureAsync(() => api.GetAsync("/api/caseload/open/summary", Cancellation), HttpStatusCode.OK, PerformanceHarness.ReadPace, Cancellation);

        PerformanceHarness.Report("open summary", stats);
        Assert.True(stats.P95 <= 300, $"open summary: p95 {stats.P95:F1} ms exceeds 300 ms.");
        await PerformanceHarness.RefillAsync(Cancellation);
    }
}

/// <summary>
/// The measuring harness of the Performance category (NFR-12; [SDN] 6.3): 20 warm-up calls, then 200 timed calls, p95 and
/// p99 by the nearest-rank method, figures written to the test output for the README. Calls are spaced so that a single
/// signed-in user stays inside the rate limiter's refill rate (design.md HLD-6.16; the limits are not changed for the
/// run, and the spacing is outside the timed section).
/// </summary>
internal static class PerformanceHarness
{
    /// <summary>Warm-up calls before timing.</summary>
    public const int WarmUp = 20;

    /// <summary>Timed calls.</summary>
    public const int Timed = 200;

    /// <summary>Spacing between read calls (reads refill at 150 tokens a second).</summary>
    public static readonly TimeSpan ReadPace = TimeSpan.FromMilliseconds(8);

    /// <summary>Spacing between command calls (commands refill at 50 tokens a second).</summary>
    public static readonly TimeSpan CommandPace = TimeSpan.FromMilliseconds(25);

    /// <summary>Waits for the token buckets to refill between measurements.</summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task that completes after the pause.</returns>
    public static Task RefillAsync(CancellationToken ct) => Task.Delay(TimeSpan.FromSeconds(3), ct);

    /// <summary>Runs the same call 20 + 200 times and returns the timings of the timed calls.</summary>
    /// <param name="call">The call.</param>
    /// <param name="expected">The status every call must return.</param>
    /// <param name="pace">The minimum spacing between call starts.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The statistics.</returns>
    public static Task<Stats> MeasureAsync(Func<Task<ApiResponse>> call, HttpStatusCode expected, TimeSpan pace, CancellationToken ct) =>
        MeasureAsync(_ => call(), [expected], pace, ct);

    /// <summary>Runs a numbered call 20 + 200 times (the number is 0-based) and returns the timings of the timed calls.</summary>
    /// <param name="call">The call, given its 0-based index.</param>
    /// <param name="expected">The statuses a call may return (a refusal is one of them).</param>
    /// <param name="pace">The minimum spacing between call starts.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The statistics.</returns>
    public static async Task<Stats> MeasureAsync(Func<int, Task<ApiResponse>> call, HttpStatusCode[] expected, TimeSpan pace, CancellationToken ct)
    {
        var samples = new List<double>(Timed);
        for (var i = 0; i < WarmUp + Timed; i++)
        {
            var started = Stopwatch.GetTimestamp();
            var response = await call(i);
            var elapsed = Stopwatch.GetElapsedTime(started);

            Assert.True(expected.Contains(response.Status), $"Call {i} returned {(int)response.Status}.");
            if (i >= WarmUp)
            {
                samples.Add(elapsed.TotalMilliseconds);
            }

            if (elapsed < pace)
            {
                await Task.Delay(pace - elapsed, ct);
            }
        }

        samples.Sort();
        return new Stats(Percentile(samples, 0.95), Percentile(samples, 0.99), samples[^1]);
    }

    /// <summary>Writes the figures to the test output (for the README).</summary>
    /// <param name="name">What was measured.</param>
    /// <param name="stats">Its statistics.</param>
    public static void Report(string name, Stats stats) =>
        TestContext.Current.SendDiagnosticMessage(string.Create(CultureInfo.InvariantCulture, $"PERF {name}: p95 {stats.P95:F1} ms, p99 {stats.P99:F1} ms, max {stats.Max:F1} ms"));

    private static double Percentile(List<double> sorted, double fraction) =>
        sorted[Math.Clamp((int)Math.Ceiling(fraction * sorted.Count) - 1, 0, sorted.Count - 1)];

    /// <summary>Timing statistics in milliseconds.</summary>
    /// <param name="P95">The 95th percentile.</param>
    /// <param name="P99">The 99th percentile.</param>
    /// <param name="Max">The slowest call.</param>
    public sealed record Stats(double P95, double P99, double Max);
}
