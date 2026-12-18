using System.Net;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Api.IntegrationTests.Persistence;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.IntegrationTests.Claims;

/// <summary>
/// Task T5.06, E13 reserve movements (LLD-6 "Claim ledgers"): newest first by <c>occurred_at</c> then <c>id</c> descending,
/// asserted with two movements that share one instant; amounts with the currency's minor units; 404 and 401.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class ReserveMovementsTests(TestDatabase database)
{
    private static string Path(ClaimNumber number) => $"/api/claims/{number.Value}/reserve-movements";

    [Fact]
    public async Task Movements_come_newest_first_and_two_at_one_instant_by_id_descending()
    {
        await using var kit = await HistoryTestKit.CreateAsync(database);
        var number = await kit.Scenario.LodgeAsync(ClaimStage.PickedUp);
        var reason = "Reserve set by the history test.";
        var same = DateTimeOffset.UtcNow.AddMinutes(-5);
        await kit.StepAtAsync(number, same.AddMinutes(-1), (c, t, x) => c.SetReserve(kit.Scenario.Adjuster, CostType.Indemnity, "50000.00", reason, x));
        await kit.StepAtAsync(number, same, (c, t, x) => c.SetReserve(kit.Scenario.Adjuster, CostType.Indemnity, "60000.00", reason, x));
        await kit.StepAtAsync(number, same, (c, t, x) => c.SetReserve(kit.Scenario.Adjuster, CostType.Expense, "1000.00", reason, x));

        foreach (var token in new[] { kit.AdjusterToken, kit.ManagerToken })
        {
            using var response = await kit.GetAsync(Path(number), token);
            var items = (await HistoryTestKit.BodyAsync(response)).AsArray();

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(3, items.Count);
            var tied = items.Take(2).Select(i => i!["id"]!.GetValue<Guid>().ToString("D")).ToArray();
            Assert.Equal(tied.OrderByDescending(id => id, StringComparer.Ordinal), tied);
            Assert.Equal("60000.00", (string?)items.Single(i => (string?)i!["costType"] == "Indemnity" && (string?)i["resultingTotal"]!["amount"] == "60000.00")!["resultingTotal"]!["amount"]);
            var oldest = items[2]!;
            Assert.Equal("Indemnity", (string?)oldest["costType"]);
            Assert.Equal("INR", (string?)oldest["delta"]!["currency"]);
            Assert.Equal("Persistence Adjuster", (string?)oldest["actor"]!["displayName"]);
            Assert.Equal(reason, (string?)oldest["reason"]);
        }
    }

    [Fact]
    public async Task An_unknown_claim_is_404_and_no_token_is_401()
    {
        await using var kit = await HistoryTestKit.CreateAsync(database);
        var number = ClaimNumber.Normalize("IN-MOT-999997");

        using var missing = await kit.GetAsync(Path(number), kit.AdjusterToken);
        using var anonymous = await kit.GetAsync(Path(number), bearer: null);

        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
    }
}
