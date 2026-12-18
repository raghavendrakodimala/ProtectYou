using System.Globalization;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;

namespace ProtectYou.Infrastructure.Payments;

/// <summary>
/// The simulated bank transfer's reference (FR-64, DOM-70, DOM-72; "Port signatures of T3.08", B-4):
/// <c>SIM-{claimNumber}-{paymentNumber}</c>, for example <c>SIM-UK-MOT-000123-3</c>. Stateless singleton: no clock,
/// no counter, no randomness and no schema. Unique by construction: claim numbers are unique (<c>ux_claims_number</c>),
/// payment numbers are unique within a claim (<c>ux_payments_number</c>, LD-02), and a payment is confirmed only once.
/// The result has no white space, so it is a valid audit code (<c>reference</c>).
/// </summary>
public sealed class BankTransferSimulator : IPaymentReferenceGenerator
{
    /// <summary>The prefix every simulated reference starts with (FR-64, AC-38.2).</summary>
    public const string Prefix = "SIM-";

    /// <inheritdoc />
    public string NextReference(ClaimNumber claimNumber, int paymentNumber)
    {
        ArgumentNullException.ThrowIfNull(claimNumber);
        ArgumentOutOfRangeException.ThrowIfLessThan(paymentNumber, 1);

        return string.Create(CultureInfo.InvariantCulture, $"{Prefix}{claimNumber.Value}-{paymentNumber}");
    }
}
