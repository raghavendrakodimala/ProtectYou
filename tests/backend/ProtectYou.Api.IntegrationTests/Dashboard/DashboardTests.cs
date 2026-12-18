using System.Net;
using System.Text.Json.Nodes;
using ProtectYou.Api.IntegrationTests.Caseload;
using ProtectYou.Api.IntegrationTests.Identity;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Domain.Identity;
using ProtectYou.Domain.SharedKernel;
using static ProtectYou.Api.IntegrationTests.Caseload.CaseloadHttp;

namespace ProtectYou.Api.IntegrationTests.Dashboard;

/// <summary>
/// Task TS1.01, E41 manager dashboard (design.md E41, LLD-6 "S1 dashboard", API DTOs "S1 dashboard"; FR-133…FR-138;
/// AC-65.1…AC-65.15; H40, H46…H48). Every case filters on the <c>adjusterId</c> of a user the test created, so the
/// figures are exactly the ones its claims make in the shared test database. The period is given explicitly (a window
/// ending today), except in the default-period case, so the cases do not depend on the day of the month they run.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class DashboardTests(TestDatabase database) : IAsyncLifetime
{
    private const string DashboardPath = "/api/dashboard";
    private readonly IdentityWorkbenchFactory factory = new(database);

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    private DateOnly Today => DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);

    [Fact]
    public async Task The_manager_gets_every_tile_for_the_book_and_the_period()
    {
        using var client = factory.CreateClient();
        var (_, adjuster) = await NewUserAsync(factory, client);
        var (managerToken, _) = await NewUserAsync(factory, client, Role.Manager);
        var me = CaseloadScenario.ActorOf(adjuster);
        var scenario = new CaseloadScenario(factory.Services, factory.Time);

        // A: IN, 3 days old, picked up after 72 h; B: UK, 1 day old, picked up after 24 h; C: IN, 40 days old, no reserve, no follow-up.
        var a = await scenario.LodgeAsync("IN", "Dashboard A", 3);
        await scenario.PickUpAsync(a, me);
        await scenario.SetReserveAsync(a, me, CostType.Indemnity, "500.00");
        await scenario.SetFollowUpAsync(a, me, Today.AddDays(1));
        var b = await scenario.LodgeAsync("UK", "Dashboard B", 1);
        await scenario.PickUpAsync(b, me);
        await scenario.SetReserveAsync(b, me, CostType.Indemnity, "200.00");
        await scenario.SetReserveAsync(b, me, CostType.Expense, "50.00");
        await scenario.SetFollowUpAsync(b, me, Today.AddDays(2));
        var c = await scenario.LodgeAsync("IN", "Dashboard C", 40);
        await scenario.PickUpAsync(c, me);

        using var response = await GetAsync(client, Query(adjuster.Id, daysBack: 60), managerToken);
        var body = await BodyAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["asOf", "filters", "workload", "ageing", "serviceLevels", "quality", "money"], body.Select(p => p.Key).ToArray());
        Assert.Equal(factory.Time.GetUtcNow(), (DateTimeOffset)body["asOf"]!);

        var filters = body["filters"]!;
        Assert.Null(filters["market"]);
        Assert.Null(filters["line"]);
        Assert.Equal(adjuster.Id, (Guid)filters["adjuster"]!["id"]!);
        Assert.Equal(adjuster.DisplayName, (string?)filters["adjuster"]!["displayName"]);
        Assert.Equal(Today.AddDays(-60).ToString("yyyy-MM-dd"), (string?)filters["periodFrom"]);
        Assert.Equal(Today.ToString("yyyy-MM-dd"), (string?)filters["periodTo"]);

        var workload = body["workload"]!;
        Assert.Equal(
            ["Lodged:0", "InAssessment:3", "AwaitingInformation:0", "Approved:0"],
            workload["openByStatus"]!.AsArray().Select(s => $"{(string?)s!["status"]}:{(int)s["count"]!}").ToArray());
        Assert.Equal(workload["openByStatus"]!.AsArray().Sum(s => (int)s!["count"]!), (int)workload["openTotal"]!);
        Assert.Equal(0, (int)workload["unassignedLodged"]!);
        Assert.Equal(
            ["FollowUpOverdue:0", "ReplyOwed:0", "PickUpOverdue:0", "CoverageAlert:0", "NoReserveSet:1", "NoFollowUpDate:1", "PaymentNeedsAction:0"],
            workload["flagCounts"]!.AsArray().Select(f => $"{(string?)f!["flag"]}:{(int)f["count"]!}").ToArray());
        var load = Assert.Single(workload["perAdjuster"]!.AsArray())!;
        Assert.Equal(adjuster.Id, (Guid)load["adjuster"]!["id"]!);
        Assert.Equal(3, (int)load["open"]!);
        Assert.Equal(1, (int)load["flagged"]!);

        var ageing = body["ageing"]!;
        Assert.Equal(
            ["0-7:2", "8-30:0", "31-90:1", "91-:0"],
            ageing["buckets"]!.AsArray().Select(k => $"{(int)k!["fromDays"]!}-{(int?)k["toDays"]}:{(int)k["count"]!}").ToArray());
        Assert.Equal(c.Value, (string?)ageing["oldest"]!["claimNumber"]);
        Assert.Equal(40, (int)ageing["oldest"]!["ageDays"]!);

        var levels = body["serviceLevels"]!;
        Assert.Equal(1, (int)levels["pickUpWithin48h"]!["numerator"]!);
        Assert.Equal(3, (int)levels["pickUpWithin48h"]!["denominator"]!);
        Assert.Equal(33, (int)levels["pickUpWithin48h"]!["ratePercent"]!);
        Assert.True((bool)levels["pickUpWithin48h"]!["usesPeriod"]!);
        Assert.Equal(0, (int)levels["pastPickUpDeadline"]!);
        Assert.Equal(0, (int)levels["followUpsOverdue"]!);
        Assert.Equal(1, (int)levels["inOpenBeyondSettlementDays"]!["count"]!);
        Assert.Equal(30, (int)levels["inOpenBeyondSettlementDays"]!["settlementDays"]!);

        var quality = body["quality"]!;
        Assert.Equal(0, (int)quality["reopenRate"]!["numerator"]!);
        Assert.Equal(0, (int)quality["reopenRate"]!["denominator"]!);
        Assert.Null(quality["reopenRate"]!["ratePercent"]);
        Assert.Empty(quality["reopens"]!.AsArray());
        Assert.Equal(0, (int)quality["reopenTotal"]!);
        Assert.Equal(0, (int)quality["averageDaysToClose"]!["count"]!);
        Assert.Null(quality["averageDaysToClose"]!["days"]);

        var money = body["money"]!.AsArray();
        Assert.Equal(["GBP", "INR"], money.Select(t => (string?)t!["currency"]).ToArray());
        Assert.Equal(
            ["UK:Motor:Indemnity", "UK:Motor:Expense"],
            money[0]!["lines"]!.AsArray().Select(l => $"{(string?)l!["market"]}:{(string?)l["line"]}:{(string?)l["costType"]}").ToArray());
        AssertMoney("200.00", "GBP", money[0]!["lines"]![0]!["outstanding"]);
        AssertMoney("0.00", "GBP", money[0]!["lines"]![0]!["paid"]);
        AssertMoney("200.00", "GBP", money[0]!["lines"]![0]!["incurred"]);
        AssertMoney("50.00", "GBP", money[0]!["lines"]![1]!["outstanding"]);
        AssertMoney("500.00", "INR", money[1]!["lines"]![0]!["outstanding"]);
        AssertMoney("0.00", "INR", money[1]!["lines"]![1]!["outstanding"]);
        // LD-33: the server's headline totals and the per market and line totals, each within its own currency.
        AssertMoney("250.00", "GBP", money[0]!["outstanding"]);
        AssertMoney("0.00", "GBP", money[0]!["paid"]);
        AssertMoney("250.00", "GBP", money[0]!["incurred"]);
        Assert.Equal(["UK:Motor"], money[0]!["lineTotals"]!.AsArray().Select(l => $"{(string?)l!["market"]}:{(string?)l["line"]}").ToArray());
        AssertMoney("250.00", "GBP", money[0]!["lineTotals"]![0]!["outstanding"]);
        AssertMoney("500.00", "INR", money[1]!["outstanding"]);
        AssertMoney("500.00", "INR", money[1]!["lineTotals"]![0]!["outstanding"]);
        Assert.Equal(0, (int)money[1]!["waitingCount"]!);
        AssertMoney("0.00", "INR", money[1]!["waitingAmount"]);
        Assert.Equal(0, (int)money[1]!["failed"]!["count"]!);
        Assert.True((bool)money[1]!["failed"]!["usesPeriod"]!);
    }

    [Fact]
    public async Task The_period_filters_only_the_period_figures_and_the_book_ignores_it()
    {
        using var client = factory.CreateClient();
        var (_, adjuster) = await NewUserAsync(factory, client);
        var (managerToken, _) = await NewUserAsync(factory, client, Role.Manager);
        var me = CaseloadScenario.ActorOf(adjuster);
        var scenario = new CaseloadScenario(factory.Services, factory.Time);

        // D: reported 95 days ago (outside the 5-day period); E: reported 2 days ago, picked up at exactly 48 h (inside the period).
        var d = await scenario.LodgeAsync("IN", "Dashboard D", 95);
        await scenario.PickUpAsync(d, me);
        await scenario.SetReserveAsync(d, me, CostType.Indemnity, "300.00");
        await scenario.SetFollowUpAsync(d, me, Today.AddDays(5));
        var e = await scenario.LodgeAsync("IN", "Dashboard E", 2);
        await scenario.PickUpAsync(e, me);
        await scenario.SetReserveAsync(e, me, CostType.Indemnity, "100.00");
        await scenario.SetFollowUpAsync(e, me, Today.AddDays(5));

        using var response = await GetAsync(client, Query(adjuster.Id, daysBack: 5), managerToken);
        var body = await BodyAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        // AC-65.15: the 95-day claim is in the workload, the over-90 bucket, the oldest claim and the outstanding.
        Assert.Equal(2, (int)body["workload"]!["openByStatus"]![1]!["count"]!);
        Assert.Equal(1, (int)body["ageing"]!["buckets"]![3]!["count"]!);
        Assert.Equal(d.Value, (string?)body["ageing"]!["oldest"]!["claimNumber"]);
        Assert.Equal(95, (int)body["ageing"]!["oldest"]!["ageDays"]!);
        Assert.Equal(1, (int)body["serviceLevels"]!["inOpenBeyondSettlementDays"]!["count"]!);
        AssertMoney("400.00", "INR", body["money"]![0]!["lines"]![0]!["outstanding"]);
        // The pick-up rate counts only the claim reported in the period: 1 of 1, and exactly 48 h is within.
        var rate = body["serviceLevels"]!["pickUpWithin48h"]!;
        Assert.Equal(1, (int)rate["numerator"]!);
        Assert.Equal(1, (int)rate["denominator"]!);
        Assert.Equal(100, (int)rate["ratePercent"]!);
    }

    [Fact]
    public async Task Quality_gives_the_reopen_rate_with_its_counts_each_reopen_the_outcome_mix_and_the_average_days_to_close()
    {
        using var client = factory.CreateClient();
        var (_, adjuster) = await NewUserAsync(factory, client);
        var (managerToken, _) = await NewUserAsync(factory, client, Role.Manager);
        var me = CaseloadScenario.ActorOf(adjuster);
        var scenario = new CaseloadScenario(factory.Services, factory.Time);

        // Two claims closed 10 and 20 days after the report (AC-65.12), then a third closed and reopened (AC-65.10).
        var withdrawn = await scenario.LodgeAsync("UK", "Dashboard Withdrawn", 10);
        await scenario.PickUpAsync(withdrawn, me);
        await scenario.WithdrawAsync(withdrawn, me);
        var declined = await scenario.LodgeAsync("UK", "Dashboard Declined", 20);
        await scenario.PickUpAsync(declined, me);
        await scenario.DeclineAsync(declined, me, "NotCovered");
        var reopened = await scenario.LodgeAsync("UK", "Dashboard Reopened", 5);
        await scenario.PickUpAsync(reopened, me);
        await scenario.WithdrawAsync(reopened, me);
        factory.Time.Advance(TimeSpan.FromHours(1));
        await scenario.ReopenAsync(reopened, me, "Late invoice from Kestrel Surveys received after closure.");

        using var response = await GetAsync(client, Query(adjuster.Id, daysBack: 60), managerToken);
        var quality = (await BodyAsync(response))["quality"]!;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, (int)quality["reopenRate"]!["numerator"]!);
        Assert.Equal(3, (int)quality["reopenRate"]!["denominator"]!);
        Assert.Equal(33, (int)quality["reopenRate"]!["ratePercent"]!);
        Assert.True((bool)quality["reopenRate"]!["usesPeriod"]!);
        Assert.Equal(1, (int)quality["reopenTotal"]!);
        var reopen = Assert.Single(quality["reopens"]!.AsArray())!;
        Assert.Equal(["claimNumber", "reopenedAt", "reason"], reopen.AsObject().Select(p => p.Key).ToArray());
        Assert.Equal(reopened.Value, (string?)reopen["claimNumber"]);
        Assert.Equal("Late invoice from Kestrel Surveys received after closure.", (string?)reopen["reason"]);
        // PostgreSQL keeps whole microseconds, the clock has 100 ns ticks (as T5.05).
        var clock = factory.Time.GetUtcNow();
        Assert.Equal(clock.AddTicks(-(clock.Ticks % 10)), (DateTimeOffset)reopen["reopenedAt"]!);
        Assert.Equal(
            ["settled", "declined", "withdrawn", "duplicate", "usesPeriod"],
            quality["outcomeMix"]!.AsObject().Select(p => p.Key).ToArray());
        Assert.Equal(0, (int)quality["outcomeMix"]!["settled"]!);
        Assert.Equal(1, (int)quality["outcomeMix"]!["declined"]!);
        Assert.Equal(1, (int)quality["outcomeMix"]!["withdrawn"]!);
        Assert.Equal(0, (int)quality["outcomeMix"]!["duplicate"]!);
        Assert.Equal(2, (int)quality["averageDaysToClose"]!["count"]!);
        Assert.Equal(15.0m, (decimal)quality["averageDaysToClose"]!["days"]!);
    }

    [Fact]
    public async Task Reopens_are_listed_newest_first_and_only_for_claims_reported_in_the_period()
    {
        using var client = factory.CreateClient();
        var (_, adjuster) = await NewUserAsync(factory, client);
        var (managerToken, _) = await NewUserAsync(factory, client, Role.Manager);
        var me = CaseloadScenario.ActorOf(adjuster);
        var scenario = new CaseloadScenario(factory.Services, factory.Time);

        var older = await scenario.LodgeAsync("UK", "Dashboard Older", 4);
        await scenario.PickUpAsync(older, me);
        await scenario.WithdrawAsync(older, me);
        await scenario.ReopenAsync(older, me, "Closed in error, the claimant replied.");
        var newer = await scenario.LodgeAsync("UK", "Dashboard Newer", 3);
        await scenario.PickUpAsync(newer, me);
        await scenario.WithdrawAsync(newer, me);
        factory.Time.Advance(TimeSpan.FromHours(2));
        await scenario.ReopenAsync(newer, me, "Late invoice received after closure.");
        var outside = await scenario.LodgeAsync("UK", "Dashboard Outside", 30);
        await scenario.PickUpAsync(outside, me);
        await scenario.WithdrawAsync(outside, me);
        await scenario.ReopenAsync(outside, me, "Reported before the period.");

        using var response = await GetAsync(client, Query(adjuster.Id, daysBack: 10), managerToken);
        var quality = (await BodyAsync(response))["quality"]!;

        Assert.Equal(
            [newer.Value, older.Value],
            quality["reopens"]!.AsArray().Select(r => (string?)r!["claimNumber"]).ToArray());
        Assert.Equal(2, (int)quality["reopenTotal"]!);
        Assert.Equal(2, (int)quality["reopenRate"]!["numerator"]!);
        Assert.Equal(2, (int)quality["reopenRate"]!["denominator"]!);
        Assert.Equal(100, (int)quality["reopenRate"]!["ratePercent"]!);
    }

    [Fact]
    public async Task Money_gives_one_tile_per_currency_with_the_waiting_payments_and_the_failed_payments_of_the_period()
    {
        using var client = factory.CreateClient();
        var (_, adjuster) = await NewUserAsync(factory, client);
        var (managerToken, _) = await NewUserAsync(factory, client, Role.Manager);
        var me = CaseloadScenario.ActorOf(adjuster);
        var scenario = new CaseloadScenario(factory.Services, factory.Time);

        // GBP: a waiting payment (gross 1300.00 less the 500.00 excess = 800.00) and a failed one; INR: a Confirmed payment.
        var waiting = await scenario.LodgeAsync("UK", "Dashboard Waiting", 2);
        await scenario.PickUpAsync(waiting, me);
        await scenario.SetReserveAsync(waiting, me, CostType.Indemnity, "2000.00");
        await scenario.RequestIndemnityPaymentAsync(waiting, me, "1300.00");
        var failed = await scenario.LodgeAsync("UK", "Dashboard Failed", 2);
        await scenario.PickUpAsync(failed, me);
        await scenario.SetReserveAsync(failed, me, CostType.Indemnity, "2000.00");
        await scenario.RequestIndemnityPaymentAsync(failed, me, "1000.00");
        await scenario.RejectPaymentAsync(failed, me);
        var paid = await scenario.LodgeAsync("IN", "Dashboard Paid", 2);
        await scenario.PickUpAsync(paid, me);
        await scenario.SetReserveAsync(paid, me, CostType.Indemnity, "2000.00");
        await scenario.PayIndemnityAsync(paid, me, "1500.00");

        using var response = await GetAsync(client, Query(adjuster.Id, daysBack: 10), managerToken);
        var money = (await BodyAsync(response))["money"]!.AsArray();

        Assert.Equal(["GBP", "INR"], money.Select(t => (string?)t!["currency"]).ToArray());
        var gbp = money[0]!;
        Assert.Equal(1, (int)gbp["waitingCount"]!);
        AssertMoney("800.00", "GBP", gbp["waitingAmount"]);
        Assert.Equal(1, (int)gbp["failed"]!["count"]!);
        var inr = money[1]!;
        Assert.Equal(0, (int)inr["waitingCount"]!);
        Assert.Equal(0, (int)inr["failed"]!["count"]!);
        // INR Indemnity: reserve 2000.00, 1000.00 paid net of the excess, 1000.00 outstanding, 2000.00 incurred.
        var indemnity = inr["lines"]![0]!;
        AssertMoney("1000.00", "INR", indemnity["outstanding"]);
        AssertMoney("1000.00", "INR", indemnity["paid"]);
        AssertMoney("2000.00", "INR", indemnity["incurred"]);
        AssertMoney("1000.00", "INR", inr["paid"]);

        // The failed payment belongs to a claim reported 2 days ago: outside a period that ended yesterday-and-before.
        using var earlier = await GetAsync(
            client,
            $"{DashboardPath}?adjusterId={adjuster.Id}&periodFrom={Today.AddDays(-60):yyyy-MM-dd}&periodTo={Today.AddDays(-5):yyyy-MM-dd}",
            managerToken);
        var earlierMoney = (await BodyAsync(earlier))["money"]!.AsArray();
        Assert.Equal(0, (int)earlierMoney[0]!["failed"]!["count"]!);
        Assert.Equal(1, (int)earlierMoney[0]!["waitingCount"]!);
    }

    [Fact]
    public async Task Market_and_line_filters_apply_to_every_figure_and_the_IN_tile_is_only_offered_for_IN_or_all_markets()
    {
        using var client = factory.CreateClient();
        var (_, adjuster) = await NewUserAsync(factory, client);
        var (managerToken, _) = await NewUserAsync(factory, client, Role.Manager);
        var me = CaseloadScenario.ActorOf(adjuster);
        var scenario = new CaseloadScenario(factory.Services, factory.Time);
        var india = await scenario.LodgeAsync("IN", "Dashboard India", 40);
        await scenario.PickUpAsync(india, me);
        await scenario.SetReserveAsync(india, me, CostType.Indemnity, "100.00");
        var uk = await scenario.LodgeAsync("UK", "Dashboard UK", 2);
        await scenario.PickUpAsync(uk, me);
        await scenario.SetReserveAsync(uk, me, CostType.Indemnity, "200.00");

        using var ukResponse = await GetAsync(client, Query(adjuster.Id, daysBack: 60) + "&market=UK&line=Motor", managerToken);
        var ukBody = await BodyAsync(ukResponse);
        Assert.Equal("UK", (string?)ukBody["filters"]!["market"]);
        Assert.Equal("Motor", (string?)ukBody["filters"]!["line"]);
        Assert.Equal(1, (int)ukBody["workload"]!["openByStatus"]![1]!["count"]!);
        Assert.Null(ukBody["serviceLevels"]!["inOpenBeyondSettlementDays"]);
        Assert.Equal(["GBP"], ukBody["money"]!.AsArray().Select(t => (string?)t!["currency"]).ToArray());

        using var inResponse = await GetAsync(client, Query(adjuster.Id, daysBack: 60) + "&market=IN", managerToken);
        var inBody = await BodyAsync(inResponse);
        Assert.Equal(1, (int)inBody["serviceLevels"]!["inOpenBeyondSettlementDays"]!["count"]!);
        Assert.Equal(["INR"], inBody["money"]!.AsArray().Select(t => (string?)t!["currency"]).ToArray());

        using var property = await GetAsync(client, Query(adjuster.Id, daysBack: 60) + "&line=Property", managerToken);
        var propertyBody = await BodyAsync(property);
        Assert.Equal(0, (int)propertyBody["workload"]!["openByStatus"]![1]!["count"]!);
        Assert.Empty(propertyBody["money"]!.AsArray());
        Assert.Null(propertyBody["ageing"]!["oldest"]);
        Assert.Equal(0, (int)propertyBody["ageing"]!["buckets"]![0]!["count"]!);
    }

    [Fact]
    public async Task Without_a_period_the_dashboard_covers_the_current_month_by_reported_date()
    {
        using var client = factory.CreateClient();
        var (_, adjuster) = await NewUserAsync(factory, client);
        var (managerToken, _) = await NewUserAsync(factory, client, Role.Manager);

        using var response = await GetAsync(client, $"{DashboardPath}?adjusterId={adjuster.Id}", managerToken);
        var filters = (await BodyAsync(response))["filters"]!;

        var today = Today;
        var first = new DateOnly(today.Year, today.Month, 1);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(first.ToString("yyyy-MM-dd"), (string?)filters["periodFrom"]);
        Assert.Equal(first.AddMonths(1).AddDays(-1).ToString("yyyy-MM-dd"), (string?)filters["periodTo"]);
    }

    [Fact]
    public async Task An_unassigned_lodged_claim_is_counted_in_the_workload_and_never_names_an_adjuster()
    {
        using var client = factory.CreateClient();
        var (managerToken, _) = await NewUserAsync(factory, client, Role.Manager);
        var scenario = new CaseloadScenario(factory.Services, factory.Time);
        await scenario.LodgeAsync("IN", "Dashboard Unassigned", 1);

        using var response = await GetAsync(client, "/api/dashboard?market=IN", managerToken);
        var workload = (await BodyAsync(response))["workload"]!;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True((int)workload["unassignedLodged"]! >= 1);
        Assert.True((int)workload["openByStatus"]![0]!["count"]! >= (int)workload["unassignedLodged"]!);
    }

    [Fact]
    public async Task An_adjuster_gets_403_MANAGER_ONLY()
    {
        using var client = factory.CreateClient();
        var (adjusterToken, _) = await NewUserAsync(factory, client);

        using var response = await GetAsync(client, DashboardPath, adjusterToken);
        var body = await BodyAsync(response);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("MANAGER_ONLY", (string?)body["code"]);
    }

    [Fact]
    public async Task Without_a_token_the_dashboard_gets_401_UNAUTHENTICATED()
    {
        using var client = factory.CreateClient();

        using var response = await GetAsync(client, DashboardPath, bearer: null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("UNAUTHENTICATED", (string?)(await BodyAsync(response))["code"]);
    }

    [Theory]
    [InlineData("market=ZZ", "market")]
    [InlineData("line=Bogus", "line")]
    [InlineData("line=1", "line")]
    [InlineData("adjusterId=not-a-guid", "adjusterId")]
    [InlineData("periodFrom=2026-13-01", "periodFrom")]
    [InlineData("periodTo=01/12/2026", "periodTo")]
    [InlineData("periodFrom=2026-12-31&periodTo=2026-12-01", "periodTo")]
    public async Task A_bad_query_gets_400_VALIDATION_FAILED_for_that_parameter(string query, string field)
    {
        using var client = factory.CreateClient();
        var (managerToken, _) = await NewUserAsync(factory, client, Role.Manager);

        using var response = await GetAsync(client, DashboardPath + "?" + query, managerToken);
        var body = await BodyAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("VALIDATION_FAILED", (string?)body["code"]);
        Assert.Equal([field], body["errors"]!.AsObject().Select(p => p.Key).ToArray());
    }

    private string Query(Guid adjusterId, int daysBack) =>
        $"{DashboardPath}?adjusterId={adjusterId}&periodFrom={Today.AddDays(-daysBack):yyyy-MM-dd}&periodTo={Today:yyyy-MM-dd}";

    private static void AssertMoney(string amount, string currency, JsonNode? money)
    {
        Assert.Equal(amount, (string?)money!["amount"]);
        Assert.Equal(currency, (string?)money["currency"]);
    }
}
