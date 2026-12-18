using System.Net;
using ProtectYou.Api.IntegrationTests.Identity;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Domain.SharedKernel;
using static ProtectYou.Api.IntegrationTests.Caseload.CaseloadHttp;

namespace ProtectYou.Api.IntegrationTests.Caseload;

/// <summary>
/// Task T5.04, E08 "All open claims" (design.md E08; LLD-6; LD-11; FR-103, FR-107, FR-12…FR-17). Each case filters on an
/// <c>assigneeId</c> of a user the test created, so the shared database's other claims never enter an assertion.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class OpenClaimsTests(TestDatabase database) : IAsyncLifetime
{
    private const string OpenPath = "/api/caseload/open";
    private readonly IdentityWorkbenchFactory factory = new(database);

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public async Task Open_lists_every_open_claim_of_the_assignee_with_cost_type_columns_and_totals_for_either_role()
    {
        using var client = factory.CreateClient();
        var (_, user) = await NewUserAsync(factory, client);
        var (managerToken, _) = await NewUserAsync(factory, client, Role.Manager);
        var me = CaseloadScenario.ActorOf(user);
        var scenario = new CaseloadScenario(factory.Services, factory.Time);
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);
        var one = await scenario.LodgeAsync("IN", "One Claimant", 5);
        await scenario.PickUpAsync(one, me);
        await scenario.SetReserveAsync(one, me, CostType.Indemnity, "1000.00");
        await scenario.SetReserveAsync(one, me, CostType.Expense, "100.00");
        await scenario.SetFollowUpAsync(one, me, today.AddDays(1));
        var two = await scenario.LodgeAsync("UK", "Two Claimant", 2);
        await scenario.PickUpAsync(two, me);
        await scenario.SetReserveAsync(two, me, CostType.Indemnity, "200.00");
        await scenario.SetFollowUpAsync(two, me, today.AddDays(2));
        var three = await scenario.LodgeAsync("IN", "Three Claimant", 1);
        await scenario.PickUpAsync(three, me);
        var closed = await scenario.LodgeAsync("IN", "Closed Claimant", 4);
        await scenario.PickUpAsync(closed, me);
        await scenario.WithdrawAsync(closed, me);

        using var response = await GetAsync(client, OpenPath + "?assigneeId=" + user.Id, managerToken);
        var body = await BodyAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["items", "page", "pageSize", "totalCount", "asOf", "totals"], body.Select(p => p.Key).ToArray());
        Assert.Equal(3, (int)body["totalCount"]!);
        var items = body["items"]!.AsArray();
        Assert.Equal([three.Value, one.Value, two.Value], items.Select(i => (string?)i!["claimNumber"]).ToArray());
        Assert.Equal(
            ["claimNumber", "claimantName", "status", "market", "line", "assignee", "flags", "ageDays", "followUpDate", "indemnityOutstanding", "expenseOutstanding"],
            items[0]!.AsObject().Select(p => p.Key).ToArray());
        Assert.Equal(user.Id, (Guid)items[1]!["assignee"]!["id"]!);
        Assert.Equal(user.DisplayName, (string?)items[1]!["assignee"]!["displayName"]);
        Assert.Equal("1000.00", (string?)items[1]!["indemnityOutstanding"]!["amount"]);
        Assert.Equal("100.00", (string?)items[1]!["expenseOutstanding"]!["amount"]);
        Assert.Equal("INR", (string?)items[1]!["expenseOutstanding"]!["currency"]);
        Assert.Equal("0.00", (string?)items[0]!["indemnityOutstanding"]!["amount"]);
        Assert.Equal(["NoReserveSet", "NoFollowUpDate"], items[0]!["flags"]!.AsArray().Select(f => (string?)f).ToArray());

        var totals = body["totals"]!.AsArray();
        Assert.Equal(["GBP", "INR"], totals.Select(t => (string?)t!["currency"]).ToArray());
        Assert.Equal("200.00", (string?)totals[0]!["outstanding"]!["amount"]);
        Assert.Equal("200.00", (string?)totals[0]!["indemnityOutstanding"]!["amount"]);
        Assert.Equal("0.00", (string?)totals[0]!["expenseOutstanding"]!["amount"]);
        Assert.Equal("1100.00", (string?)totals[1]!["outstanding"]!["amount"]);
        Assert.Equal("1000.00", (string?)totals[1]!["indemnityOutstanding"]!["amount"]);
        Assert.Equal("100.00", (string?)totals[1]!["expenseOutstanding"]!["amount"]);
    }

    [Fact]
    public async Task Open_filters_by_status_market_and_assignee_and_pages_with_totals_over_the_whole_set()
    {
        using var client = factory.CreateClient();
        var (token, user) = await NewUserAsync(factory, client);
        var (_, other) = await NewUserAsync(factory, client);
        var me = CaseloadScenario.ActorOf(user);
        var scenario = new CaseloadScenario(factory.Services, factory.Time);
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);
        var one = await scenario.LodgeAsync("IN", "One Claimant", 5);
        await scenario.PickUpAsync(one, me);
        await scenario.SetReserveAsync(one, me, CostType.Indemnity, "1000.00");
        await scenario.SetFollowUpAsync(one, me, today.AddDays(1));
        var two = await scenario.LodgeAsync("UK", "Two Claimant", 2);
        await scenario.PickUpAsync(two, me);
        await scenario.SetReserveAsync(two, me, CostType.Indemnity, "200.00");
        await scenario.SetFollowUpAsync(two, me, today.AddDays(2));
        var theirs = await scenario.LodgeAsync("IN", "Theirs Claimant", 2);
        await scenario.PickUpAsync(theirs, CaseloadScenario.ActorOf(other));

        using var paged = await GetAsync(client, $"{OpenPath}?assigneeId={user.Id}&pageSize=1&page=2", token);
        var page = await BodyAsync(paged);
        Assert.Equal(2, (int)page["totalCount"]!);
        Assert.Equal([two.Value], page["items"]!.AsArray().Select(i => (string?)i!["claimNumber"]).ToArray());
        Assert.Equal(2, page["totals"]!.AsArray().Count);

        using var market = await GetAsync(client, $"{OpenPath}?assigneeId={user.Id}&market=UK", token);
        Assert.Equal([two.Value], (await BodyAsync(market))["items"]!.AsArray().Select(i => (string?)i!["claimNumber"]).ToArray());

        using var status = await GetAsync(client, $"{OpenPath}?assigneeId={user.Id}&status=Approved", token);
        Assert.Equal(0, (int)(await BodyAsync(status))["totalCount"]!);

        using var closedStatus = await GetAsync(client, $"{OpenPath}?assigneeId={user.Id}&status=Closed", token);
        Assert.Equal(0, (int)(await BodyAsync(closedStatus))["totalCount"]!);

        var everyone = await AllItemsAsync(client, OpenPath, token);
        Assert.Contains(theirs.Value, everyone.Select(i => (string?)i["claimNumber"]));
        Assert.Contains(one.Value, everyone.Select(i => (string?)i["claimNumber"]));
    }

    [Fact]
    public async Task Open_includes_unassigned_lodged_claims_with_no_assignee()
    {
        using var client = factory.CreateClient();
        var (token, _) = await NewUserAsync(factory, client);
        var scenario = new CaseloadScenario(factory.Services, factory.Time);
        var lodged = await scenario.LodgeAsync("UK", "Lodged Claimant", 1);

        var rows = await AllItemsAsync(client, OpenPath + "?status=Lodged", token);

        var row = rows.Single(i => (string?)i["claimNumber"] == lodged.Value);
        Assert.Null(row["assignee"]);
        Assert.Equal("Lodged", (string?)row["status"]);
    }

    [Theory]
    [InlineData("pageSize=0", "pageSize")]
    [InlineData("pageSize=51", "pageSize")]
    [InlineData("assigneeId=not-a-guid", "assigneeId")]
    [InlineData("status=Bogus", "status")]
    [InlineData("status=1", "status")]
    [InlineData("market=ZZ", "market")]
    public async Task A_bad_query_gets_400_VALIDATION_FAILED_for_that_parameter(string query, string field)
    {
        using var client = factory.CreateClient();
        var (token, _) = await NewUserAsync(factory, client);

        using var response = await GetAsync(client, OpenPath + "?" + query, token);
        var body = await BodyAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("VALIDATION_FAILED", (string?)body["code"]);
        Assert.Equal([field], body["errors"]!.AsObject().Select(p => p.Key).ToArray());
    }

    [Fact]
    public async Task Without_a_token_the_list_gets_401_UNAUTHENTICATED()
    {
        using var client = factory.CreateClient();

        using var response = await GetAsync(client, OpenPath, bearer: null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("UNAUTHENTICATED", (string?)(await BodyAsync(response))["code"]);
    }
}
