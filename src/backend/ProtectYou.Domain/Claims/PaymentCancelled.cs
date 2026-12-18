using ProtectYou.Domain.Audit;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// A payment was cancelled (LLD-3.2 P4, INV-31; LLD-2.10 <c>PaymentCancelled</c>): no claim status change; the
/// payment's amount and excess are freed by derivation. Summary: <c>paymentNumber</c> and <c>paymentStatus</c>;
/// reason: the cancel reason entered; link: the payment; no letter.
/// </summary>
public sealed record PaymentCancelled : ClaimDomainEvent
{
    /// <summary>Creates the event.</summary>
    /// <param name="reason">The validated cancel reason (INV-36).</param>
    /// <param name="summary">The built audit summary.</param>
    /// <param name="link">The link to the cancelled payment.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reason"/>, <paramref name="summary"/> or
    /// <paramref name="link"/> is null.</exception>
    public PaymentCancelled(string reason, AuditSummary summary, LinkedEntity link)
        : base(
            null,
            null,
            reason ?? throw new ArgumentNullException(nameof(reason)),
            summary,
            link ?? throw new ArgumentNullException(nameof(link)))
    {
    }

    /// <inheritdoc />
    public override AuditEventType Type => AuditEventType.PaymentCancelled;
}
