using ProtectYou.Application.Common;

namespace ProtectYou.Application.Identity;

/// <summary>
/// Use case E02 current user (FR-01, FR-02; design.md "T3.05 blocker ruling" 5): the stored record of the request's
/// accepted actor.
/// </summary>
/// <param name="actor">The request's accepted actor.</param>
/// <param name="users">The staff users.</param>
public sealed class GetCurrentUser(ICurrentActor actor, IUserDirectory users)
{
    /// <summary>Reads the current user.</summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The record, or null when the user was removed after the request's SEC-10 check.</returns>
    public Task<CurrentUser?> ExecuteAsync(CancellationToken ct) => users.FindUserAsync(actor.Actor.UserId, ct);
}
