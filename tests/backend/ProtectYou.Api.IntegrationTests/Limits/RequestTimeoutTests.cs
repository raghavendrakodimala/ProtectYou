using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Limits;

/// <summary>Request timeouts (Task T3.02a; HLD-6.16 item 4; LLD-H54 H54-4; TIMEOUT-1). Needs no database.</summary>
public sealed class RequestTimeoutTests
{
    [Fact]
    public async Task TIMEOUT_1_a_request_over_its_time_limit_gets_504_ProblemDetails_and_is_logged()
    {
        await using var factory = new ProbeWorkbenchFactory { LowersRateLimits = true };
        factory.Settings["RequestTimeouts:DefaultSeconds"] = "1";
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/probe/slow", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.GatewayTimeout, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("no-store", Assert.Single(response.Headers.GetValues("Cache-Control")));
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!.AsObject();
        Assert.Equal(["type", "title", "status", "detail", "code", "traceId"], body.Select(p => p.Key).ToArray());
        Assert.Equal("https://protectyou.local/problems/request-timeout", (string?)body["type"]);
        Assert.Equal("Request took too long", (string?)body["title"]);
        Assert.Equal(504, (int?)body["status"]);
        Assert.Equal(
            "The request took too long to finish. It may not have been saved: use Check again before trying anything else.",
            (string?)body["detail"]);
        Assert.Equal("REQUEST_TIMEOUT", (string?)body["code"]);
        Assert.Matches("^[0-9a-f]{32}$", (string?)body["traceId"]);

        var entry = Assert.Single(factory.Logs.Entries, e => e.EventId.Id == 1003);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Contains("/probe/slow", entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_endpoint_without_a_timeout_policy_has_no_time_limit()
    {
        await using var factory = new ProbeWorkbenchFactory();
        factory.Settings["RequestTimeouts:DefaultSeconds"] = "1";
        using var client = factory.CreateClient();

        // /probe/record carries no timeout metadata (no DefaultPolicy, R8-12); it answers normally.
        using var response = await client.GetAsync(new Uri("/probe/record", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
