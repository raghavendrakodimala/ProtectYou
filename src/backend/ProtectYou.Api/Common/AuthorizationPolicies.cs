using Microsoft.AspNetCore.Authorization;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.Common;

/// <summary>
/// The named authorization policies (design.md Security "Authorization policies"; CP-1; DOM-63; HLD-6.1 first layer).
/// Policies name no authentication scheme (T3.05 blocker ruling 7 c): they only read the principal that the SEC-10
/// claims transformation has accepted. The role rule is enforced a second time in the Domain (INV-04).
/// </summary>
public static class AuthorizationPolicies
{
    /// <summary>Any signed-in user (read endpoints shared by both roles).</summary>
    public const string Authenticated = nameof(Authenticated);

    /// <summary>Role <c>Adjuster</c>: every command, append, preview and adjuster-only list.</summary>
    public const string AdjusterOnly = nameof(AdjusterOnly);

    /// <summary>Role <c>Manager</c>: the S1 dashboard, the S2 approval queue and decisions.</summary>
    public const string ManagerOnly = nameof(ManagerOnly);

    /// <summary>Registers the three policies.</summary>
    /// <param name="options">The authorization options.</param>
    public static void Register(AuthorizationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        options.AddPolicy(Authenticated, policy => policy.RequireAuthenticatedUser());
        options.AddPolicy(AdjusterOnly, policy => policy
            .RequireAuthenticatedUser()
            .RequireClaim(CurrentActorFromPrincipal.RoleClaim, nameof(Role.Adjuster)));
        options.AddPolicy(ManagerOnly, policy => policy
            .RequireAuthenticatedUser()
            .RequireClaim(CurrentActorFromPrincipal.RoleClaim, nameof(Role.Manager)));
    }
}
