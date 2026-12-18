using System.Net;
using ProtectYou.Api.IntegrationTests.Identity;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Domain.SharedKernel;
using static ProtectYou.Api.IntegrationTests.Caseload.CaseloadHttp;

namespace ProtectYou.Api.IntegrationTests.Caseload;

/// <summary>
/// Task T5.05, E10 closed claims (design.md E10; LLD-6; FR-10, FR-12; DOM-107; code audit T9.09 and T9.11 B3). The shared
/// database holds other tests' closed claims, so each case follows the pages and looks for its own claims by number.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class ClosedClaimsTests(TestDatabase database) : IAsyncLifetime
{
    private const string ClosedPath = "/api/caseload/closed";
    private readonly IdentityWorkbenchFactory factory = new(database);

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public async Task Closed_lists_outcome_decline_reason_closure_instant_and_paid_per_cost_type_latest_closure_first()
    {
        using var client = factory.CreateClient();
        var (_, user) = await NewUserAsync(factory, client);
        var (managerToken, _) = await NewUserAsync(factory, client, Role.Manager);
        var me = CaseloadScenario.ActorOf(user);
        var scenario = new CaseloadScenario(factory.Services, factory.Time);

        var declined = await scenario.LodgeAsync("UK", "Declined Claimant", 6);
        await scenario.PickUpAsync(declined, me);
        await scenario.DeclineAsync(declined, me, "NotCovered");
        await scenario.LogReplyAsync(declined, me);
        var declinedAt = ToMicroseconds(factory.Time.GetUtcNow());

        factory.Time.Advance(TimeSpan.FromMinutes(5));
        var settled = await scenario.LodgeAsync("IN", "Settled Claimant", 4);
        await scenario.PickUpAsync(settled, me);
        await scenario.SetReserveAsync(settled, me, CostType.Indemnity, "2000.00");
        await scenario.PayIndemnityAsync(settled, me, "1500.00");
        await scenario.SettleAsync(settled, me);
        var settledAt = ToMicroseconds(factory.Time.GetUtcNow());

        var rows = await AllItemsAsync(client, ClosedPath, managerToken);

        var numbers = rows.Select(r => (string?)r["claimNumber"]).ToList();
        Assert.True(numbers.IndexOf(settled.Value) >= 0 && numbers.IndexOf(settled.Value) < numbers.IndexOf(declined.Value));
        var settledRow = rows.Single(r => (string?)r["claimNumber"] == settled.Value);
        var declinedRow = rows.Single(r => (string?)r["claimNumber"] == declined.Value);
        Assert.Equal(
            ["claimNumber", "claimantName", "market", "line", "outcome", "declineReason", "closedAt", "indemnityPaid", "expensePaid", "flags"],
            settledRow.AsObject().Select(p => p.Key).ToArray());
        Assert.Equal("Settled", (string?)settledRow["outcome"]);
        Assert.Null(settledRow["declineReason"]);
        Assert.Equal(settledAt, (DateTimeOffset)settledRow["closedAt"]!);
        Assert.Equal("1000.00", (string?)settledRow["indemnityPaid"]!["amount"]);
        Assert.Equal("INR", (string?)settledRow["indemnityPaid"]!["currency"]);
        Assert.Equal("0.00", (string?)settledRow["expensePaid"]!["amount"]);
        Assert.Equal("Settled Claimant", (string?)settledRow["claimantName"]);

        Assert.Equal("Declined", (string?)declinedRow["outcome"]);
        Assert.Equal("NotCovered", (string?)declinedRow["declineReason"]);
        Assert.Equal(declinedAt, (DateTimeOffset)declinedRow["closedAt"]!);
        Assert.Equal("0.00", (string?)declinedRow["indemnityPaid"]!["amount"]);
        Assert.Equal("GBP", (string?)declinedRow["indemnityPaid"]!["currency"]);
        Assert.Equal(["ReplyOwed"], declinedRow["flags"]!.AsArray().Select(f => (string?)f).ToArray());
    }

    /// <summary>PostgreSQL <c>timestamptz</c> keeps microseconds, so the instant the database returns is the clock's, truncated.</summary>
    private static DateTimeOffset ToMicroseconds(DateTimeOffset instant) => instant.AddTicks(-(instant.Ticks % 10));

    [Fact]
    public async Task Closed_filters_by_market_pages_and_carries_no_totals()
    {
        using var client = factory.CreateClient();
        var (token, user) = await NewUserAsync(factory, client);
        var me = CaseloadScenario.ActorOf(user);
        var scenario = new CaseloadScenario(factory.Services, factory.Time);
        var uk = await scenario.LodgeAsync("UK", "UK Claimant", 3);
        await scenario.PickUpAsync(uk, me);
        await scenario.WithdrawAsync(uk, me);
        var india = await scenario.LodgeAsync("IN", "India Claimant", 3);
        await scenario.PickUpAsync(india, me);
        await scenario.WithdrawAsync(india, me);

        using var response = await GetAsync(client, ClosedPath + "?market=UK&pageSize=1", token);
        var body = await BodyAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["items", "page", "pageSize", "totalCount", "asOf", "totals"], body.Select(p => p.Key).ToArray());
        Assert.Null(body["totals"]);
        Assert.Equal(1, (int)body["pageSize"]!);
        Assert.Equal(factory.Time.GetUtcNow(), (DateTimeOffset)body["asOf"]!);
        Assert.Single(body["items"]!.AsArray());

        var ukRows = await AllItemsAsync(client, ClosedPath + "?market=UK", token);
        Assert.Contains(uk.Value, ukRows.Select(r => (string?)r["claimNumber"]));
        Assert.DoesNotContain(india.Value, ukRows.Select(r => (string?)r["claimNumber"]));
        Assert.All(ukRows, r => Assert.Equal("UK", (string?)r["market"]));
        Assert.Equal("Withdrawn", (string?)ukRows.Single(r => (string?)r["claimNumber"] == uk.Value)["outcome"]);
    }

    [Theory]
    [InlineData("pageSize=51", "pageSize")]
    [InlineData("pageSize=0", "pageSize")]
    [InlineData("market=ZZ", "market")]
    public async Task A_bad_query_gets_400_VALIDATION_FAILED_for_that_parameter(string query, string field)
    {
        using var client = factory.CreateClient();
        var (token, _) = await NewUserAsync(factory, client);

        using var response = await GetAsync(client, ClosedPath + "?" + query, token);
        var body = await BodyAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("VALIDATION_FAILED", (string?)body["code"]);
        Assert.Equal([field], body["errors"]!.AsObject().Select(p => p.Key).ToArray());
    }

    [Fact]
    public async Task Without_a_token_the_list_gets_401_UNAUTHENTICATED()
    {
        using var client = factory.CreateClient();

        using var response = await GetAsync(client, ClosedPath, bearer: null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("UNAUTHENTICATED", (string?)(await BodyAsync(response))["code"]);
    }
}
