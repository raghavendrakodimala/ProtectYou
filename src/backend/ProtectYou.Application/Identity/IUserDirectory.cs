using ProtectYou.Domain.Identity;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Identity;

/// <summary>
/// Port to the staff users (design.md Security "Authentication", "T3.05 blocker ruling" 4; CP-6, A2-T2.04, R3-2).
/// Implemented in Infrastructure by <c>EfUserDirectory</c>; every lookup is non-tracking, so it adds nothing to the
/// request's unit of work.
/// </summary>
public interface IUserDirectory
{
    /// <summary>
    /// Finds a user by sign-in name, case-insensitively (Mapping rule M-1: <c>lower(username)</c>, index
    /// <c>ux_users_username</c>), untracked.
    /// </summary>
    /// <param name="username">The submitted sign-in name; not null.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The user, or null when the name is unknown.</returns>
    Task<User?> FindByUsernameAsync(string username, CancellationToken ct);

    /// <summary>Reads the current-user record of a user id (E02), as a projection.</summary>
    /// <param name="userId">The user id.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The record, or null when the id is unknown.</returns>
    Task<CurrentUser?> FindUserAsync(Guid userId, CancellationToken ct);

    /// <summary>
    /// Reads the <see cref="Actor"/> of a user id, as a projection (SEC-10 check; CP-6 assignee). Never throws for an
    /// unknown id (R3-2).
    /// </summary>
    /// <param name="userId">The user id.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The actor, or null when the id is unknown.</returns>
    Task<Actor?> FindActorAsync(Guid userId, CancellationToken ct);
}

/// <summary>
/// The Application read record of the signed-in user (E01, E02; mapped field for field to <c>UserDto</c>).
/// </summary>
/// <param name="Id">The user id.</param>
/// <param name="Username">The stored sign-in name.</param>
/// <param name="DisplayName">The display name.</param>
/// <param name="Role">The role.</param>
public sealed record CurrentUser(Guid Id, string Username, string DisplayName, Role Role);
