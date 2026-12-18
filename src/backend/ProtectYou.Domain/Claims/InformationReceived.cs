using ProtectYou.Domain.Audit;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// Information was recorded as received (LLD-3.1 T3, INV-08; LLD-2.10 <c>InformationReceived</c>):
/// <c>AwaitingInformation</c> → <c>InAssessment</c>, the follow-up date kept. Summary: the <c>status</c> change; no
/// reason; link: the claim.
/// </summary>
public sealed record InformationReceived : ClaimDomainEvent
{
    /// <summary>Creates the event.</summary>
    /// <param name="statusBefore">The status before (<c>AwaitingInformation</c>).</param>
    /// <param name="statusAfter">The status after (<c>InAssessment</c>).</param>
    /// <param name="summary">The built audit summary.</param>
    /// <param name="link">The link to the claim.</param>
    /// <exception cref="ArgumentNullException"><paramref name="summary"/> or <paramref name="link"/> is null.</exception>
    public InformationReceived(ClaimStatus statusBefore, ClaimStatus statusAfter, AuditSummary summary, LinkedEntity link)
        : base(statusBefore, statusAfter, null, summary, link ?? throw new ArgumentNullException(nameof(link)))
    {
    }

    /// <inheritdoc />
    public override AuditEventType Type => AuditEventType.InformationReceived;
}
