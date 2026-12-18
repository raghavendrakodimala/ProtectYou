using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Claims;

/// <summary>
/// Task T8.04: EXCESS-WARNING (design.md "Required authorization tests" row EXCESS-WARNING, revised SAR-3-06; LD-22; H51;
/// AC-30.3; DOM-91). Replays AC-30.3 through the API on the seeded Approved claim UK-MOT-000123 (policy excess GBP 500.00,
/// Indemnity reserve 3,000.00, nothing paid), reseeded for this class so it is fresh: payment A (gross 1,500.00) takes the
/// whole excess, payment B (gross 800.00) none; A fails; the warning shows the excess not yet deducted; B is sent and
/// Confirmed; the warning still shows; the claim then closes as Settled, because the warning never blocks closing.
/// Uses E11, E28, E33, E34 and E35 only.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class ExcessWarningTests(TestDatabase database) : IAsyncLifetime
{
    private const string Number = "UK-MOT-000123";

    private readonly WorkbenchFactory factory = new(database);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await factory.ReseedAsync();

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public async Task The_excess_warning_follows_AC_30_3_and_never_blocks_closing()
    {
        var password = factory.Services.GetRequiredService<IConfiguration>()["Demo:Password"]!;
        var api = await WorkbenchApiSession.SignInAsync(factory.CreateClient(), "adjuster.a", password, Cancellation);

        var start = await api.GetAsync($"/api/claims/{Number}", Cancellation);
        Assert.Equal(HttpStatusCode.OK, start.Status);
        Assert.Equal("Approved", start.Body.GetProperty("status").GetString());
        Assert.Equal("GBP", start.Body.GetProperty("policy").GetProperty("excess").GetProperty("currency").GetString());
        Assert.Equal("500.00", start.Body.GetProperty("policy").GetProperty("excess").GetProperty("amount").GetString());
        Assert.Equal("500.00", Amount(start.Body.GetProperty("policy").GetProperty("remainingExcess")));
        Assert.Equal(0, start.Body.GetProperty("payments").GetArrayLength());
        var claimantId = start.Body.GetProperty("claimant").GetProperty("id").GetGuid();
        var version = start.Version;

        // (1) Payment A: gross 1,500.00 takes the whole excess.
        var requestA = await Request(api, claimantId, "1500.00", version);
        Assert.Equal(HttpStatusCode.Created, requestA.Status);
        var a = PaymentOf(requestA.Body, 1);
        Assert.Equal("500.00", Amount(a.GetProperty("excessApplied")));
        Assert.Equal("Requested", a.GetProperty("status").GetString());
        version = requestA.Version;

        // (2) Payment B: gross 800.00, no excess left to take.
        var requestB = await Request(api, claimantId, "800.00", version);
        Assert.Equal(HttpStatusCode.Created, requestB.Status);
        var b = PaymentOf(requestB.Body, 2);
        Assert.Equal("0.00", Amount(b.GetProperty("excessApplied")));
        Assert.Equal("Requested", b.GetProperty("status").GetString());
        version = requestB.Version;

        // (3) A is rejected by the bank.
        var reject = await api.PostAsync($"/api/claims/{Number}/payments/1/simulate-rejection", null, version, Cancellation);
        Assert.Equal(HttpStatusCode.OK, reject.Status);
        Assert.Equal("Failed", PaymentOf(reject.Body, 1).GetProperty("status").GetString());
        version = reject.Version;
        var flagsAfterFailure = Flags(reject.Body);

        // (4) The summary: remaining excess 500.00, B unchanged, the warning 500.00, flags unchanged.
        var afterFailure = await api.GetAsync($"/api/claims/{Number}", Cancellation);
        Assert.Equal("500.00", Amount(afterFailure.Body.GetProperty("policy").GetProperty("remainingExcess")));
        Assert.Equal("500.00", Amount(afterFailure.Body.GetProperty("excessNotYetDeducted")));
        var bAfter = PaymentOf(afterFailure.Body, 2);
        Assert.Equal("Requested", bAfter.GetProperty("status").GetString());
        Assert.Equal("0.00", Amount(bAfter.GetProperty("excessApplied")));
        Assert.Equal("800.00", Amount(bAfter.GetProperty("net")));
        Assert.Equal(flagsAfterFailure, Flags(afterFailure.Body));

        // (5) Send B: Confirmed.
        var send = await api.PostAsync($"/api/claims/{Number}/payments/2/send", null, version, Cancellation);
        Assert.Equal(HttpStatusCode.OK, send.Status);
        Assert.Equal("Confirmed", PaymentOf(send.Body, 2).GetProperty("status").GetString());
        version = send.Version;

        // (6) The warning is still shown.
        var afterSend = await api.GetAsync($"/api/claims/{Number}", Cancellation);
        Assert.Equal("500.00", Amount(afterSend.Body.GetProperty("excessNotYetDeducted")));

        // (7) Close as Settled succeeds: no Requested payment, a Confirmed Indemnity payment exists.
        var close = await api.PostAsync(
            $"/api/claims/{Number}/close",
            new { outcome = "Settled", declineReason = (string?)null, customerExplanation = (string?)null, text = (string?)null, originalClaimNumber = (string?)null },
            version,
            Cancellation);
        Assert.Equal(HttpStatusCode.OK, close.Status);
        Assert.Equal("Closed", close.Body.GetProperty("status").GetString());
        Assert.Equal("Settled", close.Body.GetProperty("outcome").GetString());
    }

    private static Task<ApiResponse> Request(WorkbenchApiSession api, Guid claimantId, string gross, int version) =>
        api.PostAsync(
            $"/api/claims/{Number}/payments",
            new { costType = "Indemnity", payeeType = "Claimant", payeeId = claimantId, expenseLabel = (string?)null, grossAmount = gross, retryOfPaymentNumber = (int?)null },
            version,
            Cancellation);

    private static JsonElement PaymentOf(JsonElement summary, int number) =>
        summary.GetProperty("payments").EnumerateArray().Single(p => p.GetProperty("paymentNumber").GetInt32() == number);

    private static string Amount(JsonElement money) => money.GetProperty("amount").GetString()!;

    private static string[] Flags(JsonElement summary) =>
        [.. summary.GetProperty("flags").EnumerateArray().Select(f => f.GetString()!).Order(StringComparer.Ordinal)];
}
