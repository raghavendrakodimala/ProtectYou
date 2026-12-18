using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Net.Http.Headers;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.Common;

/// <summary>
/// The authorization middleware's result handler (CP-1; design.md Security "Authentication" and "T3.05 blocker ruling"
/// 2). Every 401 <c>UNAUTHENTICATED</c> is written here, in the <c>Challenged</c> branch: <c>WWW-Authenticate: Bearer</c>
/// with no parameters (RFC 9110 §15.5.2) and the <c>ProblemDetails</c> of <see cref="ApiErrors.Unauthenticated"/>
/// through <see cref="ProblemDetailsMapper"/>, so a missing, expired, tampered or revoked token never gets an empty
/// response. The bearer handler's own challenge never runs. A forbid for an unauthenticated principal (the SEC-10
/// rejection, see <see cref="IsUnauthenticated"/>) is answered the same way. Registered as a singleton; a forbid
/// for a signed-in user gets the 403 <c>ProblemDetails</c> of <see cref="Forbidden"/> (T3.06); success is delegated to the
/// framework's default handler.
/// </summary>
/// <param name="mapper">The one <c>ProblemDetails</c> mapper.</param>
public sealed class ProblemAuthorizationResultHandler(ProblemDetailsMapper mapper) : IAuthorizationMiddlewareResultHandler
{
    /// <summary>The <c>WWW-Authenticate</c> value of every 401: the scheme only, no parameters (protocol text, not display text).</summary>
    public const string BearerChallenge = "Bearer";

    private readonly AuthorizationMiddlewareResultHandler _default = new();

    /// <inheritdoc />
    public Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(authorizeResult);

        if (IsUnauthenticated(context, authorizeResult))
        {
            return Unauthenticated(context, mapper).ExecuteAsync(context);
        }

        // An authenticated user who fails a policy: 403 ProblemDetails, never an empty 403 (DOM-63, ruling 2).
        return authorizeResult.Forbidden
            ? Forbidden(context, mapper).ExecuteAsync(context)
            : _default.HandleAsync(next, context, policy, authorizeResult);
    }

    /// <summary>
    /// Builds the 403 for a signed-in user who failed a policy: <c>MANAGER_ONLY</c> when the endpoint requires
    /// <see cref="AuthorizationPolicies.ManagerOnly"/>, otherwise <c>ROLE_NOT_PERMITTED</c> (the Manager on an
    /// <see cref="AuthorizationPolicies.AdjusterOnly"/> endpoint). Both come from the one error factories and mapper.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="mapper">The one <c>ProblemDetails</c> mapper.</param>
    /// <returns>The 403 <c>ProblemDetails</c> result.</returns>
    public static ProblemHttpResult Forbidden(HttpContext context, ProblemDetailsMapper mapper)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(mapper);

        var managerOnly = context.GetEndpoint()?.Metadata.GetOrderedMetadata<IAuthorizeData>()
            .Any(data => string.Equals(data.Policy, AuthorizationPolicies.ManagerOnly, StringComparison.Ordinal)) == true;
        var error = managerOnly
            ? context.GetEndpoint()?.Metadata.GetMetadata<Approvals.ApprovalDecisionMetadata>() is not null
                ? DomainErrors.NotPermittedToApprove() // Stretch 2, E43 and E44 (EC-54)
                : ApiErrors.ManagerOnly()
            : DomainErrors.RoleNotPermitted();
        return TypedResults.Problem(mapper.ToProblem(error, context));
    }

    /// <summary>
    /// True for a challenge, and for a forbid whose principal is not authenticated. The second case is the SEC-10
    /// rejection: the bearer scheme authenticated the token, so the framework's policy evaluator reads the request's
    /// authenticate result as succeeded and returns <c>Forbidden</c>, although <see cref="CurrentActorFromPrincipal"/>
    /// replaced the principal with an unauthenticated one. An unauthenticated caller always gets the 401, never a 403
    /// (ruling 7 b).
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="authorizeResult">The policy result.</param>
    /// <returns>Whether to answer 401 <c>UNAUTHENTICATED</c>.</returns>
    public static bool IsUnauthenticated(HttpContext context, PolicyAuthorizationResult authorizeResult)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(authorizeResult);

        return authorizeResult.Challenged
            || (authorizeResult.Forbidden && context.User.Identity?.IsAuthenticated != true);
    }

    /// <summary>
    /// Sets <c>WWW-Authenticate: Bearer</c> and builds the 401 <c>UNAUTHENTICATED</c> result; also used by E02 when the
    /// user disappeared after the SEC-10 check (ruling 5).
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="mapper">The one <c>ProblemDetails</c> mapper.</param>
    /// <returns>The 401 <c>ProblemDetails</c> result.</returns>
    public static ProblemHttpResult Unauthenticated(HttpContext context, ProblemDetailsMapper mapper)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(mapper);

        SetChallengeHeader(context);
        return TypedResults.Problem(mapper.ToProblem(ApiErrors.Unauthenticated(), context));
    }

    /// <summary>Sets <c>WWW-Authenticate</c> to exactly <see cref="BearerChallenge"/> (one value).</summary>
    /// <param name="context">The request.</param>
    public static void SetChallengeHeader(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        context.Response.Headers[HeaderNames.WWWAuthenticate] = BearerChallenge;
    }
}
