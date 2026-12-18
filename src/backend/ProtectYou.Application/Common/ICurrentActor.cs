using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Common;

/// <summary>
/// Port to the signed-in staff member of the current request (HLD-6.1, ADR-0002; design.md Security "Authentication"
/// "Actor" and "T3.05 blocker ruling" 3 and 4; FR-03, DOM-40). Filled only from the authenticated principal, after the
/// SEC-10 check that the token's user still exists with the same role; no request field can name an actor.
/// </summary>
public interface ICurrentActor
{
    /// <summary>
    /// The accepted actor of this request: user id and role from the token (matching the directory), display name from
    /// the directory.
    /// </summary>
    /// <exception cref="InvalidOperationException">No actor was accepted in this request (anonymous endpoints never read it).</exception>
    Actor Actor { get; }
}
