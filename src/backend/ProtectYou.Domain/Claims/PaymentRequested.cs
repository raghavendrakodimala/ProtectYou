using ProtectYou.Domain.Audit;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// A payment was requested (LLD-3.2 P1, INV-26…INV-30; LLD-2.10 <c>PaymentRequested</c>): no claim status change.
/// Summary: <c>paymentNumber</c>, <c>costType</c>, <c>payeeType</c>, the <c>gross</c>, <c>excess</c> and <c>net</c>
/// amounts and, for a retry, <c>retryOfNumber</c>; no reason; link: the payment.
/// </summary>
public sealed record PaymentRequested : ClaimDomainEvent
{
    /// <summary>Creates the event.</summary>
    /// <param name="summary">The built audit summary.</param>
    /// <param name="link">The link to the new payment.</param>
    /// <exception cref="ArgumentNullException"><paramref name="summary"/> or <paramref name="link"/> is null.</exception>
    public PaymentRequested(AuditSummary summary, LinkedEntity link)
        : base(null, null, null, summary, link ?? throw new ArgumentNullException(nameof(link)))
    {
    }

    /// <inheritdoc />
    public override AuditEventType Type => AuditEventType.PaymentRequested;
}
