using ProtectYou.Domain.Audit;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Common;

/// <summary>Reads who changed a claim to a version, and when (CP-5, CP-8; LD-03). Implemented in Infrastructure.</summary>
public interface IVersionChangeReader
{
    /// <summary>Reads the audit event with <c>claim_version = claimVersion</c>.</summary>
    /// <exception cref="InvalidOperationException">No audit event has that version.</exception>
    Task<VersionChange> GetAsync(Guid claimId, int claimVersion, CancellationToken ct);
}

/// <summary>The change that produced a claim version.</summary>
/// <param name="ChangedBy">The actor.</param>
/// <param name="OccurredAt">When.</param>
/// <param name="EventType">The audit event type.</param>
/// <param name="Link">The linked entity, or null.</param>
public sealed record VersionChange(Actor ChangedBy, DateTimeOffset OccurredAt, AuditEventType EventType, LinkedEntity? Link);
