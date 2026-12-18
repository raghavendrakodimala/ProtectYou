using ProtectYou.Domain.Audit;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// Stretch 2: a payment awaiting approval was rejected by the Claims Manager (LLD-3.2 P6, INV-44; LLD-2.10
/// <c>PaymentRejected</c>): no claim status change; the payment's amount and excess are freed by derivation. Summary:
/// <c>paymentNumber</c>, <c>paymentStatus</c>, <c>approver</c>, <c>threshold</c> and <c>amountAtDecision</c>; reason:
/// the rejection reason entered; link: the payment; no letter.
/// </summary>
public sealed record PaymentRejected : ClaimDomainEvent
{
    /// <summary>Creates the event.</summary>
    /// <param name="reason">The validated rejection reason (INV-44).</param>
    /// <param name="summary">The built audit summary.</param>
    /// <param name="link">The link to the rejected payment.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public PaymentRejected(string reason, AuditSummary summary, LinkedEntity link)
        : base(
            null,
            null,
            reason ?? throw new ArgumentNullException(nameof(reason)),
            summary,
            link ?? throw new ArgumentNullException(nameof(link)))
    {
    }

    /// <inheritdoc />
    public override AuditEventType Type => AuditEventType.PaymentRejected;
}
