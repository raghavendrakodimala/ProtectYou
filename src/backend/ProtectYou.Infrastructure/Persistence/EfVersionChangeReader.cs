using Microsoft.EntityFrameworkCore;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Audit;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Infrastructure.Persistence;

/// <summary>Reads the audit event of a claim version with its actor (CP-5, CP-8; LD-03), untracked.</summary>
public sealed class EfVersionChangeReader(WorkbenchDbContext context) : IVersionChangeReader
{
    /// <inheritdoc />
    public async Task<VersionChange> GetAsync(Guid claimId, int claimVersion, CancellationToken ct)
    {
        var row = await (
            from e in context.Set<AuditEvent>().AsNoTracking()
            join u in context.Users.AsNoTracking() on e.ActorId equals u.Id
            where e.ClaimId == claimId && e.ClaimVersion == claimVersion
            select new { e.OccurredAt, e.Type, e.Link, Actor = new Actor(u.Id, u.DisplayName, u.Role) })
            .SingleOrDefaultAsync(ct)
            ?? throw new InvalidOperationException("No audit event has the requested claim version.");
        return new VersionChange(row.Actor, row.OccurredAt, row.Type, row.Link);
    }
}
