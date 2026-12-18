using System.Net;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Domain.Claims;
using ProtectYou.Infrastructure.Seeding;

namespace ProtectYou.Api.IntegrationTests.Commands;

/// <summary>
/// Task T6.06, E36 <c>POST /api/claims/{claimNumber}/payments/{paymentNumber}/cancel</c> (SQ-12, P4; FR-66; AC-40.x):
/// a cancellation needs a reason of the configured length, an already cancelled payment changes nothing, and the 400,
/// 401, 403 and 404 refusals. The 200 body is the claim summary of T5.02.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class CancelPaymentTests(TestDatabase database) : IAsyncLifetime
{
    private const string Reason = "{\"reason\":\"The repairer withdrew the invoice.\"}";

    private readonly WorkbenchFactory factory = new(database);
    private PaymentStepScenario scenario = null!;

    public async ValueTask InitializeAsync()
    {
        await factory.ReseedAsync();
        scenario = new PaymentStepScenario(factory);
    }

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public async Task Cancel_with_a_reason_cancels_the_payment()
    {
        var before = await scenario.LoadClaimAsync();

        using var response = await scenario.PostAsync(
            "cancel", 1, scenario.Token(SeedScenarioCatalogue.AdjusterA), PaymentStepScenario.NewKey(), before.Version, Reason);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal($"\"{before.Version + 1}\"", Assert.Single(response.Headers.GetValues("ETag")));
        var payment = (await scenario.LoadClaimAsync()).Payments.Single(p => p.Number == 1);
        Assert.Equal(PaymentStatus.Cancelled, payment.Status);
        Assert.Equal("The repairer withdrew the invoice.", payment.CancelReason);
    }

    [Fact]
    public async Task A_repeat_Cancel_with_a_new_key_is_200_with_no_new_version()
    {
        var token = scenario.Token(SeedScenarioCatalogue.AdjusterA);
        var before = await scenario.LoadClaimAsync();
        using var first = await scenario.PostAsync("cancel", 1, token, PaymentStepScenario.NewKey(), before.Version, Reason);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var cancelled = await scenario.LoadClaimAsync();

        using var repeat = await scenario.PostAsync("cancel", 1, token, PaymentStepScenario.NewKey(), cancelled.Version, Reason);

        Assert.Equal(HttpStatusCode.OK, repeat.StatusCode);
        Assert.Equal(cancelled.Version, (await scenario.LoadClaimAsync()).Version);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"reason\":null}")]
    [InlineData("{\"reason\":\"too short\"}")]
    public async Task A_missing_or_short_reason_is_422_REASON_LENGTH_INVALID(string json)
    {
        var before = await scenario.LoadClaimAsync();

        using var response = await scenario.PostAsync(
            "cancel", 1, scenario.Token(SeedScenarioCatalogue.AdjusterA), PaymentStepScenario.NewKey(), before.Version, json);

        var body = await PaymentStepScenario.ProblemAsync(response, HttpStatusCode.UnprocessableEntity);
        Assert.Equal("REASON_LENGTH_INVALID", (string?)body["code"]);
    }

    [Fact]
    public async Task A_malformed_body_is_400_VALIDATION_FAILED()
    {
        var before = await scenario.LoadClaimAsync();

        using var response = await scenario.PostAsync(
            "cancel", 1, scenario.Token(SeedScenarioCatalogue.AdjusterA), PaymentStepScenario.NewKey(), before.Version, "{\"reason\":");

        var body = await PaymentStepScenario.ProblemAsync(response, HttpStatusCode.BadRequest);
        Assert.Equal("VALIDATION_FAILED", (string?)body["code"]);
    }

    [Fact]
    public async Task An_unknown_payment_number_is_404_PAYMENT_NOT_FOUND()
    {
        var before = await scenario.LoadClaimAsync();

        using var response = await scenario.PostAsync(
            "cancel", 99, scenario.Token(SeedScenarioCatalogue.AdjusterA), PaymentStepScenario.NewKey(), before.Version, Reason);

        var body = await PaymentStepScenario.ProblemAsync(response, HttpStatusCode.NotFound);
        Assert.Equal("PAYMENT_NOT_FOUND", (string?)body["code"]);
    }

    [Fact]
    public async Task A_missing_Idempotency_Key_is_400()
    {
        var before = await scenario.LoadClaimAsync();

        using var response = await scenario.PostAsync(
            "cancel", 1, scenario.Token(SeedScenarioCatalogue.AdjusterA), key: null, before.Version, Reason);

        var body = await PaymentStepScenario.ProblemAsync(response, HttpStatusCode.BadRequest);
        Assert.Equal("IDEMPOTENCY_KEY_REQUIRED", (string?)body["code"]);
    }

    [Fact]
    public async Task Without_a_token_the_answer_is_401()
    {
        using var response = await scenario.PostAsync("cancel", 1, bearer: null, PaymentStepScenario.NewKey(), 1, Reason);

        var body = await PaymentStepScenario.ProblemAsync(response, HttpStatusCode.Unauthorized);
        Assert.Equal("UNAUTHENTICATED", (string?)body["code"]);
    }

    [Fact]
    public async Task A_manager_gets_403_ROLE_NOT_PERMITTED()
    {
        using var response = await scenario.PostAsync(
            "cancel", 1, scenario.Token(SeedScenarioCatalogue.Manager), PaymentStepScenario.NewKey(), 1, Reason);

        var body = await PaymentStepScenario.ProblemAsync(response, HttpStatusCode.Forbidden);
        Assert.Equal("ROLE_NOT_PERMITTED", (string?)body["code"]);
    }
}
