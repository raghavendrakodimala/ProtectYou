using System.Collections.Frozen;

namespace ProtectYou.Domain.Audit;

/// <summary>
/// An audit record of a change to a claim (LLD-2.3, LLD-2.10, ADR-0004); append-only. Persistence shape
/// (T1.01, LD-15). Code creates a row only through <see cref="Create"/> (LLD-2.3 "Creating persisted reference and
/// audit rows from code"); EF Core materializes through the private constructor.
/// </summary>
public sealed class AuditEvent
{
    /// <summary>
    /// The event types that do not bump the claim version, so their <see cref="ClaimVersion"/> is null (LD-03, LLD-2.10
    /// "Bumps version"). Every other type carries the version after the change.
    /// </summary>
    private static readonly FrozenSet<AuditEventType> NonBumpingTypes = new[]
    {
        AuditEventType.DuplicateRecorded,
        AuditEventType.FileNoteAdded,
        AuditEventType.RepairerMessageSent,
        AuditEventType.RepairerReplyLogged,
        AuditEventType.DocumentAttached,
        AuditEventType.NotificationFailed,
        AuditEventType.ClaimantEmailSent,
    }.ToFrozenSet();

    /// <summary>For EF Core materialization only (LD-15).</summary>
    private AuditEvent()
    {
    }

    /// <summary>
    /// Creates an audit row (LLD-2.3 "Creating persisted reference and audit rows from code", T3.08 B-1). Callers:
    /// Application's <c>AuditEventFactory</c> and <c>LetterWriter</c>. Every breach is a programming error and throws.
    /// </summary>
    /// <param name="id">The event id (the command's pre-allocated id for a claim event, LD-04).</param>
    /// <param name="claimId">The claim the event belongs to.</param>
    /// <param name="type">The event type.</param>
    /// <param name="actorId">The acting staff member; null exactly for <see cref="AuditEventType.NotificationFailed"/> (LD-14).</param>
    /// <param name="occurredAt">When the event occurred, with a zero (UTC) offset.</param>
    /// <param name="claimVersion">The claim version after the change; null exactly for the non-bumping types (LD-03).</param>
    /// <param name="summary">The non-personal summary.</param>
    /// <param name="reason">The free-text reason, or null.</param>
    /// <param name="link">The linked entity; null exactly for <see cref="AuditEventType.NotificationFailed"/>.</param>
    /// <param name="relatedEventId">
    /// The primary event of the same command; set exactly for <see cref="AuditEventType.NotificationFailed"/> and
    /// <see cref="AuditEventType.DuplicateRecorded"/> (LD-14, LD-16).
    /// </param>
    /// <returns>The new, untracked row.</returns>
    /// <exception cref="ArgumentException">An empty id, a non-UTC offset, a breached presence rule or a white-space reason.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An undefined type, or a version below 1.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="summary"/> is null.</exception>
    public static AuditEvent Create(
        Guid id,
        Guid claimId,
        AuditEventType type,
        Guid? actorId,
        DateTimeOffset occurredAt,
        int? claimVersion,
        AuditSummary summary,
        string? reason,
        LinkedEntity? link,
        Guid? relatedEventId)
    {
        RequireId(id, nameof(id));
        RequireId(claimId, nameof(claimId));
        if (!Enum.IsDefined(type))
        {
            throw new ArgumentOutOfRangeException(nameof(type), type, "The audit event type is not defined.");
        }

        ArgumentNullException.ThrowIfNull(summary);

        var isNotificationFailed = type == AuditEventType.NotificationFailed;

        // Actor (LD-14): null exactly for NotificationFailed, never Guid.Empty.
        if (actorId is null != isNotificationFailed)
        {
            throw new ArgumentException("The actor is null exactly for NotificationFailed.", nameof(actorId));
        }

        if (actorId is { } actor)
        {
            RequireId(actor, nameof(actorId));
        }

        // Version (LD-03): null exactly for the non-bumping types, otherwise at least 1.
        if (claimVersion is null != NonBumpingTypes.Contains(type))
        {
            throw new ArgumentException("The claim version is null exactly for the event types that do not bump it.", nameof(claimVersion));
        }

        if (claimVersion is { } version)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(version, 1, nameof(claimVersion));
        }

        if (occurredAt.Offset != TimeSpan.Zero)
        {
            throw new ArgumentException("The instant must have a zero (UTC) offset.", nameof(occurredAt));
        }

        // Links (LLD-2.10 Link column, LD-16).
        if (link is null != isNotificationFailed)
        {
            throw new ArgumentException("The link is null exactly for NotificationFailed.", nameof(link));
        }

        var needsRelated = isNotificationFailed || type == AuditEventType.DuplicateRecorded;
        if (relatedEventId is null == needsRelated)
        {
            throw new ArgumentException("The related event is set exactly for NotificationFailed and DuplicateRecorded.", nameof(relatedEventId));
        }

        if (relatedEventId is { } related)
        {
            RequireId(related, nameof(relatedEventId));
        }

        if (reason is not null && string.IsNullOrWhiteSpace(reason))
        {
            throw new ArgumentException("A reason is null or text, never empty or white space.", nameof(reason));
        }

        return new AuditEvent
        {
            Id = id,
            ClaimId = claimId,
            Type = type,
            ActorId = actorId,
            OccurredAt = occurredAt,
            ClaimVersion = claimVersion,
            Summary = summary,
            Reason = reason,
            Link = link,
            RelatedEventId = relatedEventId,
        };
    }

    /// <summary>Identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>The claim the event belongs to.</summary>
    public Guid ClaimId { get; private set; }

    /// <summary>Event type.</summary>
    public AuditEventType Type { get; private set; }

    /// <summary>The acting staff member; <see langword="null"/> only for <see cref="AuditEventType.NotificationFailed"/> (LD-14).</summary>
    public Guid? ActorId { get; private set; }

    /// <summary>When the event occurred.</summary>
    public DateTimeOffset OccurredAt { get; private set; }

    /// <summary>Claim version after the change, for events that bump it (LD-03); otherwise <see langword="null"/>.</summary>
    public int? ClaimVersion { get; private set; }

    /// <summary>Non-personal summary.</summary>
    public AuditSummary Summary { get; private set; } = null!;

    /// <summary>Free-text reason, if any (LD-12).</summary>
    public string? Reason { get; private set; }

    /// <summary>The linked entity, if any.</summary>
    public LinkedEntity? Link { get; private set; }

    /// <summary>The primary event of the same command, for linked events (LD-14, LD-16).</summary>
    public Guid? RelatedEventId { get; private set; }

    private static void RequireId(Guid value, string paramName)
    {
        if (value == Guid.Empty)
        {
            throw new ArgumentException("The id must not be empty.", paramName);
        }
    }
}
