using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Auth;

/// <summary>
/// AUTH-COVERAGE (Task T8.01; design.md "Required authorization tests", SEC-03; "Non-API endpoints"): a reflection test
/// over the application's <see cref="EndpointDataSource"/>. Every endpoint is either in the endpoint table (E02 to E40,
/// each with the policy the catalogue names and no <c>AllowAnonymous</c>) or on the explicit anonymous allow-list (E01,
/// static assets, the SPA fallback, the <c>/api</c> fallback, OpenAPI in <c>Development</c>). Any other
/// <c>AllowAnonymous</c> endpoint, an endpoint without policy metadata, an unlisted endpoint and a listed endpoint that is
/// not mapped each fail.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class AuthCoverageTests(TestDatabase database)
{
    private const string ApiFallbackPattern = "/api/{**rest}";

    [Fact]
    public async Task Every_endpoint_is_in_the_table_or_on_the_anonymous_allow_list()
    {
        await using var factory = new AuthWorkbenchFactory(database);
        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToList();
        var found = new Dictionary<string, int>();
        var failures = new List<string>();

        foreach (var endpoint in endpoints)
        {
            var raw = endpoint.RoutePattern.RawText ?? string.Empty;
            var anonymous = endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null;
            var authorize = endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>();

            if (!raw.StartsWith("/api", StringComparison.OrdinalIgnoreCase))
            {
                CheckNonApi(endpoint, raw, anonymous, failures);
                continue;
            }

            if (raw == ApiFallbackPattern)
            {
                found["fallback"] = found.GetValueOrDefault("fallback") + 1;
                if (!anonymous)
                {
                    failures.Add("The /api fallback must be AllowAnonymous.");
                }

                continue;
            }

            var methods = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [];
            var normalised = EndpointTable.Normalise(raw);
            var row = EndpointTable.Rows.FirstOrDefault(r =>
                methods.Contains(r.Method, StringComparer.OrdinalIgnoreCase)
                && string.Equals(EndpointTable.Normalise(r.Pattern), normalised, StringComparison.OrdinalIgnoreCase));
            if (row is null)
            {
                failures.Add($"Unlisted endpoint {string.Join('/', methods)} {raw}: add it to the endpoint table or remove it.");
                continue;
            }

            found[row.Id] = found.GetValueOrDefault(row.Id) + 1;
            if (row.Authorization == "Anonymous")
            {
                if (!anonymous)
                {
                    failures.Add($"{row.Id} must be AllowAnonymous.");
                }

                continue;
            }

            if (anonymous)
            {
                failures.Add($"{row.Id} carries AllowAnonymous but is not on the allow-list.");
            }

            if (authorize.Count == 0)
            {
                failures.Add($"{row.Id} has no authorization policy metadata.");
            }
            else if (row.Authorization == "AdjusterOnly" && !authorize.Any(a => a.Policy == "AdjusterOnly"))
            {
                failures.Add($"{row.Id} must use the AdjusterOnly policy.");
            }
            else if (row.Authorization == "ManagerOnly" && !authorize.Any(a => a.Policy == "ManagerOnly"))
            {
                failures.Add($"{row.Id} must use the ManagerOnly policy.");
            }
        }

        failures.AddRange(EndpointTable.Rows.Where(r => found.GetValueOrDefault(r.Id) != 1).Select(r => $"{r.Id} is mapped {found.GetValueOrDefault(r.Id)} times, expected once."));
        if (found.GetValueOrDefault("fallback") != 1)
        {
            failures.Add("The /api fallback must be mapped exactly once.");
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    private static void CheckNonApi(RouteEndpoint endpoint, string raw, bool anonymous, List<string> failures)
    {
        var display = endpoint.DisplayName ?? string.Empty;
        var known = raw.StartsWith("/openapi", StringComparison.OrdinalIgnoreCase)
            || raw.Contains("nonfile", StringComparison.OrdinalIgnoreCase)
            || raw.Contains("{**path:file}", StringComparison.OrdinalIgnoreCase) // MapStaticAssets' Development fallback
            || display.Contains("static", StringComparison.OrdinalIgnoreCase)
            || endpoint.Metadata.Any(m => m.GetType().Name.Contains("StaticAsset", StringComparison.OrdinalIgnoreCase));
        if (!known)
        {
            failures.Add($"Unlisted non-API endpoint {raw} ({display}).");
        }
        else if (!anonymous)
        {
            failures.Add($"Allow-listed non-API endpoint {raw} must be AllowAnonymous (public build output).");
        }
    }
}
