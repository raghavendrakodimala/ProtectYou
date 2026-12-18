using ProtectYou.Domain.Audit;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// A claim was picked up (LLD-3.1 T1, INV-06; LLD-2.10 <c>PickedUp</c>): <c>Lodged</c> → <c>InAssessment</c>, the actor
/// became the assignee. Summary: the <c>status</c> and <c>assignee</c> changes; no reason; link: the claim.
/// </summary>
public sealed record ClaimPickedUp : ClaimDomainEvent
{
    /// <summary>Creates the event.</summary>
    /// <param name="statusBefore">The status before (<c>Lodged</c>).</param>
    /// <param name="statusAfter">The status after (<c>InAssessment</c>).</param>
    /// <param name="summary">The built audit summary.</param>
    /// <param name="link">The link to the claim.</param>
    /// <exception cref="ArgumentNullException"><paramref name="summary"/> or <paramref name="link"/> is null.</exception>
    public ClaimPickedUp(ClaimStatus statusBefore, ClaimStatus statusAfter, AuditSummary summary, LinkedEntity link)
        : base(statusBefore, statusAfter, null, summary, link ?? throw new ArgumentNullException(nameof(link)))
    {
    }

    /// <inheritdoc />
    public override AuditEventType Type => AuditEventType.PickedUp;
}
