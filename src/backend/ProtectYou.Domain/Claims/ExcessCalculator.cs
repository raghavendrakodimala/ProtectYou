using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// Splits a gross payment amount into excess applied and net (LLD-2.2 "Derivations"; DOM-87, DOM-88): Expense takes
/// no excess; Indemnity takes min(remaining excess, gross). Because a payment takes the whole remaining excess or as
/// much as its gross allows, the remaining excess is always the full policy excess or zero once a payment is
/// requested (SME-08; requests absorbed in full are refused before this point).
/// </summary>
public static class ExcessCalculator
{
    /// <summary>Splits <paramref name="gross"/> for a payment of <paramref name="type"/>.</summary>
    /// <param name="type">The cost type of the payment.</param>
    /// <param name="gross">The gross amount, zero or more.</param>
    /// <param name="remainingExcess">The claim's remaining excess, zero or more, in the gross's currency.</param>
    /// <returns>The split: excess applied and net, in the gross's currency, both zero or more, summing to gross.</returns>
    /// <exception cref="ArgumentNullException">An amount is null.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="remainingExcess"/> is in another currency (DOM-17).</exception>
    /// <exception cref="ArgumentOutOfRangeException">An amount is negative, or the cost type is unknown.</exception>
    public static ExcessSplit Split(CostType type, Money gross, Money remainingExcess)
    {
        ArgumentNullException.ThrowIfNull(gross);
        ArgumentNullException.ThrowIfNull(remainingExcess);

        if (remainingExcess.Currency != gross.Currency)
        {
            throw new InvalidOperationException(
                $"Remaining excess in {remainingExcess.Currency} cannot be applied to a gross amount in {gross.Currency}.");
        }

        if (gross.IsNegative())
        {
            throw new ArgumentOutOfRangeException(nameof(gross), gross.Amount, "Gross must not be negative.");
        }

        if (remainingExcess.IsNegative())
        {
            throw new ArgumentOutOfRangeException(nameof(remainingExcess), remainingExcess.Amount, "Remaining excess must not be negative.");
        }

        var excessApplied = type switch
        {
            CostType.Expense => Money.Zero(gross.Currency),
            CostType.Indemnity => remainingExcess.Min(gross),
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown cost type."),
        };

        return new ExcessSplit(excessApplied, gross.Subtract(excessApplied));
    }
}
