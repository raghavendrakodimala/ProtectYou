using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Communications;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// A payment was sent and confirmed by the simulated bank (LLD-3.2 P2, INV-29, INV-31; LLD-2.10 <c>PaymentSent</c>):
/// no claim status change. Summary: <c>paymentNumber</c>, <c>paymentStatus</c>, <c>reference</c> and the <c>net</c>
/// amount; no reason; link: the payment; letter: the T2.13 <see cref="PaymentConfirmedLetterFacts"/> for a claimant or
/// repairer payee, none for a vendor (TA-H05, AC-49.7).
/// </summary>
public sealed record PaymentSent : ClaimDomainEvent
{
    /// <summary>Creates the event.</summary>
    /// <param name="summary">The built audit summary.</param>
    /// <param name="link">The link to the sent payment.</param>
    /// <param name="letter">The facts of the payment advice, or null for a vendor payee.</param>
    /// <exception cref="ArgumentNullException"><paramref name="summary"/> or <paramref name="link"/> is null.</exception>
    public PaymentSent(AuditSummary summary, LinkedEntity link, PaymentConfirmedLetterFacts? letter)
        : base(null, null, null, summary, link ?? throw new ArgumentNullException(nameof(link)), letter)
    {
    }

    /// <inheritdoc />
    public override AuditEventType Type => AuditEventType.PaymentSent;
}
