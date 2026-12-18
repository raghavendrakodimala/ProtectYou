using ProtectYou.Domain.Audit;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// An approved claim was moved back to assessment (LLD-3.1 T5, INV-11; LLD-2.10 <c>BackToAssessment</c>):
/// <c>Approved</c> → <c>InAssessment</c>. Summary: the <c>status</c> change; reason: the reason entered; link: the
/// claim; no letter (S23).
/// </summary>
public sealed record MovedBackToAssessment : ClaimDomainEvent
{
    /// <summary>Creates the event.</summary>
    /// <param name="statusBefore">The status before (<c>Approved</c>).</param>
    /// <param name="statusAfter">The status after (<c>InAssessment</c>).</param>
    /// <param name="reason">The validated reason (INV-36).</param>
    /// <param name="summary">The built audit summary.</param>
    /// <param name="link">The link to the claim.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reason"/>, <paramref name="summary"/> or
    /// <paramref name="link"/> is null.</exception>
    public MovedBackToAssessment(ClaimStatus statusBefore, ClaimStatus statusAfter, string reason, AuditSummary summary, LinkedEntity link)
        : base(
            statusBefore,
            statusAfter,
            reason ?? throw new ArgumentNullException(nameof(reason)),
            summary,
            link ?? throw new ArgumentNullException(nameof(link)))
    {
    }

    /// <inheritdoc />
    public override AuditEventType Type => AuditEventType.BackToAssessment;
}
