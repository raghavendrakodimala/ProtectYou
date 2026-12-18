using System.Net;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Api.IntegrationTests.Persistence;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.IntegrationTests.Claims;

/// <summary>
/// Task T5.06, E14 payments with their state history (LLD-6 "Claim ledgers"): <c>payment_number</c> descending, each
/// history oldest first, the claimant payee's name, amounts with minor units; 404 and 401.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class PaymentDetailsTests(TestDatabase database)
{
    private static string Path(ClaimNumber number) => $"/api/claims/{number.Value}/payments";

    [Fact]
    public async Task Payments_come_newest_number_first_with_their_state_history()
    {
        await using var kit = await HistoryTestKit.CreateAsync(database);
        var number = await kit.Scenario.LodgeAsync(ClaimStage.PaymentRequested);
        await kit.Scenario.StepAsync(number, (c, t, x) => kit.Scenario.RequestIndemnityPayment(c, t, x));
        await kit.Scenario.StepAsync(number, (c, t, x) => c.SimulateBankRejection(kit.Scenario.Adjuster, 1, x));

        foreach (var token in new[] { kit.AdjusterToken, kit.ManagerToken })
        {
            using var response = await kit.GetAsync(Path(number), token);
            var items = (await HistoryTestKit.BodyAsync(response)).AsArray();

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal([2, 1], items.Select(i => i!["payment"]!["paymentNumber"]!.GetValue<int>()).ToArray());

            var second = items[0]!;
            Assert.Equal("Requested", (string?)second["payment"]!["status"]);
            Assert.Equal("Claimant", (string?)second["payment"]!["payeeType"]);
            Assert.Equal("Persistence Claimant", (string?)second["payment"]!["payeeName"]);
            Assert.Equal("INR", (string?)second["payment"]!["gross"]!["currency"]);
            Assert.Single(second["history"]!.AsArray());
            Assert.Null(second["history"]![0]!["from"]);
            Assert.Equal("Requested", (string?)second["history"]![0]!["to"]);

            var first = items[1]!;
            Assert.Equal("Failed", (string?)first["payment"]!["status"]);
            Assert.Equal("SimulatedRejection", (string?)first["failureReason"]);
            var history = first["history"]!.AsArray();
            Assert.Equal(["Requested", "Failed"], history.Select(h => (string)h!["to"]!).ToArray());
            Assert.Equal("Persistence Adjuster", (string?)history[1]!["actor"]!["displayName"]);
            var times = history.Select(h => h!["occurredAt"]!.GetValue<DateTimeOffset>()).ToArray();
            Assert.Equal(times.Order(), times);
        }
    }

    [Fact]
    public async Task A_claim_without_payments_gets_an_empty_array_and_an_unknown_claim_is_404_or_401()
    {
        await using var kit = await HistoryTestKit.CreateAsync(database);
        var lodged = await kit.Scenario.LodgeAsync(ClaimStage.Lodged);
        var unknown = ClaimNumber.Normalize("IN-MOT-999996");

        using var empty = await kit.GetAsync(Path(lodged), kit.ManagerToken);
        using var missing = await kit.GetAsync(Path(unknown), kit.AdjusterToken);
        using var anonymous = await kit.GetAsync(Path(lodged), bearer: null);

        Assert.Equal(HttpStatusCode.OK, empty.StatusCode);
        Assert.Empty((await HistoryTestKit.BodyAsync(empty)).AsArray());
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
    }
}
