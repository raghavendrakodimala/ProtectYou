using System.Net;
using ProtectYou.Api.IntegrationTests.Identity;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Domain.SharedKernel;
using static ProtectYou.Api.IntegrationTests.Caseload.CaseloadHttp;

namespace ProtectYou.Api.IntegrationTests.Caseload;

/// <summary>
/// Task T5.04, E09 open summary (design.md E09; LLD-6; HLD-6.7; FR-104…FR-106; AC-54.1, AC-55.1; code audit T9.10 B-1, B-2).
/// Every case filters on an <c>assigneeId</c> of a user the test created, so the figures are exactly the ones its claims make.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class OpenSummaryTests(TestDatabase database) : IAsyncLifetime
{
    private const string SummaryPath = "/api/caseload/open/summary";
    private readonly IdentityWorkbenchFactory factory = new(database);

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public async Task Summary_gives_exposure_per_currency_market_and_line_counts_and_open_count_for_either_role()
    {
        using var client = factory.CreateClient();
        var (_, user) = await NewUserAsync(factory, client);
        var (managerToken, _) = await NewUserAsync(factory, client, Role.Manager);
        await ArrangeAsync(user);

        using var response = await GetAsync(client, SummaryPath + "?assigneeId=" + user.Id, managerToken);
        var body = await BodyAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            ["asOf", "exposure", "countsByStatus", "countsByFlag", "unassignedLodged", "openCount"],
            body.Select(p => p.Key).ToArray());
        Assert.Equal(factory.Time.GetUtcNow(), (DateTimeOffset)body["asOf"]!);
        Assert.Equal(4, (int)body["openCount"]!);
        Assert.Equal(0, (int)body["unassignedLodged"]!);

        var exposure = body["exposure"]!.AsArray();
        Assert.Equal(["GBP", "INR"], exposure.Select(e => (string?)e!["currency"]).ToArray());

        // GBP: one UK claim, Indemnity 200.00 reserved, nothing paid.
        AssertMoney("200.00", "GBP", exposure[0]!["indemnityOutstanding"]);
        AssertMoney("0.00", "GBP", exposure[0]!["expenseOutstanding"]);
        AssertMoney("200.00", "GBP", exposure[0]!["totalOutstanding"]);
        AssertMoney("200.00", "GBP", exposure[0]!["totalIncurred"]);

        // INR: Indemnity reserved 2000.00 + 500.00, 1000.00 of it paid net of the 500.00 excess; Expense 100.00 reserved.
        var inr = exposure[1]!;
        AssertMoney("1500.00", "INR", inr["indemnityOutstanding"]);
        AssertMoney("100.00", "INR", inr["expenseOutstanding"]);
        AssertMoney("1600.00", "INR", inr["totalOutstanding"]);
        AssertMoney("2500.00", "INR", inr["indemnityIncurred"]);
        AssertMoney("100.00", "INR", inr["expenseIncurred"]);
        AssertMoney("2600.00", "INR", inr["totalIncurred"]);
        var line = Assert.Single(inr["lines"]!.AsArray())!;
        Assert.Equal("IN", (string?)line["market"]);
        Assert.Equal("Motor", (string?)line["line"]);
        AssertMoney("1600.00", "INR", line["totalOutstanding"]);
        AssertMoney("2600.00", "INR", line["totalIncurred"]);
        Assert.Equal(
            ["market", "line", "indemnityOutstanding", "expenseOutstanding", "totalOutstanding", "indemnityIncurred", "expenseIncurred", "totalIncurred"],
            line.AsObject().Select(p => p.Key).ToArray());

        Assert.Equal(["Lodged", "InAssessment", "AwaitingInformation", "Approved"], body["countsByStatus"]!.AsObject().Select(p => p.Key).ToArray());
        Assert.Equal(0, (int)body["countsByStatus"]!["Lodged"]!);
        Assert.Equal(3, (int)body["countsByStatus"]!["InAssessment"]!);
        Assert.Equal(1, (int)body["countsByStatus"]!["Approved"]!);
        Assert.Equal(
            ["FollowUpOverdue", "ReplyOwed", "PickUpOverdue", "CoverageAlert", "NoReserveSet", "NoFollowUpDate", "PaymentNeedsAction"],
            body["countsByFlag"]!.AsObject().Select(p => p.Key).ToArray());
        Assert.Equal(1, (int)body["countsByFlag"]!["NoReserveSet"]!);
        Assert.Equal(1, (int)body["countsByFlag"]!["NoFollowUpDate"]!);
        Assert.Equal(0, (int)body["countsByFlag"]!["ReplyOwed"]!);
    }

    [Fact]
    public async Task Summary_follows_the_list_filters()
    {
        using var client = factory.CreateClient();
        var (token, user) = await NewUserAsync(factory, client);
        await ArrangeAsync(user);

        using var status = await GetAsync(client, $"{SummaryPath}?assigneeId={user.Id}&status=InAssessment", token);
        var inAssessment = await BodyAsync(status);
        Assert.Equal(3, (int)inAssessment["openCount"]!);
        Assert.Equal(0, (int)inAssessment["countsByStatus"]!["Approved"]!);
        AssertMoney("500.00", "INR", inAssessment["exposure"]!.AsArray().Single(e => (string?)e!["currency"] == "INR")!["indemnityOutstanding"]);

        using var market = await GetAsync(client, $"{SummaryPath}?assigneeId={user.Id}&market=UK", token);
        var uk = await BodyAsync(market);
        Assert.Equal(1, (int)uk["openCount"]!);
        Assert.Equal(["GBP"], uk["exposure"]!.AsArray().Select(e => (string?)e!["currency"]).ToArray());

        using var none = await GetAsync(client, $"{SummaryPath}?assigneeId={user.Id}&status=Lodged", token);
        var lodged = await BodyAsync(none);
        Assert.Equal(0, (int)lodged["openCount"]!);
        Assert.Empty(lodged["exposure"]!.AsArray());
        Assert.Equal(0, (int)lodged["unassignedLodged"]!);
        Assert.Equal(7, lodged["countsByFlag"]!.AsObject().Count);
    }

    [Fact]
    public async Task Summary_counts_unassigned_lodged_claims_separately()
    {
        using var client = factory.CreateClient();
        var (token, _) = await NewUserAsync(factory, client);
        var scenario = new CaseloadScenario(factory.Services, factory.Time);
        await scenario.LodgeAsync("IN", "Lodged One", 1);
        await scenario.LodgeAsync("IN", "Lodged Two", 1);

        using var response = await GetAsync(client, SummaryPath, token);
        var body = await BodyAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True((int)body["unassignedLodged"]! >= 2);
        Assert.True((int)body["countsByStatus"]!["Lodged"]! >= (int)body["unassignedLodged"]!);
        Assert.True((int)body["openCount"]! >= (int)body["unassignedLodged"]!);
    }

    [Theory]
    [InlineData("status=7", "status")]
    [InlineData("status=Bogus", "status")]
    [InlineData("assigneeId=not-a-guid", "assigneeId")]
    [InlineData("market=ZZ", "market")]
    public async Task A_bad_query_gets_400_VALIDATION_FAILED_for_that_parameter(string query, string field)
    {
        using var client = factory.CreateClient();
        var (token, _) = await NewUserAsync(factory, client);

        using var response = await GetAsync(client, SummaryPath + "?" + query, token);
        var body = await BodyAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("VALIDATION_FAILED", (string?)body["code"]);
        Assert.Equal([field], body["errors"]!.AsObject().Select(p => p.Key).ToArray());
    }

    [Fact]
    public async Task Without_a_token_the_summary_gets_401_UNAUTHENTICATED()
    {
        using var client = factory.CreateClient();

        using var response = await GetAsync(client, SummaryPath, bearer: null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("UNAUTHENTICATED", (string?)(await BodyAsync(response))["code"]);
    }

    private static void AssertMoney(string amount, string currency, System.Text.Json.Nodes.JsonNode? money)
    {
        Assert.Equal(amount, (string?)money!["amount"]);
        Assert.Equal(currency, (string?)money["currency"]);
    }

    /// <summary>Three InAssessment claims and one Approved claim (one Indemnity payment confirmed), one claim flagged.</summary>
    private async Task ArrangeAsync(ProtectYou.Domain.Identity.User user)
    {
        var me = CaseloadScenario.ActorOf(user);
        var scenario = new CaseloadScenario(factory.Services, factory.Time);
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);

        var approved = await scenario.LodgeAsync("IN", "Approved Claimant", 5);
        await scenario.PickUpAsync(approved, me);
        await scenario.SetReserveAsync(approved, me, CostType.Indemnity, "2000.00");
        await scenario.SetReserveAsync(approved, me, CostType.Expense, "100.00");
        await scenario.SetFollowUpAsync(approved, me, today.AddDays(1));
        await scenario.PayIndemnityAsync(approved, me, "1500.00");

        var india = await scenario.LodgeAsync("IN", "India Claimant", 3);
        await scenario.PickUpAsync(india, me);
        await scenario.SetReserveAsync(india, me, CostType.Indemnity, "500.00");
        await scenario.SetFollowUpAsync(india, me, today.AddDays(2));

        var uk = await scenario.LodgeAsync("UK", "UK Claimant", 2);
        await scenario.PickUpAsync(uk, me);
        await scenario.SetReserveAsync(uk, me, CostType.Indemnity, "200.00");
        await scenario.SetFollowUpAsync(uk, me, today.AddDays(3));

        var flagged = await scenario.LodgeAsync("IN", "Flagged Claimant", 1);
        await scenario.PickUpAsync(flagged, me);
    }
}
