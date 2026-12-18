using ProtectYou.Domain.Audit;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// Information was asked for (LLD-3.1 T2, INV-07; LLD-2.10 <c>InformationRequested</c>): <c>InAssessment</c> →
/// <c>AwaitingInformation</c> with a follow-up date. Summary: the <c>status</c> and <c>followUpDate</c> changes;
/// reason: the request reason; link: the claim.
/// </summary>
public sealed record InformationRequested : ClaimDomainEvent
{
    /// <summary>Creates the event.</summary>
    /// <param name="statusBefore">The status before (<c>InAssessment</c>).</param>
    /// <param name="statusAfter">The status after (<c>AwaitingInformation</c>).</param>
    /// <param name="reason">The validated reason (INV-36).</param>
    /// <param name="summary">The built audit summary.</param>
    /// <param name="link">The link to the claim.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reason"/>, <paramref name="summary"/> or
    /// <paramref name="link"/> is null.</exception>
    public InformationRequested(ClaimStatus statusBefore, ClaimStatus statusAfter, string reason, AuditSummary summary, LinkedEntity link)
        : base(
            statusBefore,
            statusAfter,
            reason ?? throw new ArgumentNullException(nameof(reason)),
            summary,
            link ?? throw new ArgumentNullException(nameof(link)))
    {
    }

    /// <inheritdoc />
    public override AuditEventType Type => AuditEventType.InformationRequested;
}
