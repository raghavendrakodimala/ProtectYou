using Microsoft.AspNetCore.Http.HttpResults;
using ProtectYou.Api.Common.Limits;

namespace ProtectYou.Api.Common;

/// <summary>
/// The <c>/api</c> fallback (Security "Non-API endpoints", SEC-03, SEC-11; AUTH-NONAPI): answers every <c>/api</c> path
/// that no endpoint matches with 404 <c>ProblemDetails</c>, never <c>index.html</c>. Paths under <c>/api/claims/</c>
/// (a claim number that failed <see cref="RouteConstraints.ClaimNumber"/>) get <c>CLAIM_NOT_FOUND</c> with the fixed
/// <c>RouteConstraint</c> detail, which does not echo the value; every other path gets <c>ROUTE_NOT_FOUND</c>.
/// Anonymous: it reveals nothing. The raw path is never logged or written.
/// </summary>
public static class ApiFallback
{
    /// <summary>The route pattern of the fallback within the <c>/api</c> group.</summary>
    public const string GroupPattern = "/{**rest}";

    /// <summary>The route pattern of the fallback, more specific than the SPA fallback.</summary>
    public const string Pattern = ApiRouteGroup.Prefix + GroupPattern;

    /// <summary>The path whose unmatched sub-paths are claim numbers that failed the route constraint.</summary>
    public const string ClaimsPath = "/api/claims";

    /// <summary>
    /// Maps the fallback (anonymous, rate-limited by the <c>not-found</c> policy; LLD-H54 H54-4) inside the <c>/api</c>
    /// group (<see cref="ApiRouteGroup.Map"/>), so its full pattern is <see cref="Pattern"/>.
    /// </summary>
    /// <param name="api">The <c>/api</c> route group.</param>
    /// <returns>The endpoint convention builder.</returns>
    public static IEndpointConventionBuilder MapApiFallback(this RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);

        return api.MapFallback(GroupPattern, Handle).AllowAnonymous().RequireRateLimiting(RateLimitPolicies.NotFound);
    }

    /// <summary>Builds the 404 for an unmatched <c>/api</c> path.</summary>
    /// <param name="context">The request.</param>
    /// <param name="mapper">The one <c>ProblemDetails</c> mapper.</param>
    /// <returns>The 404 <c>ProblemDetails</c> result.</returns>
    public static ProblemHttpResult Handle(HttpContext context, ProblemDetailsMapper mapper)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(mapper);

        var error = context.Request.Path.StartsWithSegments(ClaimsPath, StringComparison.OrdinalIgnoreCase, out var rest)
            && rest.HasValue && rest.Value!.Length > 1
            ? ApiErrors.ClaimNotFoundRouteConstraint()
            : ApiErrors.RouteNotFound();

        return TypedResults.Problem(mapper.ToProblem(error, context));
    }
}
