using System.Net;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Communications;
using ProtectYou.Infrastructure.Seeding;

namespace ProtectYou.Api.IntegrationTests.Commands;

/// <summary>
/// Task T6.06, E34 <c>POST /api/claims/{claimNumber}/payments/{paymentNumber}/send</c> (SQ-04, P2, CP-5 own-Send variant
/// DQ-5; FR-64, FR-69, FR-70; AC-38.x, AC-49.7): the <c>SIM-</c> reference, the repairer advice letter, the repeat Send
/// that changes nothing, the stale own-Send 412, and the 400, 401, 403 and 404 refusals. The 200 body is the claim
/// summary of T5.02.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class SendPaymentTests(TestDatabase database) : IAsyncLifetime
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
    public async Task Send_confirms_the_payment_with_a_SIM_reference_and_writes_the_repairer_advice()
    {
        var before = await scenario.LoadClaimAsync();

        using var response = await scenario.PostAsync(
            "send", PaymentStepScenario.WaitingPayment, scenario.Token(SeedScenarioCatalogue.AdjusterA), PaymentStepScenario.NewKey(), before.Version);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal($"\"{before.Version + 1}\"", Assert.Single(response.Headers.GetValues("ETag")));
        var after = await scenario.LoadClaimAsync();
        var payment = after.Payments.Single(p => p.Number == PaymentStepScenario.WaitingPayment);
        Assert.Equal(PaymentStatus.Confirmed, payment.Status);
        Assert.Equal($"SIM-{PaymentStepScenario.ClaimNumberText}-1", payment.Reference);
        var letters = await scenario.LettersAsync();
        Assert.Contains(letters, l => l.TemplateKey == LetterTemplateKey.PaymentAdviceRepairer);
        Assert.DoesNotContain(letters, l => l.TemplateKey == LetterTemplateKey.PaymentAdviceClaimant);
    }

    [Fact]
    public async Task A_repeat_Send_with_a_new_key_is_200_with_no_new_version()
    {
        var token = scenario.Token(SeedScenarioCatalogue.AdjusterA);
        var before = await scenario.LoadClaimAsync();
        using var first = await scenario.PostAsync("send", 1, token, PaymentStepScenario.NewKey(), before.Version);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var sent = await scenario.LoadClaimAsync();

        using var repeat = await scenario.PostAsync("send", 1, token, PaymentStepScenario.NewKey(), sent.Version);

        Assert.Equal(HttpStatusCode.OK, repeat.StatusCode);
        Assert.Equal($"\"{sent.Version}\"", Assert.Single(repeat.Headers.GetValues("ETag")));
        Assert.Equal(sent.Version, (await scenario.LoadClaimAsync()).Version);
    }

    [Fact]
    public async Task A_stale_Send_after_the_callers_own_Send_gets_412_with_the_DQ5_text()
    {
        var token = scenario.Token(SeedScenarioCatalogue.AdjusterA);
        var before = await scenario.LoadClaimAsync();
        using var first = await scenario.PostAsync("send", 1, token, PaymentStepScenario.NewKey(), before.Version);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        using var stale = await scenario.PostAsync("send", 1, token, PaymentStepScenario.NewKey(), before.Version);

        var body = await PaymentStepScenario.ProblemAsync(stale, HttpStatusCode.PreconditionFailed);
        Assert.Equal("STALE_VERSION", (string?)body["code"]);
        var detail = (string?)body["detail"];
        Assert.StartsWith("This payment was already sent by you at ", detail, StringComparison.Ordinal);
        Assert.EndsWith(" UTC. No second payment was made. Refresh to see it.", detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unknown_payment_number_is_404_PAYMENT_NOT_FOUND()
    {
        var before = await scenario.LoadClaimAsync();

        using var response = await scenario.PostAsync(
            "send", 99, scenario.Token(SeedScenarioCatalogue.AdjusterA), PaymentStepScenario.NewKey(), before.Version);

        var body = await PaymentStepScenario.ProblemAsync(response, HttpStatusCode.NotFound);
        Assert.Equal("PAYMENT_NOT_FOUND", (string?)body["code"]);
    }

    [Fact]
    public async Task A_missing_Idempotency_Key_is_400()
    {
        var before = await scenario.LoadClaimAsync();

        using var response = await scenario.PostAsync(
            "send", 1, scenario.Token(SeedScenarioCatalogue.AdjusterA), key: null, before.Version);

        var body = await PaymentStepScenario.ProblemAsync(response, HttpStatusCode.BadRequest);
        Assert.Equal("IDEMPOTENCY_KEY_REQUIRED", (string?)body["code"]);
    }

    [Fact]
    public async Task A_missing_If_Match_is_428()
    {
        using var response = await scenario.PostAsync(
            "send", 1, scenario.Token(SeedScenarioCatalogue.AdjusterA), PaymentStepScenario.NewKey(), version: null);

        var body = await PaymentStepScenario.ProblemAsync(response, HttpStatusCode.PreconditionRequired);
        Assert.Equal("IF_MATCH_REQUIRED", (string?)body["code"]);
    }

    [Fact]
    public async Task Without_a_token_the_answer_is_401()
    {
        using var response = await scenario.PostAsync("send", 1, bearer: null, PaymentStepScenario.NewKey(), 1);

        var body = await PaymentStepScenario.ProblemAsync(response, HttpStatusCode.Unauthorized);
        Assert.Equal("UNAUTHENTICATED", (string?)body["code"]);
    }

    [Fact]
    public async Task A_manager_gets_403_ROLE_NOT_PERMITTED()
    {
        using var response = await scenario.PostAsync(
            "send", 1, scenario.Token(SeedScenarioCatalogue.Manager), PaymentStepScenario.NewKey(), 1);

        var body = await PaymentStepScenario.ProblemAsync(response, HttpStatusCode.Forbidden);
        Assert.Equal("ROLE_NOT_PERMITTED", (string?)body["code"]);
    }

    [Fact]
    public async Task A_non_assignee_adjuster_gets_403_NOT_ASSIGNEE()
    {
        var before = await scenario.LoadClaimAsync();

        using var response = await scenario.PostAsync(
            "send", 1, scenario.Token(SeedScenarioCatalogue.AdjusterB), PaymentStepScenario.NewKey(), before.Version);

        var body = await PaymentStepScenario.ProblemAsync(response, HttpStatusCode.Forbidden);
        Assert.Equal("NOT_ASSIGNEE", (string?)body["code"]);
    }
}
