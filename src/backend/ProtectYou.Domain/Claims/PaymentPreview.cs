using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// The figures of a payment request before it is saved (LLD-2.2, LD-19; FR-57, FR-58, AC-34.1, DOM-67, DOM-88):
/// returned by <c>Claim.PreviewPayment</c> and applied unchanged by <c>Claim.RequestPayment</c>, both through
/// <c>Claim.EvaluatePayment</c>. Stretch 2 adds <c>RequiresApproval</c> and <c>ApprovalThreshold</c> (FR-139) and the
/// <c>ApprovalTrigger</c> the payment keeps.
/// A derived value (LLD-H54 P3: get-only properties, one validating constructor, value equality).
/// </summary>
public sealed record PaymentPreview
{
    /// <summary>Creates the figures of a payment request.</summary>
    /// <param name="gross">The gross amount.</param>
    /// <param name="excessApplied">The policy excess the payment takes.</param>
    /// <param name="net">Gross − excess applied.</param>
    /// <param name="remainingExcessAfter">The claim's remaining excess once the payment is requested.</param>
    /// <param name="availableToPayAfter">Available to pay of the payment's cost type once it is requested.</param>
    /// <param name="requiresApproval">Stretch 2: whether the payment will wait for the Claims Manager (INV-43).</param>
    /// <param name="approvalThreshold">Stretch 2: the threshold of the claim's currency in force, when one is configured.</param>
    /// <param name="approvalTrigger">Stretch 2: the check that triggered the approval; null when none did.</param>
    /// <exception cref="ArgumentNullException">An amount is null.</exception>
    /// <exception cref="ArgumentException">The amounts are in more than one currency, or excess applied + net is not
    /// the gross amount.</exception>
    public PaymentPreview(
        Money gross,
        Money excessApplied,
        Money net,
        Money remainingExcessAfter,
        Money availableToPayAfter,
        bool requiresApproval = false,
        Money? approvalThreshold = null,
        ApprovalTrigger? approvalTrigger = null)
    {
        ArgumentNullException.ThrowIfNull(gross);
        ArgumentNullException.ThrowIfNull(excessApplied);
        ArgumentNullException.ThrowIfNull(net);
        ArgumentNullException.ThrowIfNull(remainingExcessAfter);
        ArgumentNullException.ThrowIfNull(availableToPayAfter);

        var currency = gross.Currency;
        if (excessApplied.Currency != currency
            || net.Currency != currency
            || remainingExcessAfter.Currency != currency
            || availableToPayAfter.Currency != currency)
        {
            throw new ArgumentException($"Every amount of a payment preview must be in {currency}.", nameof(gross));
        }

        if (excessApplied.Add(net) != gross)
        {
            throw new ArgumentException("Excess applied + net must equal the gross amount.", nameof(net));
        }

        Gross = gross;
        ExcessApplied = excessApplied;
        Net = net;
        RemainingExcessAfter = remainingExcessAfter;
        AvailableToPayAfter = availableToPayAfter;
        if (requiresApproval != approvalTrigger.HasValue)
        {
            throw new ArgumentException("A payment that needs approval has a trigger, and only then.", nameof(approvalTrigger));
        }

        if (approvalThreshold is not null && approvalThreshold.Currency != currency)
        {
            throw new ArgumentException($"The approval threshold must be in {currency}.", nameof(approvalThreshold));
        }

        RequiresApproval = requiresApproval;
        ApprovalThreshold = approvalThreshold;
        ApprovalTrigger = approvalTrigger;
    }

    /// <summary>The gross amount.</summary>
    public Money Gross { get; }

    /// <summary>The policy excess the payment takes (zero for Expense).</summary>
    public Money ExcessApplied { get; }

    /// <summary>The net amount paid: gross − excess applied.</summary>
    public Money Net { get; }

    /// <summary>The claim's remaining excess once the payment is requested.</summary>
    public Money RemainingExcessAfter { get; }

    /// <summary>Available to pay of the payment's cost type once the payment is requested.</summary>
    public Money AvailableToPayAfter { get; }

    /// <summary>Stretch 2: whether the payment will wait for the Claims Manager's approval (INV-43).</summary>
    public bool RequiresApproval { get; }

    /// <summary>Stretch 2: the threshold of the claim's currency in force; null when none is configured.</summary>
    public Money? ApprovalThreshold { get; }

    /// <summary>Stretch 2: the check that triggered the approval; null when the payment needs none.</summary>
    public ApprovalTrigger? ApprovalTrigger { get; }
}
