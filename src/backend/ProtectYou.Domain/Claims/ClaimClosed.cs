using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Communications;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// A claim was closed (LLD-3.1 T6–T9, INV-12…INV-17; LLD-2.10 <c>Closed</c>; SQ-05). Summary: the <c>status</c>
/// change, the <c>outcome</c> fact, the <c>declineReason</c> code (Declined), the <c>originalClaimNumber</c>
/// (Duplicate), each release as <c>release.&lt;n&gt;.amount</c> (positive amount released, R7.5-1),
/// <c>release.&lt;n&gt;.costType</c> and <c>release.&lt;n&gt;.movementId</c>, the cleared <c>followUpDate</c> (when
/// one was set) and the <c>assignee</c> (when the close set it). Reason: the customer explanation (Declined) or the
/// closure text (Withdrawn, Duplicate); none for Settled. Link: the claim. Letter: the T2.13
/// <see cref="DeclinedLetterFacts"/> for Declined (TA-H05), none otherwise. Duplicate original: the original of a
/// Duplicate close, for its <c>DuplicateRecorded</c> entry.
/// </summary>
public sealed record ClaimClosed : ClaimDomainEvent
{
    /// <summary>Creates the event.</summary>
    /// <param name="statusBefore">The status before the close.</param>
    /// <param name="statusAfter">The status after (<c>Closed</c>).</param>
    /// <param name="reason">The customer explanation or closure text, or null for Settled.</param>
    /// <param name="summary">The built audit summary.</param>
    /// <param name="link">The link to the claim.</param>
    /// <param name="letter">The facts of the Declined letter, or null for another outcome.</param>
    /// <param name="duplicateOriginal">The original of a Duplicate close, or null for another outcome.</param>
    /// <exception cref="ArgumentNullException"><paramref name="summary"/> or <paramref name="link"/> is null.</exception>
    public ClaimClosed(
        ClaimStatus statusBefore,
        ClaimStatus statusAfter,
        string? reason,
        AuditSummary summary,
        LinkedEntity link,
        DeclinedLetterFacts? letter,
        DuplicateCandidate? duplicateOriginal)
        : base(
            statusBefore,
            statusAfter,
            reason,
            summary,
            link ?? throw new ArgumentNullException(nameof(link)),
            letter,
            duplicateOriginal)
    {
    }

    /// <inheritdoc />
    public override AuditEventType Type => AuditEventType.Closed;
}
