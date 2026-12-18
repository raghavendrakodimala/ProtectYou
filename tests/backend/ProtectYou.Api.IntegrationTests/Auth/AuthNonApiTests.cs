using System.Net;
using System.Text.Json.Nodes;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Auth;

/// <summary>
/// AUTH-NONAPI (Task T8.03; design.md "Required authorization tests", SEC-03, SEC-11; the two <c>/api</c> cases only, the
/// deep-link and static-bundle cases run in Playwright T10.02, SAR-3-02): an unknown <c>/api</c> path without a token gets
/// 404 <c>ROUTE_NOT_FOUND</c> <c>ProblemDetails</c>, not HTML; a claim number that fails the route constraint gets 404
/// <c>CLAIM_NOT_FOUND</c> with the fixed detail, the value not echoed. Needs no database.
/// </summary>
public sealed class AuthNonApiTests
{
    [Fact]
    public async Task Unknown_api_path_without_a_token_gets_404_ROUTE_NOT_FOUND_problem_json()
    {
        var (status, contentType, body) = await GetAsync("/api/does-not-exist");

        Assert.Equal(HttpStatusCode.NotFound, status);
        Assert.Equal("application/problem+json", contentType);
        Assert.Equal("ROUTE_NOT_FOUND", (string?)body["code"]);
    }

    [Fact]
    public async Task Malformed_claim_number_gets_the_fixed_CLAIM_NOT_FOUND_without_echoing_the_value()
    {
        const string value = "UK-MOT-0001234567890123";

        var (status, contentType, body) = await GetAsync("/api/claims/" + value);

        Assert.Equal(HttpStatusCode.NotFound, status);
        Assert.Equal("application/problem+json", contentType);
        Assert.Equal("CLAIM_NOT_FOUND", (string?)body["code"]);
        Assert.Equal("No claim has this number.", (string?)body["detail"]);
        Assert.DoesNotContain(value, body.ToJsonString(), StringComparison.Ordinal);
    }

    private static async Task<(HttpStatusCode Status, string? ContentType, JsonObject Body)> GetAsync(string path)
    {
        await using var factory = new ProbeWorkbenchFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);
        var raw = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        return (response.StatusCode, response.Content.Headers.ContentType?.MediaType, JsonNode.Parse(raw)!.AsObject());
    }
}
