using ProtectYou.Domain.Audit;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// The simulated bank rejected a payment (LLD-3.2 P3, INV-31; LLD-2.10 <c>PaymentFailed</c>): no claim status change;
/// the payment's amount and excess are freed by derivation. Summary: <c>paymentNumber</c>, <c>paymentStatus</c> and
/// the <c>failureReason</c> code <c>SimulatedRejection</c>; no reason; link: the payment; no letter.
/// </summary>
public sealed record PaymentFailed : ClaimDomainEvent
{
    /// <summary>Creates the event.</summary>
    /// <param name="summary">The built audit summary.</param>
    /// <param name="link">The link to the failed payment.</param>
    /// <exception cref="ArgumentNullException"><paramref name="summary"/> or <paramref name="link"/> is null.</exception>
    public PaymentFailed(AuditSummary summary, LinkedEntity link)
        : base(null, null, null, summary, link ?? throw new ArgumentNullException(nameof(link)))
    {
    }

    /// <inheritdoc />
    public override AuditEventType Type => AuditEventType.PaymentFailed;
}
