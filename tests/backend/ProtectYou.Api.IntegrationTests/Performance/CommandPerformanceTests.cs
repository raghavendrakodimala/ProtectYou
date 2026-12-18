using System.Globalization;
using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Performance;

/// <summary>
/// Task T8.09: command performance on the D1 seed (NFR-12d; [SDN] 6.2 and 6.3). Each command, including the stale-change
/// check, the repeated-instruction check, the all-or-nothing change and the audit record, is called 20 times to warm up
/// and 200 times timed with a fresh idempotency key on every call; p95 at most 300 ms and p99 at most 500 ms. Refusals
/// (stale version, rule breach) meet the same budget. Excluded from default and CI runs by the category.
/// </summary>
[Collection(TestDatabase.Collection)]
[Trait("Category", "Performance")]
public sealed class CommandPerformanceTests(TestDatabase database) : IAsyncLifetime
{
    private const int Calls = PerformanceHarness.WarmUp + PerformanceHarness.Timed;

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

    [Fact]
    public async Task Follow_up_date_and_reserve_changes_meet_NFR_12d()
    {
        // UK-MOT-000124 is InAssessment and assigned to adjuster.a. Each call changes the figure, so none is a no-change.
        var number = "UK-MOT-000124";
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
        Check("follow-up date", followUp);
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
        Check("set reserve", reserve);
    }

    [Fact]
    public async Task Payment_request_send_and_cancel_meet_NFR_12d()
    {
        // UK-MOT-000123 is Approved with an Indemnity reserve of 3,000.00 and a GBP 500.00 excess. The first payment takes the
        // excess (untimed); every later one is gross 4.00 with no excess.
        var number = "UK-MOT-000123";
        var summary = await api.GetAsync($"/api/claims/{number}", Cancellation);
        var claimantId = summary.Body.GetProperty("claimant").GetProperty("id").GetGuid();
        var version = summary.Version;

        var first = await RequestAsync("600.00");
        Assert.Equal(HttpStatusCode.Created, first.Status);
        version = first.Version;

        var sendNumbers = new List<int>();
        var requested = await PerformanceHarness.MeasureAsync(async _ => await TrackAsync(sendNumbers), [HttpStatusCode.Created], PerformanceHarness.CommandPace, Cancellation);
        Check("request payment", requested);
        await PerformanceHarness.RefillAsync(Cancellation);

        var sent = await PerformanceHarness.MeasureAsync(
            async i =>
            {
                var response = await api.PostAsync($"/api/claims/{number}/payments/{sendNumbers[i].ToString(CultureInfo.InvariantCulture)}/send", null, version, Cancellation);
                version = response.Status == HttpStatusCode.OK ? response.Version : version;
                return response;
            },
            [HttpStatusCode.OK],
            PerformanceHarness.CommandPace,
            Cancellation);
        Check("send payment", sent);
        await PerformanceHarness.RefillAsync(Cancellation);

        var cancelNumbers = new List<int>();
        for (var i = 0; i < Calls; i++)
        {
            Assert.Equal(HttpStatusCode.Created, (await TrackAsync(cancelNumbers)).Status);
            await Task.Delay(PerformanceHarness.CommandPace, Cancellation);
        }

        await PerformanceHarness.RefillAsync(Cancellation);
        var cancelled = await PerformanceHarness.MeasureAsync(
            async i =>
            {
                var response = await api.PostAsync($"/api/claims/{number}/payments/{cancelNumbers[i].ToString(CultureInfo.InvariantCulture)}/cancel", new { reason = "Cancelled after the payee details changed." }, version, Cancellation);
                version = response.Status == HttpStatusCode.OK ? response.Version : version;
                return response;
            },
            [HttpStatusCode.OK],
            PerformanceHarness.CommandPace,
            Cancellation);
        Check("cancel payment", cancelled);

        Task<ApiResponse> RequestAsync(string gross) =>
            api.PostAsync(
                $"/api/claims/{number}/payments",
                new { costType = "Indemnity", payeeType = "Claimant", payeeId = claimantId, expenseLabel = (string?)null, grossAmount = gross, retryOfPaymentNumber = (int?)null },
                version,
                Cancellation);

        async Task<ApiResponse> TrackAsync(List<int> numbers)
        {
            var response = await RequestAsync("4.00");
            if (response.Status == HttpStatusCode.Created)
            {
                version = response.Version;
                numbers.Add(int.Parse(response.Location![(response.Location!.LastIndexOf('/') + 1)..], CultureInfo.InvariantCulture));
            }

            return response;
        }
    }

    [Fact]
    public async Task Refusals_meet_the_same_budget()
    {
        // A stale version (412) and an invalid transition (409: pick up a claim that is already picked up), each with a fresh key.
        var number = "UK-MOT-000124";
        var current = (await api.GetAsync($"/api/claims/{number}", Cancellation)).Version;

        var stale = await PerformanceHarness.MeasureAsync(
            _ => api.PostAsync($"/api/claims/{number}/follow-up-date", new { followUpDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) }, current - 1, Cancellation),
            [HttpStatusCode.PreconditionFailed],
            PerformanceHarness.CommandPace,
            Cancellation);
        Check("stale version refusal", stale);
        await PerformanceHarness.RefillAsync(Cancellation);

        var invalid = await PerformanceHarness.MeasureAsync(
            _ => api.PostAsync($"/api/claims/{number}/pick-up", null, current, Cancellation),
            [HttpStatusCode.Conflict],
            PerformanceHarness.CommandPace,
            Cancellation);
        Check("invalid transition refusal", invalid);
    }

    private static void Check(string name, PerformanceHarness.Stats stats)
    {
        PerformanceHarness.Report(name, stats);
        Assert.True(stats.P95 <= 300, $"{name}: p95 {stats.P95:F1} ms exceeds 300 ms.");
        Assert.True(stats.P99 <= 500, $"{name}: p99 {stats.P99:F1} ms exceeds 500 ms.");
    }
}
