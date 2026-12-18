using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.IntegrationTests.Caseload;
using ProtectYou.Api.IntegrationTests.Identity;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Common;
using ProtectYou.Application.Identity;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Claims.Flags;
using ProtectYou.Domain.Identity;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Seeding;

namespace ProtectYou.Api.IntegrationTests.Approvals;

/// <summary>
/// AC-67.10 (US-67; US-52): a payment awaiting approval for several days is still awaiting approval. The clock is the host's
/// <c>FakeTimeProvider</c>, moved forward five days (no sleeping). The claim summary (E11) still shows the request open, the
/// Manager's queue (E42) still lists it, the Manager can still approve it (E43), and the only flag on the claim is one of the
/// seven US-52 flags (here exactly "payment needs action", which AC-52.19 defines for a stale Requested payment); no
/// approval or expiry flag exists in the flag set.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class ApprovalNoExpiryTests(TestDatabase database) : IAsyncLifetime
{
    private const int Days = 5;

    private readonly IdentityWorkbenchFactory factory = new(database);

    public async ValueTask InitializeAsync() => await factory.ReseedAsync();

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public void AC_67_10_the_flag_set_holds_only_the_seven_US_52_flags_and_none_about_approval_or_expiry()
    {
        var names = Enum.GetNames<NeedsAttentionFlag>();

        Assert.Equal(
            ["FollowUpOverdue", "ReplyOwed", "PickUpOverdue", "CoverageAlert", "NoReserveSet", "NoFollowUpDate", "PaymentNeedsAction"],
            names);
        Assert.DoesNotContain(names, n => n.Contains("Approv", StringComparison.OrdinalIgnoreCase) || n.Contains("Expir", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task AC_67_10_after_five_days_the_request_is_still_open_in_the_claim_and_the_queue_and_only_US_52_flags_apply()
    {
        var number = await ArrangeAwaitingPaymentAsync();
        var (beforeBody, _) = await ReadClaimAsync(number);
        Assert.Empty(beforeBody["flags"]!.AsArray());
        Assert.True((bool)Assert.Single(beforeBody["payments"]!.AsArray())!["awaitingApproval"]!);

        factory.Time.Advance(TimeSpan.FromDays(Days));

        var (body, _) = await ReadClaimAsync(number);
        var payment = Assert.Single(body["payments"]!.AsArray())!;
        Assert.Equal("Requested", (string?)payment["status"]);
        Assert.True((bool)payment["awaitingApproval"]!);
        Assert.Equal(["PaymentNeedsAction"], body["flags"]!.AsArray().Select(n => (string?)n).ToArray());
        Assert.All(body["flags"]!.AsArray(), n => Assert.True(Enum.IsDefined(Enum.Parse<NeedsAttentionFlag>((string)n!))));

        var item = await QueueItemAsync(number);
        Assert.NotNull(item);
        Assert.Equal("PaymentAmount", (string?)item["trigger"]);
        Assert.Equal(1, (int?)item["paymentNumber"]);
    }

    [Fact]
    public async Task AC_67_10_after_five_days_the_Manager_can_still_approve_the_request()
    {
        var number = await ArrangeAwaitingPaymentAsync();
        factory.Time.Advance(TimeSpan.FromDays(Days));
        var (_, version) = await ReadClaimAsync(number);

        using var response = await ApproveAsync(number, version);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var (body, _) = await ReadClaimAsync(number);
        var payment = Assert.Single(body["payments"]!.AsArray())!;
        Assert.Equal("Authorised", (string?)payment["status"]);
        Assert.False((bool)payment["awaitingApproval"]!);
        Assert.Null(await QueueItemAsync(number));
    }

    /// <summary>Lodges a UK claim, picks it up, sets reserve and a far follow-up date, and requests a net 6,000.00 payment (above the 5,000.00 threshold).</summary>
    private async Task<string> ArrangeAwaitingPaymentAsync()
    {
        var (user, _) = await factory.CreateUserAsync();
        var actor = CaseloadScenario.ActorOf(user);
        var scenario = new CaseloadScenario(factory.Services, factory.Time);
        var number = await scenario.LodgeAsync("UK", "Approval No Expiry", 1);
        await scenario.PickUpAsync(number, actor);
        await scenario.SetReserveAsync(number, actor, CostType.Indemnity, "20000.00");
        await scenario.SetFollowUpAsync(number, actor, DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime).AddDays(60));
        await scenario.RequestIndemnityPaymentAsync(number, actor, "6500.00");
        return number.Value;
    }

    private string Token(SeedUser user) =>
        factory.Services.GetRequiredService<ITokenIssuer>()
            .Issue(User.Create(user.Id, user.Username, user.Username, user.Role, _ => "not-a-hash")).AccessToken;

    /// <summary>Reads E11 as the Manager (issued at the current fake instant, so the token has not expired) and returns the body and the claim version.</summary>
    private async Task<(JsonObject Body, int Version)> ReadClaimAsync(string number)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"/api/claims/{number}", UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token(SeedScenarioCatalogue.Manager));
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await TestSupport.BodyAsync(response);
        return (body, (int)body["version"]!);
    }

    private async Task<JsonNode?> QueueItemAsync(string number)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/api/approvals?market=UK", UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token(SeedScenarioCatalogue.Manager));
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await TestSupport.BodyAsync(response);
        return body["items"]!.AsArray().SingleOrDefault(i => (string?)i!["claimNumber"] == number);
    }

    private async Task<HttpResponseMessage> ApproveAsync(string number, int version)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"/api/approvals/{number}/1/approve", UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token(SeedScenarioCatalogue.Manager));
        request.Headers.Add("Idempotency-Key", TestSupport.NewKey());
        request.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }
}
