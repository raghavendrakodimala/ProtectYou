using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Identity;
using ProtectYou.Domain.Identity;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Seeding;

namespace ProtectYou.Api.IntegrationTests.Limits;

/// <summary>
/// Rate limiting with real authentication (Task T3.02a; RATE-1 on E02, RATE-4 via the global cap, R8.2-1; NFR-11): 401 and
/// 403 always win over 429. Uses the seeded test database (<c>/probe/adjuster</c> from T3.06, E02 from T3.05).
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class RateLimitAuthTests(TestDatabase database) : IAsyncLifetime
{
    private readonly ProbeWorkbenchFactory factory = new(database) { LowersRateLimits = true };

    public async ValueTask InitializeAsync()
    {
        factory.Settings["RateLimiting:Global:PermitLimit"] = "1";
        factory.Settings["RateLimiting:Reads:TokenLimit"] = "1";
        factory.Settings["RateLimiting:Reads:TokensPerPeriod"] = "1";
        factory.Settings["RateLimiting:Reads:ReplenishmentPeriodSeconds"] = "3600";
        factory.Settings["RateLimiting:SignIn:TokenLimit"] = "1";
        factory.Settings["RateLimiting:SignIn:TokensPerPeriod"] = "1";
        factory.Settings["RateLimiting:SignIn:ReplenishmentPeriodSeconds"] = "3600";
        await factory.ReseedAsync();
    }

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    private string Token(Guid id, string username, Role role) =>
        factory.Services.GetRequiredService<ITokenIssuer>()
            .Issue(User.Create(id, username, username, role, _ => "not-a-hash")).AccessToken;

    private static HttpRequestMessage Request(HttpMethod method, string path, string? bearer)
    {
        var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        return request;
    }

    [Fact]
    public async Task RATE_1_E02_with_a_lowered_reads_limit_gets_429_for_the_same_user_only_and_the_global_cap_comes_first()
    {
        // Global cap 1 and reads 1 token: with nothing else running, the user's first E02 answers 200, the second 429.
        using var client = factory.CreateClient();
        var adjusterA = Token(SeedScenarioCatalogue.AdjusterA.Id, "adjuster.a", Role.Adjuster);
        var manager = Token(SeedScenarioCatalogue.Manager.Id, "manager", Role.Manager);

        using (var ok = await client.SendAsync(Request(HttpMethod.Get, "/api/me", adjusterA), TestContext.Current.CancellationToken))
        {
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        }

        using var refused = await client.SendAsync(Request(HttpMethod.Get, "/api/me", adjusterA), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.True(refused.Headers.Contains("Retry-After"));
        Assert.Equal("no-store", Assert.Single(refused.Headers.GetValues("Cache-Control")));

        // RATE-2 on E02: another user's partition is untouched.
        using var other = await client.SendAsync(Request(HttpMethod.Get, "/api/me", manager), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
    }

    [Fact]
    public async Task RATE_4_with_the_global_cap_full_a_missing_token_still_gets_401_and_a_Manager_on_an_Adjuster_route_still_gets_403()
    {
        using var client = factory.CreateClient();
        var manager = Token(SeedScenarioCatalogue.Manager.Id, "manager", Role.Manager);

        var held = client.GetAsync(new Uri("/probe/gate", UriKind.Relative), TestContext.Current.CancellationToken);
        await factory.GateEntered.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        using var noToken = await client.SendAsync(Request(HttpMethod.Get, "/api/me", null), TestContext.Current.CancellationToken);
        using var forbidden = await client.SendAsync(Request(HttpMethod.Post, "/probe/adjuster", manager), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, noToken.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        var body = JsonNode.Parse(await forbidden.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!.AsObject();
        Assert.Equal("ROLE_NOT_PERMITTED", (string?)body["code"]);

        factory.ReleaseGate();
        using var first = await held;
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
    }

    [Fact]
    public async Task An_E01_sign_in_refused_with_429_writes_no_sign_in_log_event_7000_or_7001()
    {
        // Sign-in has one token: the first attempt (a wrong password) reaches the endpoint and logs 7001; the second is
        // refused by the rate limiter before the endpoint runs, so it logs neither 7000 nor 7001 (T3.02a follow-up F1).
        using var client = factory.CreateClient();
        var wrongPassword = "probe." + Guid.NewGuid().ToString("N");
        using var first = await PostSignInAsync(client, wrongPassword);
        Assert.Equal(HttpStatusCode.Unauthorized, first.StatusCode);
        Assert.Single(factory.Logs.Entries, e => e.EventId.Id == 7001);

        using var refused = await PostSignInAsync(client, wrongPassword);

        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.Single(factory.Logs.Entries, e => e.EventId.Id == 7001);
        Assert.DoesNotContain(factory.Logs.Entries, e => e.EventId.Id == 7000);
    }

    private static async Task<HttpResponseMessage> PostSignInAsync(HttpClient client, string password)
    {
        using var content = new StringContent(
            JsonSerializer.Serialize(new { username = "adjuster.a", password }),
            System.Text.Encoding.UTF8,
            "application/json");
        return await client.PostAsync(new Uri("/api/auth/sign-in", UriKind.Relative), content, TestContext.Current.CancellationToken);
    }
}
