using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Common;
using ProtectYou.Application.Identity;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Identity;
using ProtectYou.Infrastructure.Seeding;

namespace ProtectYou.Api.IntegrationTests.Approvals;

/// <summary>
/// Task TS2.03, E42 <c>GET /api/approvals</c>, E43 <c>POST /api/approvals/{claimNumber}/{paymentNumber}/approve</c> and
/// E44 <c>.../reject</c> (SQ-10; FR-139…FR-141; US-66, US-67). The seed holds two payments awaiting approval: payment 1
/// of UK-MOT-000193 (net GBP 6,000.00, trigger PaymentAmount) and payment 2 of UK-MOT-000194 (net GBP 2,800.00 on a
/// claim with GBP 3,000.00 paid, trigger ClaimTotal). Only the Claims Manager decides.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class ApprovalsTests(TestDatabase database) : IAsyncLifetime
{
    private const string Claim = "UK-MOT-000193";
    private const string TotalClaim = "UK-MOT-000194";
    private const string Reason = "{\"reason\":\"The invoice does not match the estimate.\"}";

    private readonly WorkbenchFactory factory = new(database);

    public async ValueTask InitializeAsync() => await factory.ReseedAsync();

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public async Task The_queue_lists_the_waiting_payments_oldest_first_with_trigger_and_threshold()
    {
        using var response = await SendAsync(HttpMethod.Get, "/api/approvals", Token(SeedScenarioCatalogue.Manager));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await TestSupport.BodyAsync(response);
        var items = body["items"]!.AsArray();
        Assert.Equal(2, items.Count);
        var big = items.Single(i => (string?)i!["claimNumber"] == Claim)!;
        Assert.Equal("PaymentAmount", (string?)big["trigger"]);
        Assert.Equal(1, (int?)big["paymentNumber"]);
        Assert.Equal("6000.00", (string?)big["net"]!["amount"]);
        Assert.Equal("5000.00", (string?)big["threshold"]!["amount"]);
        var total = items.Single(i => (string?)i!["claimNumber"] == TotalClaim)!;
        Assert.Equal("ClaimTotal", (string?)total["trigger"]);
        Assert.Equal(2, (int?)total["paymentNumber"]);
    }

    [Fact]
    public async Task The_queue_filters_by_market_and_refuses_an_unknown_market_or_page()
    {
        using var other = await SendAsync(HttpMethod.Get, "/api/approvals?market=IN", Token(SeedScenarioCatalogue.Manager));
        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
        Assert.Empty((await TestSupport.BodyAsync(other))["items"]!.AsArray());

        using var bad = await SendAsync(HttpMethod.Get, "/api/approvals?market=ZZ&page=0", Token(SeedScenarioCatalogue.Manager));
        var problem = await ProblemAsync(bad, HttpStatusCode.BadRequest);
        Assert.Equal("VALIDATION_FAILED", (string?)problem["code"]);
    }

    [Fact]
    public async Task The_queue_needs_a_token_and_the_Manager_role()
    {
        using var anonymous = await SendAsync(HttpMethod.Get, "/api/approvals", bearer: null);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        using var adjuster = await SendAsync(HttpMethod.Get, "/api/approvals", Token(SeedScenarioCatalogue.AdjusterA));
        var problem = await ProblemAsync(adjuster, HttpStatusCode.Forbidden);
        Assert.Equal("MANAGER_ONLY", (string?)problem["code"]);
    }

    [Fact]
    public async Task Approve_authorises_the_payment_and_the_assignee_can_then_send_it()
    {
        var before = await LoadAsync();

        using var response = await PostAsync("approve", 1, Token(SeedScenarioCatalogue.Manager), TestSupport.NewKey(), before.Version);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal($"\"{before.Version + 1}\"", Assert.Single(response.Headers.GetValues("ETag")));
        var after = await LoadAsync();
        Assert.Equal(PaymentStatus.Authorised, after.Payments.Single(p => p.Number == 1).Status);

        using var send = await PostAsync("send", 1, Token(SeedScenarioCatalogue.AdjusterA), TestSupport.NewKey(), after.Version, adjusterStep: true);
        Assert.Equal(HttpStatusCode.OK, send.StatusCode);
        Assert.Equal(PaymentStatus.Confirmed, (await LoadAsync()).Payments.Single(p => p.Number == 1).Status);
    }

    [Fact]
    public async Task Send_before_approval_is_409_APPROVAL_REQUIRED()
    {
        var before = await LoadAsync();

        using var response = await PostAsync("send", 1, Token(SeedScenarioCatalogue.AdjusterA), TestSupport.NewKey(), before.Version, adjusterStep: true);

        var problem = await ProblemAsync(response, HttpStatusCode.Conflict);
        Assert.Equal("APPROVAL_REQUIRED", (string?)problem["code"]);
    }

    [Fact]
    public async Task Reject_with_a_reason_rejects_the_payment_for_good()
    {
        var before = await LoadAsync();

        using var response = await PostAsync("reject", 1, Token(SeedScenarioCatalogue.Manager), TestSupport.NewKey(), before.Version, Reason);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(PaymentStatus.Rejected, (await LoadAsync()).Payments.Single(p => p.Number == 1).Status);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"reason\":\"too short\"}")]
    public async Task Reject_without_a_valid_reason_is_422_REJECT_REASON_REQUIRED(string json)
    {
        var before = await LoadAsync();

        using var response = await PostAsync("reject", 1, Token(SeedScenarioCatalogue.Manager), TestSupport.NewKey(), before.Version, json);

        var problem = await ProblemAsync(response, HttpStatusCode.UnprocessableEntity);
        Assert.Equal("REJECT_REASON_REQUIRED", (string?)problem["code"]);
    }

    [Fact]
    public async Task Deciding_twice_is_409_PAYMENT_NOT_AWAITING_APPROVAL()
    {
        var token = Token(SeedScenarioCatalogue.Manager);
        var before = await LoadAsync();
        using var first = await PostAsync("approve", 1, token, TestSupport.NewKey(), before.Version);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        using var second = await PostAsync("approve", 1, token, TestSupport.NewKey(), before.Version + 1);

        var problem = await ProblemAsync(second, HttpStatusCode.Conflict);
        Assert.Equal("PAYMENT_NOT_AWAITING_APPROVAL", (string?)problem["code"]);
    }

    [Theory]
    [InlineData("approve")]
    [InlineData("reject")]
    public async Task An_adjuster_gets_403_NOT_PERMITTED_TO_APPROVE_and_no_token_401(string step)
    {
        using var adjuster = await PostAsync(step, 1, Token(SeedScenarioCatalogue.AdjusterA), TestSupport.NewKey(), 1, Reason);
        var problem = await ProblemAsync(adjuster, HttpStatusCode.Forbidden);
        Assert.Equal("NOT_PERMITTED_TO_APPROVE", (string?)problem["code"]);

        using var anonymous = await PostAsync(step, 1, bearer: null, TestSupport.NewKey(), 1, Reason);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
    }

    [Fact]
    public async Task An_unknown_payment_is_404_PAYMENT_NOT_FOUND()
    {
        var before = await LoadAsync();

        using var response = await PostAsync("approve", 99, Token(SeedScenarioCatalogue.Manager), TestSupport.NewKey(), before.Version);

        var problem = await ProblemAsync(response, HttpStatusCode.NotFound);
        Assert.Equal("PAYMENT_NOT_FOUND", (string?)problem["code"]);
    }

    private string Token(SeedUser user) =>
        factory.Services.GetRequiredService<ITokenIssuer>()
            .Issue(User.Create(user.Id, user.Username, user.Username, user.Role, _ => "not-a-hash")).AccessToken;

    private async Task<ProtectYou.Domain.Claims.Claim> LoadAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var loaded = await scope.ServiceProvider.GetRequiredService<IClaimStore>()
            .LoadAsync(ClaimNumber.Normalize(Claim), TestContext.Current.CancellationToken);
        return loaded!.Claim;
    }

    private async Task<HttpResponseMessage> PostAsync(
        string step, int paymentNumber, string? bearer, string? key, int? version, string? json = null, bool adjusterStep = false)
    {
        var path = adjusterStep
            ? $"/api/claims/{Claim}/payments/{paymentNumber}/{step}"
            : $"/api/approvals/{Claim}/{paymentNumber}/{step}";
        return await SendAsync(HttpMethod.Post, path, bearer, key, version, json);
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method, string path, string? bearer, string? key = null, int? version = null, string? json = null)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        if (version is { } v)
        {
            request.Headers.TryAddWithoutValidation("If-Match", $"\"{v}\"");
        }

        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static async Task<JsonObject> ProblemAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        Assert.Equal(expected, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        return await TestSupport.BodyAsync(response);
    }
}
