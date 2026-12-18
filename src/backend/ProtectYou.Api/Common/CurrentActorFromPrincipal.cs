using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using ProtectYou.Application.Common;
using ProtectYou.Application.Identity;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.Common;

/// <summary>
/// The current-actor port filled from the authenticated principal, and the SEC-10 user-exists check as a claims
/// transformation (design.md Security "Authentication" "Token" and "Actor"; "T3.05 blocker ruling" 3; FR-03, DOM-40).
/// Scoped: one instance per request serves the transformation and the use cases.
/// </summary>
/// <remarks>
/// <see cref="TransformAsync"/>: an unauthenticated principal passes unchanged. An authenticated one must carry exactly
/// one <c>sub</c> claim in GUID "D" format and exactly one <c>role</c> claim; the directory's <see cref="Actor"/> for
/// that id must exist and its role name must equal the <c>role</c> claim (ordinal). Then the principal passes unchanged
/// and the directory's actor is kept (id and role from the token, display name from the directory). Otherwise an
/// unauthenticated principal is returned, so the authorization policy challenges and
/// <see cref="ProblemAuthorizationResultHandler"/> writes the 401. The result is cached per (<c>sub</c>, <c>role</c>),
/// so the directory is read once per request. A directory failure is not caught (500, never anonymous). Logs nothing.
/// </remarks>
/// <param name="users">The staff users.</param>
/// <param name="accessor">The request accessor (the request's abort token).</param>
public sealed class CurrentActorFromPrincipal(IUserDirectory users, IHttpContextAccessor accessor) : ICurrentActor, IClaimsTransformation
{
    /// <summary>The claim that carries the role name (Security "Authentication"; ruling 6).</summary>
    public const string RoleClaim = "role";

    private (Guid UserId, string Role)? cachedKey;
    private Actor? accepted;

    /// <inheritdoc />
    public Actor Actor => accepted ?? throw new InvalidOperationException("No authenticated actor was accepted in this request.");

    /// <inheritdoc />
    public async Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        ArgumentNullException.ThrowIfNull(principal);

        if (principal.Identity?.IsAuthenticated != true)
        {
            return principal;
        }

        if (!TryReadKey(principal, out var key))
        {
            cachedKey = null;
            accepted = null;
            return Rejected();
        }

        if (cachedKey != key)
        {
            var context = accessor.HttpContext
                ?? throw new InvalidOperationException("The claims transformation ran outside a request.");
            var actor = await users.FindActorAsync(key.UserId, context.RequestAborted);
            accepted = actor is not null && string.Equals(key.Role, actor.Role.ToString(), StringComparison.Ordinal) ? actor : null;
            cachedKey = key;
        }

        return accepted is not null ? principal : Rejected();
    }

    private static bool TryReadKey(ClaimsPrincipal principal, out (Guid UserId, string Role) key)
    {
        key = default;
        var subjects = principal.Claims.Where(c => c.Type == RequestLogMiddleware.SubjectClaim).Take(2).ToList();
        var roles = principal.Claims.Where(c => c.Type == RoleClaim).Take(2).ToList();
        if (subjects.Count != 1 || roles.Count != 1 || !Guid.TryParseExact(subjects[0].Value, "D", out var userId))
        {
            return false;
        }

        key = (userId, roles[0].Value);
        return true;
    }

    private static ClaimsPrincipal Rejected() => new(new ClaimsIdentity());
}
