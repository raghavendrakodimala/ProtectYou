using System.Security.Claims;

namespace ProtectYou.Api.Common.Limits;

/// <summary>
/// The one partition-key function of the rate limiter (S54-06; LLD-H54 H54-4 "Partition key"). The key is the user id of an
/// authenticated principal (a GUID in the <c>sub</c> claim, the claim the current-actor port reads); every other request
/// maps to its policy's constant partition. Never derived from headers, query, route values, the client address or the
/// raw token, so the number of partitions is bounded by the seeded users.
/// </summary>
public static class RateLimitPartitionKeys
{
    /// <summary>The constant partition of an unauthenticated request (and of <c>sign-in</c>).</summary>
    public const string Anonymous = "anonymous";

    /// <summary>The constant partition of the <c>not-found</c> policy.</summary>
    public const string NotFoundPartition = "not-found";

    /// <summary>The partition key of <paramref name="context"/> under <paramref name="policyName"/>.</summary>
    /// <param name="context">The request.</param>
    /// <param name="policyName">A <see cref="RateLimitPolicies"/> constant, or <see cref="RateLimitPolicies.None"/>.</param>
    /// <returns>A closed-set constant or a user id in <c>D</c> format.</returns>
    public static string For(HttpContext context, string policyName)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(policyName);

        return policyName switch
        {
            RateLimitPolicies.SignIn => Anonymous,
            RateLimitPolicies.NotFound => NotFoundPartition,
            _ => UserId(context)?.ToString("D") ?? Anonymous,
        };
    }

    /// <summary>The user id of an authenticated principal whose <c>sub</c> claim is a GUID, else null.</summary>
    /// <param name="context">The request.</param>
    /// <returns>The user id, or null.</returns>
    public static Guid? UserId(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        ClaimsPrincipal user = context.User;
        return user.Identity?.IsAuthenticated == true && Guid.TryParse(user.FindFirst(RequestLogMiddleware.SubjectClaim)?.Value, out var id)
            ? id
            : null;
    }
}
