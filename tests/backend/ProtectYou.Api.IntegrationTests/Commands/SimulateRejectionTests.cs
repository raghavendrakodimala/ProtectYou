using System.Net;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Domain.Claims;
using ProtectYou.Infrastructure.Seeding;

namespace ProtectYou.Api.IntegrationTests.Commands;

/// <summary>
/// Task T6.06, E35 <c>POST /api/claims/{claimNumber}/payments/{paymentNumber}/simulate-rejection</c> (SQ-04, P3; FR-65,
/// FR-67; AC-39.x): the payment fails with <c>SimulatedRejection</c>, a repeat is refused, and the 400, 401, 403 and 404
/// refusals. The 200 body is the claim summary of T5.02.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class SimulateRejectionTests(TestDatabase database) : IAsyncLifetime
{
    private readonly WorkbenchFactory factory = new(database);
    private PaymentStepScenario scenario = null!;

    public async ValueTask InitializeAsync()
    {
        await factory.ReseedAsync();
        scenario = new PaymentStepScenario(factory);
    }

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public async Task Rejection_fails_the_payment_and_writes_no_letter()
    {
        var before = await scenario.LoadClaimAsync();
        var lettersBefore = (await scenario.LettersAsync()).Count;

        using var response = await scenario.PostAsync(
            "simulate-rejection", 1, scenario.Token(SeedScenarioCatalogue.AdjusterA), PaymentStepScenario.NewKey(), before.Version);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal($"\"{before.Version + 1}\"", Assert.Single(response.Headers.GetValues("ETag")));
        var payment = (await scenario.LoadClaimAsync()).Payments.Single(p => p.Number == 1);
        Assert.Equal(PaymentStatus.Failed, payment.Status);
        Assert.Equal("SimulatedRejection", payment.FailureReason);
        Assert.Equal(lettersBefore, (await scenario.LettersAsync()).Count);
    }

    [Fact]
    public async Task A_second_rejection_of_the_failed_payment_is_409_PAYMENT_INVALID_TRANSITION()
    {
        var token = scenario.Token(SeedScenarioCatalogue.AdjusterA);
        var before = await scenario.LoadClaimAsync();
        using var first = await scenario.PostAsync("simulate-rejection", 1, token, PaymentStepScenario.NewKey(), before.Version);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var failed = await scenario.LoadClaimAsync();

        using var repeat = await scenario.PostAsync("simulate-rejection", 1, token, PaymentStepScenario.NewKey(), failed.Version);

        var body = await PaymentStepScenario.ProblemAsync(repeat, HttpStatusCode.Conflict);
        Assert.Equal("PAYMENT_INVALID_TRANSITION", (string?)body["code"]);
    }

    [Fact]
    public async Task An_unknown_payment_number_is_404_PAYMENT_NOT_FOUND()
    {
        var before = await scenario.LoadClaimAsync();

        using var response = await scenario.PostAsync(
            "simulate-rejection", 99, scenario.Token(SeedScenarioCatalogue.AdjusterA), PaymentStepScenario.NewKey(), before.Version);

        var body = await PaymentStepScenario.ProblemAsync(response, HttpStatusCode.NotFound);
        Assert.Equal("PAYMENT_NOT_FOUND", (string?)body["code"]);
    }

    [Fact]
    public async Task A_missing_Idempotency_Key_is_400()
    {
        var before = await scenario.LoadClaimAsync();

        using var response = await scenario.PostAsync(
            "simulate-rejection", 1, scenario.Token(SeedScenarioCatalogue.AdjusterA), key: null, before.Version);

        var body = await PaymentStepScenario.ProblemAsync(response, HttpStatusCode.BadRequest);
        Assert.Equal("IDEMPOTENCY_KEY_REQUIRED", (string?)body["code"]);
    }

    [Fact]
    public async Task Without_a_token_the_answer_is_401()
    {
        using var response = await scenario.PostAsync("simulate-rejection", 1, bearer: null, PaymentStepScenario.NewKey(), 1);

        var body = await PaymentStepScenario.ProblemAsync(response, HttpStatusCode.Unauthorized);
        Assert.Equal("UNAUTHENTICATED", (string?)body["code"]);
    }

    [Fact]
    public async Task A_manager_gets_403_ROLE_NOT_PERMITTED()
    {
        using var response = await scenario.PostAsync(
            "simulate-rejection", 1, scenario.Token(SeedScenarioCatalogue.Manager), PaymentStepScenario.NewKey(), 1);

        var body = await PaymentStepScenario.ProblemAsync(response, HttpStatusCode.Forbidden);
        Assert.Equal("ROLE_NOT_PERMITTED", (string?)body["code"]);
    }
}
