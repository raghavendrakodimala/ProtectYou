using System.Globalization;
using System.Net;
using System.Security.Claims;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using ProtectYou.Api.Common;
using ProtectYou.Api.Common.Limits;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Limits;

/// <summary>
/// Rate limiting (Task T3.02a; HLD-6.16 item 1; LLD-H54 H54-4, H54-7; RT-1, RT-2, RT-3). The limits are lowered through
/// configuration only. These tests need no database: <c>/probe/gate</c> is a <c>reads</c> endpoint, <c>/probe/sign-in</c> a
/// <c>sign-in</c> endpoint, and <c>X-Probe-User</c> signs an anonymous probe request in as a user (the per-user partitions).
/// The E01/E02 and role-probe cases are in <see cref="RateLimitAuthTests"/>.
/// </summary>
public sealed class RateLimitTests
{
    private static readonly Uri Gate = new("/probe/gate", UriKind.Relative);

    private static ProbeWorkbenchFactory Lowered(Action<Dictionary<string, string?>> edit)
    {
        var factory = new ProbeWorkbenchFactory { LowersRateLimits = true };
        edit(factory.Settings);
        factory.ReleaseGate();
        return factory;
    }

    private static void OneReadToken(Dictionary<string, string?> s)
    {
        s["RateLimiting:Reads:TokenLimit"] = "1";
        s["RateLimiting:Reads:TokensPerPeriod"] = "1";
        s["RateLimiting:Reads:ReplenishmentPeriodSeconds"] = "3600";
    }

    private static HttpRequestMessage Get(string path, Guid? user = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        if (user is { } id)
        {
            request.Headers.Add(ProbeWorkbenchFactory.ProbeUserHeader, id.ToString("D"));
        }

        return request;
    }

    private static async Task<HttpStatusCode> StatusOf(HttpClient client, string path, Guid? user = null)
    {
        using var request = Get(path, user);
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        return response.StatusCode;
    }

    [Fact]
    public async Task RATE_1_shape_a_refused_request_gets_429_ProblemDetails_with_Retry_After_and_no_store()
    {
        await using var factory = Lowered(OneReadToken);
        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, await StatusOf(client, "/probe/gate"));

        using var request = Get("/probe/gate");
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.True(int.Parse(Assert.Single(response.Headers.GetValues("Retry-After")), CultureInfo.InvariantCulture) >= 1);
        Assert.Equal("no-store", Assert.Single(response.Headers.GetValues("Cache-Control")));
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!.AsObject();
        Assert.Equal(["type", "title", "status", "detail", "code", "traceId"], body.Select(p => p.Key).ToArray());
        Assert.Equal("https://protectyou.local/problems/rate-limited", (string?)body["type"]);
        Assert.Equal("Too many requests", (string?)body["title"]);
        Assert.Equal(429, (int?)body["status"]);
        Assert.Equal("You have sent too many requests in a short time. Nothing was changed. Wait a moment and try again.", (string?)body["detail"]);
        Assert.Equal("RATE_LIMITED", (string?)body["code"]);
        Assert.Matches("^[0-9a-f]{32}$", (string?)body["traceId"]);
    }

    [Fact]
    public async Task RATE_2_one_user_at_its_limit_does_not_affect_another()
    {
        await using var factory = Lowered(OneReadToken);
        using var client = factory.CreateClient();
        var userA = Guid.NewGuid();
        var userB = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.OK, await StatusOf(client, "/probe/gate", userA));
        Assert.Equal(HttpStatusCode.TooManyRequests, await StatusOf(client, "/probe/gate", userA));
        Assert.Equal(HttpStatusCode.OK, await StatusOf(client, "/probe/gate", userB));
    }

    [Fact]
    public async Task RATE_3_sign_in_has_its_own_constant_partition_apart_from_the_not_found_flood()
    {
        await using var factory = Lowered(s =>
        {
            s["RateLimiting:NotFound:TokenLimit"] = "2";
            s["RateLimiting:NotFound:TokensPerPeriod"] = "1";
            s["RateLimiting:NotFound:ReplenishmentPeriodSeconds"] = "3600";
            s["RateLimiting:SignIn:TokenLimit"] = "2";
            s["RateLimiting:SignIn:TokensPerPeriod"] = "1";
            s["RateLimiting:SignIn:ReplenishmentPeriodSeconds"] = "3600";
        });
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.NotFound, await StatusOf(client, "/api/nothing-here-1"));
        Assert.Equal(HttpStatusCode.NotFound, await StatusOf(client, "/api/nothing-here-2"));
        using var refused = Get("/api/nothing-here-3");
        using var refusal = await client.SendAsync(refused, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.TooManyRequests, refusal.StatusCode);
        var body = JsonNode.Parse(await refusal.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!.AsObject();
        Assert.Equal("RATE_LIMITED", (string?)body["code"]);

        // The sign-in partition is untouched by the flood; it runs out only by its own two tokens.
        Assert.Equal(HttpStatusCode.OK, await StatusOf(client, "/probe/sign-in"));
        Assert.Equal(HttpStatusCode.OK, await StatusOf(client, "/probe/sign-in"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await StatusOf(client, "/probe/sign-in"));
    }

    [Fact]
    public async Task Global_cap_refuses_the_next_request_at_once_and_a_held_request_still_completes()
    {
        await using var factory = new ProbeWorkbenchFactory { LowersRateLimits = true };
        factory.Settings["RateLimiting:Global:PermitLimit"] = "1";
        using var client = factory.CreateClient();

        var held = client.GetAsync(Gate, TestContext.Current.CancellationToken);
        await factory.GateEntered.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        // TIMEOUT-3 probe part: over the cap a request gets 429 at once with a body, never an empty 2xx.
        using var request = Get("/probe/record");
        using var refused = await client.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.Equal("1", Assert.Single(refused.Headers.GetValues("Retry-After")));
        var body = JsonNode.Parse(await refused.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!.AsObject();
        Assert.Equal("RATE_LIMITED", (string?)body["code"]);

        factory.ReleaseGate();
        using var first = await held;
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, await StatusOf(client, "/probe/record"));
    }

    [Fact]
    public async Task A_refusal_logs_Debug_every_time_and_Warning_once_per_policy_and_partition_window()
    {
        await using var factory = Lowered(s =>
        {
            OneReadToken(s);
            s["Logging:LogLevel:ProtectYou.Api.Common"] = "Debug";
        });
        using var client = factory.CreateClient();
        var user = Guid.NewGuid();

        await StatusOf(client, "/probe/gate", user);
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(HttpStatusCode.TooManyRequests, await StatusOf(client, "/probe/gate", user));
        }

        var debug = factory.Logs.Entries.Where(e => e.EventId.Id == 1002).ToList();
        var warning = Assert.Single(factory.Logs.Entries, e => e.EventId.Id == 1005);
        Assert.Equal(3, debug.Count);
        Assert.All(debug, e => Assert.Equal(LogLevel.Debug, e.Level));
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.Contains("/probe/gate", warning.Message, StringComparison.Ordinal);
        Assert.Contains("reads", warning.Message, StringComparison.Ordinal);
        Assert.Contains(user.ToString("D"), warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task R8_4_a_429_request_line_is_Debug_and_a_200_request_line_is_Information()
    {
        await using var factory = Lowered(s =>
        {
            OneReadToken(s);
            s["Logging:LogLevel:ProtectYou.Api.Common"] = "Debug";
        });
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, await StatusOf(client, "/probe/gate"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await StatusOf(client, "/probe/gate"));

        var lines = factory.Logs.Entries.Where(e => e.EventId.Id == 1000).ToList();
        Assert.Equal(LogLevel.Information, Assert.Single(lines, e => e.Message.Contains("responded 200", StringComparison.Ordinal)).Level);
        Assert.Equal(LogLevel.Debug, Assert.Single(lines, e => e.Message.Contains("responded 429", StringComparison.Ordinal)).Level);
    }

    [Fact]
    public void Partition_key_is_the_user_id_of_an_authenticated_principal_else_a_constant()
    {
        var user = Guid.NewGuid();
        static DefaultHttpContext Principal(string sub) => new()
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(RequestLogMiddleware.SubjectClaim, sub)], "test")),
        };
        var signedIn = Principal(user.ToString("D"));
        var notAGuid = Principal("not-a-guid");
        var anonymous = new DefaultHttpContext();
        anonymous.Request.Headers["X-Forwarded-For"] = "10.0.0.1";

        Assert.Equal(user.ToString("D"), RateLimitPartitionKeys.For(signedIn, RateLimitPolicies.Reads));
        Assert.Equal(user.ToString("D"), RateLimitPartitionKeys.For(signedIn, RateLimitPolicies.Uploads));
        Assert.Equal("anonymous", RateLimitPartitionKeys.For(anonymous, RateLimitPolicies.Commands));
        Assert.Equal("anonymous", RateLimitPartitionKeys.For(notAGuid, RateLimitPolicies.Reads));
        Assert.Equal("anonymous", RateLimitPartitionKeys.For(signedIn, RateLimitPolicies.SignIn));
        Assert.Equal("not-found", RateLimitPartitionKeys.For(signedIn, RateLimitPolicies.NotFound));
        Assert.Equal("anonymous", RateLimitPartitionKeys.For(anonymous, RateLimitPolicies.None));
    }

    [Fact]
    public void The_warning_gate_allows_one_warning_per_key_per_window()
    {
        using var gate = new RateLimitWarningGate();

        Assert.True(gate.TryAcquire("reads", "u1"));
        Assert.False(gate.TryAcquire("reads", "u1"));
        Assert.True(gate.TryAcquire("reads", "u2"));
        Assert.True(gate.TryAcquire("commands", "u1"));
    }
}
