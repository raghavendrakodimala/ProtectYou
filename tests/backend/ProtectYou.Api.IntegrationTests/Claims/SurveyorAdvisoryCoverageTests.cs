using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Claims;

/// <summary>
/// AC-69.5 (QA found it untested): on the advised India motor claim <c>IN-MOT-000201</c> (Indemnity reserve INR 46,000.00 plus
/// excess INR 5,000.00) the assignee approves, pays and closes exactly as on a claim without the advisory; the commands ask
/// for no "surveyor assigned" fact and the advisory blocks nothing.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class SurveyorAdvisoryCoverageTests(TestDatabase database) : IAsyncLifetime
{
    private const string Claim = "IN-MOT-000201";

    private readonly WorkbenchFactory factory = new(database);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await factory.ReseedAsync();

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public async Task AC_69_5_the_assignee_approves_pays_and_closes_an_advised_claim_without_any_surveyor_fact()
    {
        var password = factory.Services.GetRequiredService<IConfiguration>()["Demo:Password"]!;
        var api = await WorkbenchApiSession.SignInAsync(factory.CreateClient(), "adjuster.a", password, Cancellation);
        var advised = await api.GetAsync($"/api/claims/{Claim}", Cancellation);
        Assert.True(advised.Body.GetProperty("surveyorAdvisory").GetBoolean());
        var claimant = advised.Body.GetProperty("claimant").GetProperty("id").GetGuid();
        var version = advised.Version;

        var approve = await api.PostAsync($"/api/claims/{Claim}/approve", new { coverageOverrideReason = (string?)null }, version, Cancellation);
        Assert.Equal(HttpStatusCode.OK, approve.Status);
        Assert.True((await api.GetAsync($"/api/claims/{Claim}", Cancellation)).Body.GetProperty("surveyorAdvisory").GetBoolean());

        var payment = await api.PostAsync(
            $"/api/claims/{Claim}/payments",
            new { costType = "Indemnity", payeeType = "Claimant", payeeId = claimant, expenseLabel = (string?)null, grossAmount = "20000.00", retryOfPaymentNumber = (int?)null },
            approve.Version,
            Cancellation);
        Assert.Equal(HttpStatusCode.Created, payment.Status);

        var send = await api.PostAsync($"/api/claims/{Claim}/payments/1/send", null, payment.Version, Cancellation);
        Assert.Equal(HttpStatusCode.OK, send.Status);

        var close = await api.PostAsync(
            $"/api/claims/{Claim}/close",
            new { outcome = "Settled", declineReason = (string?)null, customerExplanation = (string?)null, text = (string?)null, originalClaimNumber = (string?)null },
            send.Version,
            Cancellation);
        Assert.Equal(HttpStatusCode.OK, close.Status);
        var closed = await api.GetAsync($"/api/claims/{Claim}", Cancellation);
        Assert.Equal("Closed", closed.Body.GetProperty("status").GetString());
        Assert.False(closed.Body.GetProperty("surveyorAdvisory").GetBoolean());
    }
}
