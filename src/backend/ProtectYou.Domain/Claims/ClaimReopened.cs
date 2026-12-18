using ProtectYou.Domain.Audit;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// A closed claim was reopened (LLD-3.1 T10, INV-18; LLD-2.10 <c>Reopened</c>; SQ-06): <c>Closed</c> →
/// <c>InAssessment</c>, the actor became the assignee, the reopen count went up by one and the closure was cleared.
/// Summary: the <c>status</c> change, the <c>previousOutcome</c> fact, the new <c>reopenCount</c> fact and the
/// <c>assignee</c> change. Reason: the reason entered. Link: the claim.
/// </summary>
public sealed record ClaimReopened : ClaimDomainEvent
{
    /// <summary>Creates the event.</summary>
    /// <param name="statusBefore">The status before (<c>Closed</c>).</param>
    /// <param name="statusAfter">The status after (<c>InAssessment</c>).</param>
    /// <param name="reason">The reason entered.</param>
    /// <param name="summary">The built audit summary.</param>
    /// <param name="link">The link to the claim.</param>
    /// <exception cref="ArgumentNullException"><paramref name="summary"/> or <paramref name="link"/> is null.</exception>
    public ClaimReopened(ClaimStatus statusBefore, ClaimStatus statusAfter, string reason, AuditSummary summary, LinkedEntity link)
        : base(statusBefore, statusAfter, reason, summary, link ?? throw new ArgumentNullException(nameof(link)))
    {
    }

    /// <inheritdoc />
    public override AuditEventType Type => AuditEventType.Reopened;
}
