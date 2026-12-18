using System.Net;
using System.Text.Json.Nodes;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Errors;

/// <summary>
/// The <c>/api</c> fallback (Task T3.02; Security "Non-API endpoints" and "Route constraint", SEC-03, SEC-11;
/// AUTH-NONAPI API part): an unknown <c>/api</c> path gets 404 <c>ROUTE_NOT_FOUND</c> <c>ProblemDetails</c>, never HTML;
/// a claim number that fails the route constraint gets 404 <c>CLAIM_NOT_FOUND</c> with the fixed detail, value not
/// echoed. No token is sent (the fallback is anonymous). Needs no database.
/// </summary>
public sealed class ApiFallbackTests
{
    public static TheoryData<string, string> UnknownPaths => new()
    {
        { "GET", "/api/does-not-exist" },
        { "POST", "/api/does-not-exist" },
        { "DELETE", "/api/x/y/z" },
        { "GET", "/api/claims/" },
    };

    public static TheoryData<string> BadClaimNumbers => new()
    {
        "/api/claims/UK-MOT-0001234567890123",
        "/api/claims/UK<script>",
        "/api/claims/UK_MOT_000123",
        "/api/claims/%7Bassignee%7D",
        "/api/claims/UK-MOT-000123%27%20OR%201=1",
    };

    [Theory]
    [MemberData(nameof(UnknownPaths))]
    public async Task An_unknown_api_path_gets_404_ROUTE_NOT_FOUND_problem_json(string method, string path)
    {
        var (status, contentType, body) = await Send(method, path);

        Assert.Equal(HttpStatusCode.NotFound, status);
        Assert.Equal("application/problem+json", contentType);
        Assert.Equal("ROUTE_NOT_FOUND", (string?)body["code"]);
        Assert.Equal("https://protectyou.local/problems/route-not-found", (string?)body["type"]);
        Assert.Equal("Not found", (string?)body["title"]);
        Assert.Equal("There is no such address.", (string?)body["detail"]);
        Assert.Equal(404, (int?)body["status"]);
        Assert.Matches("^[0-9a-f]{32}$", (string?)body["traceId"]);
    }

    [Theory]
    [MemberData(nameof(BadClaimNumbers))]
    public async Task A_claim_number_failing_the_route_constraint_gets_the_fixed_CLAIM_NOT_FOUND(string path)
    {
        var (status, contentType, body) = await Send("GET", path);

        Assert.Equal(HttpStatusCode.NotFound, status);
        Assert.Equal("application/problem+json", contentType);
        Assert.Equal("CLAIM_NOT_FOUND", (string?)body["code"]);
        Assert.Equal("Claim not found", (string?)body["title"]);
        Assert.Equal("No claim has this number.", (string?)body["detail"]);
        var raw = body.ToJsonString();
        var value = Uri.UnescapeDataString(path["/api/claims/".Length..]);
        Assert.DoesNotContain(value, raw, StringComparison.Ordinal);
        Assert.DoesNotContain(path, raw, StringComparison.Ordinal);
        Assert.DoesNotContain("instance", raw, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_path_outside_api_is_not_answered_by_the_api_fallback()
    {
        await using var factory = new ProbeWorkbenchFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/not-api", UriKind.Relative), TestContext.Current.CancellationToken);

        // Since T3.05 an unmatched path outside /api is under the fallback authorization policy: an anonymous caller gets
        // 401 UNAUTHENTICATED, never the /api fallback's 404 ROUTE_NOT_FOUND.
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!.AsObject();
        Assert.Equal("UNAUTHENTICATED", (string?)body["code"]);
    }

    private static async Task<(HttpStatusCode Status, string? ContentType, JsonObject Body)> Send(string method, string path)
    {
        await using var factory = new ProbeWorkbenchFactory();
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), new Uri(path, UriKind.Relative));

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        var raw = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        return (response.StatusCode, response.Content.Headers.ContentType?.MediaType, JsonNode.Parse(raw)!.AsObject());
    }
}
