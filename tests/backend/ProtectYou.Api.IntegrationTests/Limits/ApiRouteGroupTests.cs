using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.Common;
using ProtectYou.Api.Common.Limits;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Limits;

/// <summary>
/// The <c>/api</c> route group conventions (Task T3.02a; R8-11, R8-12; LLD-H54 H54-4): E01, E02 and the fallback carry
/// request-timeout metadata, the 429 and 504 problem responses and their rate-limit policy. Needs no database.
/// </summary>
public sealed class ApiRouteGroupTests
{
    private static List<RouteEndpoint> AppEndpoints(ProbeWorkbenchFactory factory) =>
        [.. factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()];

    [Theory]
    [InlineData("/api/auth/sign-in", RateLimitPolicies.SignIn)]
    [InlineData("/api/me", RateLimitPolicies.Reads)]
    [InlineData(ApiFallback.Pattern, RateLimitPolicies.NotFound)]
    public void E01_E02_and_the_fallback_are_in_the_group_with_timeout_problem_responses_and_their_policy(string pattern, string policy)
    {
        using var factory = new ProbeWorkbenchFactory();
        var endpoint = Assert.Single(AppEndpoints(factory), e => e.RoutePattern.RawText == pattern);

        Assert.Equal(RequestTimeoutPolicies.Default, Assert.Single(endpoint.Metadata.GetOrderedMetadata<RequestTimeoutAttribute>()).PolicyName);
        Assert.Equal(policy, Assert.Single(endpoint.Metadata.GetOrderedMetadata<EnableRateLimitingAttribute>()).PolicyName);
        var problems = endpoint.Metadata.GetOrderedMetadata<IProducesResponseTypeMetadata>().ToList();
        foreach (var status in new[] { 429, 504 })
        {
            var metadata = Assert.Single(problems, p => p.StatusCode == status);
            Assert.Contains("application/problem+json", metadata.ContentTypes);
        }
    }

    [Fact]
    public void Every_api_endpoint_carries_request_timeout_metadata_and_the_probes_are_not_in_the_data_source()
    {
        using var factory = new ProbeWorkbenchFactory();
        var endpoints = AppEndpoints(factory);

        var api = endpoints.Where(e => e.RoutePattern.RawText?.StartsWith(ApiRouteGroup.Prefix + "/", StringComparison.Ordinal) == true).ToList();
        Assert.NotEmpty(api);
        Assert.All(api, e => Assert.NotEmpty(e.Metadata.GetOrderedMetadata<RequestTimeoutAttribute>()));
        Assert.DoesNotContain(endpoints, e => e.RoutePattern.RawText?.StartsWith("/probe/", StringComparison.Ordinal) == true);
    }

    [Fact]
    public void The_openapi_endpoint_is_exempt_from_rate_limiting_and_has_no_time_limit()
    {
        using var factory = new ProbeWorkbenchFactory();
        var openApi = Assert.Single(AppEndpoints(factory), e => e.RoutePattern.RawText?.StartsWith("/openapi/", StringComparison.Ordinal) == true);

        Assert.NotEmpty(openApi.Metadata.GetOrderedMetadata<DisableRateLimitingAttribute>());
        Assert.Empty(openApi.Metadata.GetOrderedMetadata<RequestTimeoutAttribute>());
    }
}
