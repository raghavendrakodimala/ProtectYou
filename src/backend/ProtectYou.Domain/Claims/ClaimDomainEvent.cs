using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Communications;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// The fact a successful versioned <see cref="Claim"/> command returns (LLD-2.2, LLD-2.10, ADR-0004): the audit event
/// type, the status before and after, the free-text reason (when the command takes one), the non-personal
/// <see cref="AuditSummary"/> built in the Domain with <see cref="AuditSummaryBuilder"/> from the command's
/// <see cref="CommandContext"/>, the linked entity, and, for the events that need them, the letter facts and the
/// duplicate original. Application's <c>AuditEventFactory</c> copies these into one <c>AuditEvent</c> unchanged.
/// Immutable (LLD-H54 P5: abstract record with sealed record subtypes); its equality is never relied on (R8-7, it
/// carries an <see cref="AuditSummary"/>).
/// </summary>
public abstract record ClaimDomainEvent
{
    /// <summary>Creates the members every claim event shares.</summary>
    /// <param name="statusBefore">The claim status before the command, or null when the event records none.</param>
    /// <param name="statusAfter">The claim status after the command, or null when the event records none.</param>
    /// <param name="reason">The reason the actor entered, or null when the command takes none (LLD-2.10).</param>
    /// <param name="summary">The built audit summary (the empty summary when the event has no token).</param>
    /// <param name="link">The entity the audit event links to (LLD-2.10 Link column).</param>
    /// <param name="letter">The facts of the letter the event raises, or null.</param>
    /// <param name="duplicateOriginal">The original of a Duplicate close, or null.</param>
    /// <exception cref="ArgumentNullException"><paramref name="summary"/> is null.</exception>
    protected ClaimDomainEvent(
        ClaimStatus? statusBefore,
        ClaimStatus? statusAfter,
        string? reason,
        AuditSummary summary,
        LinkedEntity? link,
        LetterFacts? letter = null,
        DuplicateCandidate? duplicateOriginal = null)
    {
        ArgumentNullException.ThrowIfNull(summary);
        StatusBefore = statusBefore;
        StatusAfter = statusAfter;
        Reason = reason;
        Summary = summary;
        Link = link;
        Letter = letter;
        DuplicateOriginal = duplicateOriginal;
    }

    /// <summary>The audit event type this event is written as (LLD-2.10).</summary>
    public abstract AuditEventType Type { get; }

    /// <summary>The claim status before the command, or null.</summary>
    public ClaimStatus? StatusBefore { get; }

    /// <summary>The claim status after the command, or null.</summary>
    public ClaimStatus? StatusAfter { get; }

    /// <summary>The reason the actor entered, or null.</summary>
    public string? Reason { get; }

    /// <summary>The non-personal audit summary (INV-41).</summary>
    public AuditSummary Summary { get; }

    /// <summary>The entity the audit event links to.</summary>
    public LinkedEntity? Link { get; }

    /// <summary>The facts of the letter the event raises, or null.</summary>
    public LetterFacts? Letter { get; }

    /// <summary>The original of a Duplicate close, or null.</summary>
    public DuplicateCandidate? DuplicateOriginal { get; }

    /// <summary>
    /// The id the command allocated for its audit event, <c>Guid.CreateVersion7(ctx.Now)</c> (LD-04; LLD-2.2 "Audit
    /// event id of a claim command"). Every row the command created for this event carries the same id;
    /// <c>AuditEventFactory</c> uses it as the <c>AuditEvent</c> Id. Set with an object initializer at every raise
    /// site; <c>required</c> lets the compiler find a site that misses it.
    /// </summary>
    public required Guid AuditEventId { get; init; }
}
