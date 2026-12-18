using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// Who may receive a payment of each cost type (LLD-2.2, INV-27; DOM-82, FR-56, AC-34.6): Indemnity goes to the
/// claim's own claimant or to a repairer of the claim's market; Expense goes to a vendor of the claim's market.
/// Anything else, and a payee whose id is unknown in reference data (a null <see cref="PayeeInfo"/>, P-3), is
/// <c>PAYEE_NOT_ALLOWED</c> naming the claim's market. A stateless domain service (LLD-H54 P7).
/// </summary>
public static class PayeeRules
{
    /// <summary>Checks the payee for a payment of <paramref name="type"/>.</summary>
    /// <param name="type">The cost type of the payment.</param>
    /// <param name="payee">The payee as loaded, or null when its id is unknown in reference data (P-3).</param>
    /// <param name="claimMarket">The claim's market.</param>
    /// <param name="claimantId">The id of the claim's claimant.</param>
    /// <returns>Null when the payee is allowed; otherwise <c>PAYEE_NOT_ALLOWED</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="claimMarket"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> is not a defined cost type.</exception>
    public static DomainError? Check(CostType type, PayeeInfo? payee, MarketCode claimMarket, Guid claimantId)
    {
        ArgumentNullException.ThrowIfNull(claimMarket);

        // P-3, INV-27: an unknown payee id is refused at the payee step, before the type and market checks.
        if (payee is null)
        {
            return DomainErrors.PayeeNotAllowed(claimMarket);
        }

        var allowed = type switch
        {
            CostType.Indemnity => payee.Type switch
            {
                PayeeType.Claimant => payee.Id == claimantId,
                PayeeType.Repairer => payee.Market == claimMarket,
                _ => false,
            },
            CostType.Expense => payee.Type == PayeeType.Vendor && payee.Market == claimMarket,
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown cost type."),
        };

        return allowed ? null : DomainErrors.PayeeNotAllowed(claimMarket);
    }
}
