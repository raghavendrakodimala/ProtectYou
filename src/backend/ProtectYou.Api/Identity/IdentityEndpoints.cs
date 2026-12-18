using Microsoft.AspNetCore.Http.HttpResults;
using ProtectYou.Api.Common;
using ProtectYou.Api.Common.Limits;
using ProtectYou.Api.Common.Logging;
using ProtectYou.Application.Identity;

namespace ProtectYou.Api.Identity;

/// <summary>
/// The Identity endpoints E01 sign-in (anonymous) and E02 current user (authenticated) (API contracts "Endpoint
/// catalogue"; design.md Security "Authentication" and "T3.05 blocker ruling" 1, 2, 5; FR-01…FR-05).
/// </summary>
public static class IdentityEndpoints
{
    /// <summary>The E01 route.</summary>
    public const string SignInRoute = "/api/auth/sign-in";

    /// <summary>The E02 route.</summary>
    public const string MeRoute = "/api/me";

    /// <summary>
    /// Maps E01 (policy <c>sign-in</c>) and E02 (policy <c>reads</c>) inside the <c>/api</c> route group
    /// (<see cref="ApiRouteGroup.Map"/>; T3.02a, R8-11), so the full routes are <see cref="SignInRoute"/> and <see cref="MeRoute"/>.
    /// </summary>
    /// <param name="api">The <c>/api</c> route group.</param>
    /// <returns>The route group.</returns>
    public static RouteGroupBuilder MapIdentityEndpoints(this RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);

        api.MapPost(SignInRoute[ApiRouteGroup.Prefix.Length..], SignInAsync).AllowAnonymous().RequireRateLimiting(RateLimitPolicies.SignIn);
        api.MapGet(MeRoute[ApiRouteGroup.Prefix.Length..], GetCurrentUserAsync).RequireAuthorization().RequireRateLimiting(RateLimitPolicies.Reads);
        return api;
    }

    /// <summary>
    /// E01: 200 <see cref="SignInResponse"/>; 400 <c>VALIDATION_FAILED</c> for a missing field; 401 <c>SIGN_IN_FAILED</c>
    /// with <c>WWW-Authenticate: Bearer</c>, identical for an unknown user and a wrong password. Logs 7000 or 7001 from the
    /// result only (stored values, the outcome code); a request that is refused before the sign-in logs neither.
    /// </summary>
    /// <param name="request">The bound body.</param>
    /// <param name="signIn">The use case.</param>
    /// <param name="mapper">The one <c>ProblemDetails</c> mapper.</param>
    /// <param name="loggers">The logger factory.</param>
    /// <param name="context">The request.</param>
    /// <param name="ct">The request's abort token.</param>
    /// <returns>The result.</returns>
    public static async Task<Results<Ok<SignInResponse>, ProblemHttpResult>> SignInAsync(
        SignInRequest request,
        SignIn signIn,
        ProblemDetailsMapper mapper,
        ILoggerFactory loggers,
        HttpContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(signIn);
        ArgumentNullException.ThrowIfNull(mapper);
        ArgumentNullException.ThrowIfNull(loggers);
        ArgumentNullException.ThrowIfNull(context);

        List<FieldError> missing = [];
        if (request.Username is null)
        {
            missing.Add(new FieldError("username", ValidationRules.Required));
        }

        if (request.Password is null)
        {
            missing.Add(new FieldError("password", ValidationRules.Required));
        }

        if (missing.Count > 0)
        {
            return TypedResults.Problem(mapper.ToProblem(ApiErrors.ValidationFailed(missing), context));
        }

        var result = await signIn.ExecuteAsync(request.Username!, request.Password!, ct);
        var logger = loggers.CreateLogger(typeof(IdentityEndpoints));
        if (!result.IsSuccess)
        {
            IdentityLog.SignInFailed(logger, result.Error.Code);
            ProblemAuthorizationResultHandler.SetChallengeHeader(context);
            return TypedResults.Problem(mapper.ToProblem(result.Error, context));
        }

        IdentityLog.SignInSucceeded(logger, result.Value.User.Id, result.Value.User.Username);
        return TypedResults.Ok(SignInResponse.From(result.Value));
    }

    /// <summary>
    /// E02: 200 <see cref="UserDto"/> of the request's accepted actor; 401 <c>UNAUTHENTICATED</c> with
    /// <c>WWW-Authenticate: Bearer</c> when the user was removed after the SEC-10 check (ruling 5).
    /// </summary>
    /// <param name="getCurrentUser">The use case.</param>
    /// <param name="mapper">The one <c>ProblemDetails</c> mapper.</param>
    /// <param name="context">The request.</param>
    /// <param name="ct">The request's abort token.</param>
    /// <returns>The result.</returns>
    public static async Task<Results<Ok<UserDto>, ProblemHttpResult>> GetCurrentUserAsync(
        GetCurrentUser getCurrentUser,
        ProblemDetailsMapper mapper,
        HttpContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(getCurrentUser);
        ArgumentNullException.ThrowIfNull(mapper);
        ArgumentNullException.ThrowIfNull(context);

        var user = await getCurrentUser.ExecuteAsync(ct);
        return user is null
            ? ProblemAuthorizationResultHandler.Unauthenticated(context, mapper)
            : TypedResults.Ok(UserDto.From(user));
    }
}
