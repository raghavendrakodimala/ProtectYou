using Microsoft.EntityFrameworkCore;
using ProtectYou.Application.Identity;
using ProtectYou.Domain.Identity;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Persistence;

namespace ProtectYou.Infrastructure.Identity;

/// <summary>
/// <see cref="IUserDirectory"/> over <c>identity.users</c> on the request's <see cref="WorkbenchDbContext"/> (design.md
/// Security "Authentication", "T3.05 blocker ruling" 3 and 4, R1-5). Scoped. Every lookup is non-tracking (projections
/// and <c>AsNoTracking</c>), so the SEC-10 check adds nothing to the unit of work CP-7 later saves.
/// </summary>
/// <param name="context">The request's context.</param>
public sealed class EfUserDirectory(WorkbenchDbContext context) : IUserDirectory
{
    /// <inheritdoc />
    public Task<User?> FindByUsernameAsync(string username, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(username);

        // Mapping rule M-1: lower(username) on both sides, which the expression index ux_users_username serves.
        var lowered = username.ToLowerInvariant();
        return context.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Username.ToLower() == lowered, ct);
    }

    /// <inheritdoc />
    public Task<CurrentUser?> FindUserAsync(Guid userId, CancellationToken ct) =>
        context.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new CurrentUser(u.Id, u.Username, u.DisplayName, u.Role))
            .SingleOrDefaultAsync(ct);

    /// <inheritdoc />
    public Task<Actor?> FindActorAsync(Guid userId, CancellationToken ct) =>
        context.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new Actor(u.Id, u.DisplayName, u.Role))
            .SingleOrDefaultAsync(ct);
}
