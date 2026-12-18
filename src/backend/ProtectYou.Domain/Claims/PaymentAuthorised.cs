using ProtectYou.Domain.Audit;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// Stretch 2: a payment awaiting approval was approved by the Claims Manager (LLD-3.2 P5, INV-44; LLD-2.10
/// <c>PaymentAuthorised</c>): no claim status change. Summary: <c>paymentNumber</c>, <c>paymentStatus</c>,
/// <c>approver</c>, and the <c>threshold</c> in force and <c>amountAtDecision</c> amounts; no reason; link: the
/// payment; no letter.
/// </summary>
public sealed record PaymentAuthorised : ClaimDomainEvent
{
    /// <summary>Creates the event.</summary>
    /// <param name="summary">The built audit summary.</param>
    /// <param name="link">The link to the approved payment.</param>
    /// <exception cref="ArgumentNullException"><paramref name="summary"/> or <paramref name="link"/> is null.</exception>
    public PaymentAuthorised(AuditSummary summary, LinkedEntity link)
        : base(null, null, null, summary, link ?? throw new ArgumentNullException(nameof(link)))
    {
    }

    /// <inheritdoc />
    public override AuditEventType Type => AuditEventType.PaymentAuthorised;
}
