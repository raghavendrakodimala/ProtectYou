using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// The derived money position of a claim (LLD-2.2 "Derivations", INV-24, LD-22; DOM-06, DOM-68, DOM-80, DOM-88,
/// DOM-91, H51), built by <c>Claim.Financials</c>. Computed on read, never stored (HLD-9.8). A derived value
/// (LLD-H54 P3: get-only properties, one validating constructor, value equality). <see cref="Total"/> is the
/// component-wise sum of Indemnity and Expense; every amount is in the claim's one currency (DOM-80).
/// </summary>
public sealed record ClaimFinancials
{
    /// <summary>Creates the money position of a claim.</summary>
    /// <param name="indemnity">The Indemnity balance.</param>
    /// <param name="expense">The Expense balance.</param>
    /// <param name="policyExcess">The policy excess.</param>
    /// <param name="remainingExcess">Policy excess − Σ excess applied of the Requested and Confirmed Indemnity payments.</param>
    /// <param name="excessNotYetDeducted">The H51 warning: the remaining excess when it is above zero while an
    /// Indemnity payment is Requested or Confirmed, else null (LD-22). Never a flag.</param>
    /// <exception cref="ArgumentNullException">A required member is null.</exception>
    /// <exception cref="ArgumentException">The amounts are in more than one currency, or a warning is present that is
    /// not the remaining excess above zero.</exception>
    public ClaimFinancials(
        CostTypeBalance indemnity,
        CostTypeBalance expense,
        Money policyExcess,
        Money remainingExcess,
        Money? excessNotYetDeducted)
    {
        ArgumentNullException.ThrowIfNull(indemnity);
        ArgumentNullException.ThrowIfNull(expense);
        ArgumentNullException.ThrowIfNull(policyExcess);
        ArgumentNullException.ThrowIfNull(remainingExcess);

        var currency = indemnity.Reserve.Currency;
        if (expense.Reserve.Currency != currency
            || policyExcess.Currency != currency
            || remainingExcess.Currency != currency)
        {
            throw new ArgumentException(
                $"Every amount of a claim's financials must be in {currency}.",
                nameof(policyExcess));
        }

        if (excessNotYetDeducted is not null
            && (excessNotYetDeducted != remainingExcess || !excessNotYetDeducted.IsPositive()))
        {
            throw new ArgumentException(
                "The excess-not-yet-deducted warning must equal the remaining excess and be above zero.",
                nameof(excessNotYetDeducted));
        }

        Indemnity = indemnity;
        Expense = expense;
        Total = new CostTypeBalance(
            indemnity.Reserve.Add(expense.Reserve),
            indemnity.Paid.Add(expense.Paid),
            indemnity.Waiting.Add(expense.Waiting));
        PolicyExcess = policyExcess;
        RemainingExcess = remainingExcess;
        ExcessNotYetDeducted = excessNotYetDeducted;
    }

    /// <summary>The Indemnity balance.</summary>
    public CostTypeBalance Indemnity { get; }

    /// <summary>The Expense balance.</summary>
    public CostTypeBalance Expense { get; }

    /// <summary>Indemnity + Expense, component-wise.</summary>
    public CostTypeBalance Total { get; }

    /// <summary>The policy excess.</summary>
    public Money PolicyExcess { get; }

    /// <summary>The excess still to come off the next Indemnity payment: the full policy excess or zero (SME-08).</summary>
    public Money RemainingExcess { get; }

    /// <summary>
    /// The H51 warning (LD-22): the remaining excess when it is above zero while an Indemnity payment is Requested or
    /// Confirmed; otherwise null. Not a flag; it never blocks a command and moves nothing.
    /// </summary>
    public Money? ExcessNotYetDeducted { get; }
}
