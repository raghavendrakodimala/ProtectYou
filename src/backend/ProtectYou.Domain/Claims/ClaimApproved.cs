using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Communications;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// A claim was approved (LLD-3.1 T4, INV-09, INV-10; LLD-2.10 <c>Approved</c>; SQ-02): <c>InAssessment</c> →
/// <c>Approved</c>. Summary: the <c>status</c> change and the <c>coverageAlert</c> fact (<c>true</c>/<c>false</c>,
/// R3-5); reason: the coverage override reason, present only while the alert is active; link: the claim; letter: the
/// T2.13 <see cref="ApprovedLetterFacts"/> (TA-H05).
/// </summary>
public sealed record ClaimApproved : ClaimDomainEvent
{
    /// <summary>Creates the event.</summary>
    /// <param name="statusBefore">The status before (<c>InAssessment</c>).</param>
    /// <param name="statusAfter">The status after (<c>Approved</c>).</param>
    /// <param name="overrideReason">The validated coverage override reason, or null when no alert was active.</param>
    /// <param name="summary">The built audit summary.</param>
    /// <param name="link">The link to the claim.</param>
    /// <param name="letter">The facts of the Approved letter.</param>
    /// <exception cref="ArgumentNullException"><paramref name="summary"/>, <paramref name="link"/> or
    /// <paramref name="letter"/> is null.</exception>
    public ClaimApproved(
        ClaimStatus statusBefore,
        ClaimStatus statusAfter,
        string? overrideReason,
        AuditSummary summary,
        LinkedEntity link,
        ApprovedLetterFacts letter)
        : base(
            statusBefore,
            statusAfter,
            overrideReason,
            summary,
            link ?? throw new ArgumentNullException(nameof(link)),
            letter ?? throw new ArgumentNullException(nameof(letter)))
    {
    }

    /// <inheritdoc />
    public override AuditEventType Type => AuditEventType.Approved;
}
