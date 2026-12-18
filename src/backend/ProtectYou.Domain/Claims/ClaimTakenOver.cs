using ProtectYou.Domain.Audit;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// An open claim assigned to someone else was taken over (LLD-3.1 T11, INV-19; LLD-2.10 <c>TakenOver</c>; SQ-07): the
/// actor became the assignee; status, follow-up date, reserves and payments are unchanged. Summary: the
/// <c>assignee</c> change (former → new). Reason: the reason entered. Link: the claim.
/// </summary>
public sealed record ClaimTakenOver : ClaimDomainEvent
{
    /// <summary>Creates the event.</summary>
    /// <param name="reason">The reason entered.</param>
    /// <param name="summary">The built audit summary.</param>
    /// <param name="link">The link to the claim.</param>
    /// <exception cref="ArgumentNullException"><paramref name="summary"/> or <paramref name="link"/> is null.</exception>
    public ClaimTakenOver(string reason, AuditSummary summary, LinkedEntity link)
        : base(null, null, reason, summary, link ?? throw new ArgumentNullException(nameof(link)))
    {
    }

    /// <inheritdoc />
    public override AuditEventType Type => AuditEventType.TakenOver;
}
