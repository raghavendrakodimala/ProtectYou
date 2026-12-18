using System.Net;
using System.Text.Json.Nodes;
using ProtectYou.Api.IntegrationTests.Identity;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Domain.SharedKernel;
using static ProtectYou.Api.IntegrationTests.Caseload.CaseloadHttp;

namespace ProtectYou.Api.IntegrationTests.Caseload;

/// <summary>
/// Task T5.03, E06 "My open claims" and E07 "Unassigned" (design.md E06, E07; LLD-6; LD-11; FR-08, FR-09, FR-12…FR-17). Claims
/// are arranged through the Domain commands for users created by the test, so every assertion names the facts that made it.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class MineAndUnassignedTests(TestDatabase database) : IAsyncLifetime
{
    private const string MinePath = "/api/caseload/mine";
    private const string UnassignedPath = "/api/caseload/unassigned";
    private readonly IdentityWorkbenchFactory factory = new(database);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public async Task Mine_lists_the_adjusters_open_claims_flagged_first_then_by_follow_up_with_per_currency_totals()
    {
        using var client = factory.CreateClient();
        var (token, user) = await NewUserAsync(factory, client);
        var me = CaseloadScenario.ActorOf(user);
        var scenario = new CaseloadScenario(factory.Services, factory.Time);
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);

        var one = await Open(scenario, me, "IN", "One Claimant", 5, today.AddDays(1), "1000.00");
        var two = await Open(scenario, me, "IN", "Two Claimant", 3, today.AddDays(2), "400.00", expense: "100.00");
        var three = await scenario.LodgeAsync("IN", "Three Claimant", 1);
        await scenario.PickUpAsync(three, me);
        var four = await Open(scenario, me, "UK", "Four Claimant", 2, today.AddDays(3), "200.00");

        using var response = await GetAsync(client, MinePath, token);
        var body = await BodyAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["items", "page", "pageSize", "totalCount", "asOf", "totals"], body.Select(p => p.Key).ToArray());
        Assert.Equal(1, (int)body["page"]!);
        Assert.Equal(50, (int)body["pageSize"]!);
        Assert.Equal(4, (int)body["totalCount"]!);
        Assert.Equal(factory.Time.GetUtcNow(), (DateTimeOffset)body["asOf"]!);

        var items = body["items"]!.AsArray();
        Assert.Equal([three.Value, one.Value, two.Value, four.Value], items.Select(i => (string?)i!["claimNumber"]).ToArray());
        Assert.Equal(
            ["claimNumber", "claimantName", "status", "market", "line", "flags", "ageDays", "followUpDate", "outstanding"],
            items[0]!.AsObject().Select(p => p.Key).ToArray());
        Assert.Equal(["NoReserveSet", "NoFollowUpDate"], items[0]!["flags"]!.AsArray().Select(f => (string?)f).ToArray());
        Assert.Equal("Three Claimant", (string?)items[0]!["claimantName"]);
        Assert.Equal("InAssessment", (string?)items[1]!["status"]);
        Assert.Equal("Motor", (string?)items[1]!["line"]);
        Assert.Empty(items[1]!["flags"]!.AsArray());
        Assert.Equal(5, (int)items[1]!["ageDays"]!);
        Assert.Equal(today.AddDays(1).ToString("yyyy-MM-dd"), (string?)items[1]!["followUpDate"]);
        Assert.Equal("1000.00", (string?)items[1]!["outstanding"]!["amount"]);
        Assert.Equal("INR", (string?)items[1]!["outstanding"]!["currency"]);
        Assert.Equal("500.00", (string?)items[2]!["outstanding"]!["amount"]);
        Assert.Equal("200.00", (string?)items[3]!["outstanding"]!["amount"]);
        Assert.Equal("GBP", (string?)items[3]!["outstanding"]!["currency"]);

        var totals = body["totals"]!.AsArray();
        Assert.Equal(["GBP", "INR"], totals.Select(t => (string?)t!["currency"]).ToArray());
        Assert.Equal("200.00", (string?)totals[0]!["outstanding"]!["amount"]);
        Assert.Equal("1500.00", (string?)totals[1]!["outstanding"]!["amount"]);
        Assert.Null(totals[1]!["indemnityOutstanding"]);
        Assert.Null(totals[1]!["expenseOutstanding"]);
    }

    [Fact]
    public async Task Mine_pages_the_list_but_totals_cover_the_whole_filtered_set()
    {
        using var client = factory.CreateClient();
        var (token, user) = await NewUserAsync(factory, client);
        var me = CaseloadScenario.ActorOf(user);
        var scenario = new CaseloadScenario(factory.Services, factory.Time);
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);
        await Open(scenario, me, "IN", "One Claimant", 5, today.AddDays(1), "1000.00");
        await Open(scenario, me, "IN", "Two Claimant", 3, today.AddDays(2), "400.00");
        var three = await Open(scenario, me, "UK", "Three Claimant", 2, today.AddDays(3), "200.00");

        using var second = await GetAsync(client, MinePath + "?pageSize=2&page=2", token);
        var body = await BodyAsync(second);

        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(3, (int)body["totalCount"]!);
        Assert.Equal(2, (int)body["page"]!);
        Assert.Equal(2, (int)body["pageSize"]!);
        Assert.Equal([three.Value], body["items"]!.AsArray().Select(i => (string?)i!["claimNumber"]).ToArray());
        Assert.Equal("1400.00", (string?)body["totals"]!.AsArray().Single(t => (string?)t!["currency"] == "INR")!["outstanding"]!["amount"]);

        using var market = await GetAsync(client, MinePath + "?market=UK", token);
        var uk = await BodyAsync(market);
        Assert.Equal([three.Value], uk["items"]!.AsArray().Select(i => (string?)i!["claimNumber"]).ToArray());
        Assert.Equal(["GBP"], uk["totals"]!.AsArray().Select(t => (string?)t!["currency"]).ToArray());

        using var status = await GetAsync(client, MinePath + "?status=Approved", token);
        var none = await BodyAsync(status);
        Assert.Equal(0, (int)none["totalCount"]!);
        Assert.Empty(none["items"]!.AsArray());
    }

    [Fact]
    public async Task Mine_leaves_out_other_adjusters_claims_and_unassigned_ones()
    {
        using var client = factory.CreateClient();
        var (token, user) = await NewUserAsync(factory, client);
        var (_, other) = await NewUserAsync(factory, client);
        var scenario = new CaseloadScenario(factory.Services, factory.Time);
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);
        var mine = await Open(scenario, CaseloadScenario.ActorOf(user), "IN", "Mine Claimant", 3, today.AddDays(1), "100.00");
        await Open(scenario, CaseloadScenario.ActorOf(other), "IN", "Other Claimant", 3, today.AddDays(1), "100.00");
        await scenario.LodgeAsync("IN", "Unassigned Claimant", 3);

        using var response = await GetAsync(client, MinePath, token);
        var body = await BodyAsync(response);

        Assert.Equal([mine.Value], body["items"]!.AsArray().Select(i => (string?)i!["claimNumber"]).ToArray());
    }

    [Fact]
    public async Task Mine_keeps_a_closed_claim_with_a_reply_owed_in_its_last_assignees_list_and_drops_other_closed_ones()
    {
        using var client = factory.CreateClient();
        var (token, user) = await NewUserAsync(factory, client);
        var me = CaseloadScenario.ActorOf(user);
        var scenario = new CaseloadScenario(factory.Services, factory.Time);
        var withReply = await scenario.LodgeAsync("IN", "Reply Claimant", 4);
        await scenario.PickUpAsync(withReply, me);
        await scenario.WithdrawAsync(withReply, me);
        await scenario.LogReplyAsync(withReply, me);
        var withoutReply = await scenario.LodgeAsync("IN", "Quiet Claimant", 4);
        await scenario.PickUpAsync(withoutReply, me);
        await scenario.WithdrawAsync(withoutReply, me);

        using var response = await GetAsync(client, MinePath, token);
        var body = await BodyAsync(response);

        var item = Assert.Single(body["items"]!.AsArray());
        Assert.Equal(withReply.Value, (string?)item!["claimNumber"]);
        Assert.Equal("Closed", (string?)item["status"]);
        Assert.Equal(["ReplyOwed"], item["flags"]!.AsArray().Select(f => (string?)f).ToArray());
        Assert.Equal(1, (int)body["totalCount"]!);
    }

    [Fact]
    public async Task Unassigned_lists_lodged_claims_without_an_assignee_oldest_reported_first()
    {
        using var client = factory.CreateClient();
        var (token, user) = await NewUserAsync(factory, client);
        var scenario = new CaseloadScenario(factory.Services, factory.Time);
        var old = await scenario.LodgeAsync("IN", "Old Claimant", 3);
        var recent = await scenario.LodgeAsync("UK", "Recent Claimant", 1);
        var taken = await scenario.LodgeAsync("IN", "Taken Claimant", 2);
        await scenario.PickUpAsync(taken, CaseloadScenario.ActorOf(user));

        using var response = await GetAsync(client, UnassignedPath + "?pageSize=50", token);
        var body = await BodyAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var numbers = body["items"]!.AsArray().Select(i => (string?)i!["claimNumber"]).ToList();
        Assert.Contains(old.Value, numbers);
        Assert.Contains(recent.Value, numbers);
        Assert.DoesNotContain(taken.Value, numbers);
        Assert.True(numbers.IndexOf(old.Value) < numbers.IndexOf(recent.Value));
        var oldRow = body["items"]!.AsArray().Single(i => (string?)i!["claimNumber"] == old.Value)!;
        Assert.Equal("Lodged", (string?)oldRow["status"]);
        Assert.Equal(["PickUpOverdue"], oldRow["flags"]!.AsArray().Select(f => (string?)f).ToArray());
        Assert.Equal("0.00", (string?)oldRow["outstanding"]!["amount"]);
        Assert.All(
            body["items"]!.AsArray(),
            i => Assert.Equal("Lodged", (string?)i!["status"]));
        Assert.NotNull(body["totals"]);

        using var uk = await GetAsync(client, UnassignedPath + "?market=UK&pageSize=50", token);
        var ukNumbers = (await BodyAsync(uk))["items"]!.AsArray().Select(i => (string?)i!["claimNumber"]).ToList();
        Assert.Contains(recent.Value, ukNumbers);
        Assert.DoesNotContain(old.Value, ukNumbers);
    }

    [Theory]
    [InlineData(MinePath, "pageSize=51", "pageSize")]
    [InlineData(MinePath, "pageSize=0", "pageSize")]
    [InlineData(MinePath, "pageSize=abc", "pageSize")]
    [InlineData(MinePath, "page=0", "page")]
    [InlineData(MinePath, "status=Bogus", "status")]
    [InlineData(MinePath, "status=1", "status")]
    [InlineData(MinePath, "status=inassessment", "status")]
    [InlineData(MinePath, "market=ZZ", "market")]
    [InlineData(UnassignedPath, "pageSize=51", "pageSize")]
    [InlineData(UnassignedPath, "page=-1", "page")]
    [InlineData(UnassignedPath, "market=ZZ", "market")]
    public async Task A_bad_query_gets_400_VALIDATION_FAILED_for_that_parameter(string path, string query, string field)
    {
        using var client = factory.CreateClient();
        var (token, _) = await NewUserAsync(factory, client);

        using var response = await GetAsync(client, path + "?" + query, token);
        var body = await BodyAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("VALIDATION_FAILED", (string?)body["code"]);
        Assert.Equal([field], body["errors"]!.AsObject().Select(p => p.Key).ToArray());
    }

    [Theory]
    [InlineData(MinePath)]
    [InlineData(UnassignedPath)]
    public async Task Without_a_token_the_lists_get_401_UNAUTHENTICATED(string path)
    {
        using var client = factory.CreateClient();

        using var response = await GetAsync(client, path, bearer: null);
        var body = await BodyAsync(response);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("UNAUTHENTICATED", (string?)body["code"]);
    }

    [Theory]
    [InlineData(MinePath)]
    [InlineData(UnassignedPath)]
    public async Task A_manager_gets_403_ROLE_NOT_PERMITTED(string path)
    {
        using var client = factory.CreateClient();
        var (token, _) = await NewUserAsync(factory, client, Role.Manager);

        using var response = await GetAsync(client, path, token);
        var body = await BodyAsync(response);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("ROLE_NOT_PERMITTED", (string?)body["code"]);
        Assert.Equal("Claims Managers have view-only access.", (string?)body["detail"]);
    }

    private static async Task<ProtectYou.Domain.Claims.ClaimNumber> Open(
        CaseloadScenario scenario,
        Actor me,
        string market,
        string claimant,
        double reportedDaysAgo,
        DateOnly followUp,
        string indemnity,
        string? expense = null)
    {
        var number = await scenario.LodgeAsync(market, claimant, reportedDaysAgo);
        await scenario.PickUpAsync(number, me);
        await scenario.SetReserveAsync(number, me, CostType.Indemnity, indemnity);
        if (expense is not null)
        {
            await scenario.SetReserveAsync(number, me, CostType.Expense, expense);
        }

        await scenario.SetFollowUpAsync(number, me, followUp);
        return number;
    }
}
