using ProtectYou.Domain.Policy;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// The coverage alert rule (LLD-2.2 <c>CoveragePolicy</c>, INV-10; DOM-18, DOM-22, FR-27, FR-46; AC-31.1…31.4): the
/// date of loss is before inception, after expiry, or on or after the cancellation date. The same rule as flag (e)
/// <c>CoverageAlert</c> (LLD-2.8). The alert never blocks a command by itself; only approval asks for an override
/// reason while it is active (AC-31.5). A stateless domain service (H54-2: no mutable static state).
/// </summary>
public static class CoveragePolicy
{
    /// <summary>
    /// Whether the coverage alert is active for <paramref name="dateOfLoss"/> under <paramref name="terms"/>. The
    /// expiry date is the last day of cover (a loss on it is covered); a loss on the cancellation date is not.
    /// </summary>
    /// <param name="terms">The claim's policy terms.</param>
    /// <param name="dateOfLoss">The claim's date of loss.</param>
    /// <returns>True when the date of loss lies outside the cover.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="terms"/> is null.</exception>
    public static bool IsAlertActive(PolicyTerms terms, DateOnly dateOfLoss)
    {
        ArgumentNullException.ThrowIfNull(terms);

        return dateOfLoss < terms.InceptionDate
            || dateOfLoss > terms.ExpiryDate
            || (terms.CancellationDate is { } cancellation && dateOfLoss >= cancellation);
    }
}
