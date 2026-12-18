using ProtectYou.Domain.Claims;

namespace ProtectYou.Application.Common;

/// <summary>
/// Port to the simulated bank's payment references (FR-64, DOM-70; "Port signatures of T3.08", B-4). Implemented in
/// Infrastructure by <c>BankTransferSimulator</c>.
/// </summary>
public interface IPaymentReferenceGenerator
{
    /// <summary>
    /// The reference of a payment's transfer, <c>SIM-{claimNumber}-{paymentNumber}</c> (for example
    /// <c>SIM-UK-MOT-000123-3</c>): unique by construction and deterministic.
    /// </summary>
    /// <param name="claimNumber">The claim number.</param>
    /// <param name="paymentNumber">The per-claim payment number (from 1).</param>
    /// <returns>The reference.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="claimNumber"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="paymentNumber"/> is below 1.</exception>
    string NextReference(ClaimNumber claimNumber, int paymentNumber);
}
