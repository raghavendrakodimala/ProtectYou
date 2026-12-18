using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.IntegrationTests.Auth;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Limits;

/// <summary>
/// RATE-COVERAGE (Task T8.01; HLD-6.16 item 1; LLD-H54 H54-4 "Policy names" and "Timeouts", H54-7 RATE-COVERAGE, S54-06,
/// R8-12): reflection over the application's <see cref="EndpointDataSource"/>, driven by the same endpoint table as
/// AUTH-COVERAGE. Every <c>/api</c> endpoint carries exactly one named rate-limit policy, the one H54-4 names (E01
/// <c>sign-in</c>, E02 to E20 <c>reads</c>, E21 to E37 <c>commands</c>, E38 to E40 <c>uploads</c>, the <c>/api</c> fallback
/// <c>not-found</c>) and request-timeout metadata (<c>default</c>, <c>uploads</c> on E38 to E40, <c>download</c> on E16).
/// Only the static assets, the SPA fallback and the Development OpenAPI document carry <c>DisableRateLimiting</c>. The
/// T3.02a probes are not in the endpoint source.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class RateLimitCoverageTests(TestDatabase database)
{
    private const string ApiFallbackPattern = "/api/{**rest}";

    [Fact]
    public async Task Every_api_endpoint_has_exactly_the_named_rate_limit_policy_and_a_timeout()
    {
        await using var factory = new AuthWorkbenchFactory(database);
        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToList();
        var failures = new List<string>();

        foreach (var endpoint in endpoints)
        {
            var raw = endpoint.RoutePattern.RawText ?? string.Empty;
            var policies = endpoint.Metadata.GetOrderedMetadata<EnableRateLimitingAttribute>();
            var disabled = endpoint.Metadata.GetMetadata<DisableRateLimitingAttribute>() is not null;

            if (!raw.StartsWith("/api", StringComparison.OrdinalIgnoreCase))
            {
                if (raw.StartsWith("/probe", StringComparison.OrdinalIgnoreCase))
                {
                    failures.Add($"The test probe {raw} is in the application's endpoint source.");
                }
                else if (!disabled || policies.Count != 0)
                {
                    failures.Add($"Non-API endpoint {raw} must carry DisableRateLimiting and no policy.");
                }

                continue;
            }

            string expectedPolicy;
            string expectedTimeout;
            string label;
            if (raw == ApiFallbackPattern)
            {
                (expectedPolicy, expectedTimeout, label) = ("not-found", "default", "the /api fallback");
            }
            else
            {
                var methods = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [];
                var normalised = EndpointTable.Normalise(raw);
                var row = EndpointTable.Rows.FirstOrDefault(r =>
                    methods.Contains(r.Method, StringComparer.OrdinalIgnoreCase)
                    && string.Equals(EndpointTable.Normalise(r.Pattern), normalised, StringComparison.OrdinalIgnoreCase));
                if (row is null)
                {
                    failures.Add($"Unlisted /api endpoint {raw}.");
                    continue;
                }

                (expectedPolicy, expectedTimeout, label) = (row.RateLimitPolicy, row.TimeoutPolicy, row.Id);
            }

            if (disabled)
            {
                failures.Add($"{label} must not carry DisableRateLimiting.");
            }

            if (policies.Count != 1)
            {
                failures.Add($"{label} carries {policies.Count} rate-limit policies, expected exactly one ({expectedPolicy}).");
            }
            else if (policies[0].PolicyName != expectedPolicy)
            {
                failures.Add($"{label} carries rate-limit policy '{policies[0].PolicyName}', expected '{expectedPolicy}'.");
            }

            // Endpoint metadata wins over the group's: the last RequestTimeoutAttribute is the effective one.
            var timeout = endpoint.Metadata.GetMetadata<RequestTimeoutAttribute>();
            if (timeout is null)
            {
                failures.Add($"{label} has no request-timeout metadata, expected '{expectedTimeout}'.");
            }
            else if (timeout.PolicyName != expectedTimeout)
            {
                failures.Add($"{label} has request-timeout policy '{timeout.PolicyName}', expected '{expectedTimeout}'.");
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }
}
