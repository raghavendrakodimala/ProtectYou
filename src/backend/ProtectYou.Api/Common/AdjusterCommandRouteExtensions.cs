using ProtectYou.Api.Common.Limits;

namespace ProtectYou.Api.Common;

/// <summary>The route metadata every adjuster command endpoint shares.</summary>
internal static class AdjusterCommandRouteExtensions
{
    /// <summary>Requires <see cref="AuthorizationPolicies.AdjusterOnly"/> and the <c>commands</c> rate-limit policy, in that order.</summary>
    /// <param name="builder">The endpoint builder.</param>
    /// <returns>The endpoint builder.</returns>
    internal static RouteHandlerBuilder AsAdjusterCommand(this RouteHandlerBuilder builder) =>
        builder.RequireAuthorization(AuthorizationPolicies.AdjusterOnly).RequireRateLimiting(RateLimitPolicies.Commands);
}
