using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// Stretch 2 domain service (INV-43; FR-139; DOM-69): decides, at request time, whether a new payment needs the
/// Claims Manager's approval. It does when the payment's net amount, or the claim's net Confirmed plus Requested plus
/// Authorised payments of both cost types including this one, is at or above the threshold of the claim's currency
/// (<c>BusinessDefaults:ApprovalThresholds</c>). With no threshold configured for the currency nothing needs approval.
/// The payment's own amount is checked first, so it names the trigger when both checks would.
/// </summary>
public static class PaymentApprovalPolicy
{
    /// <summary>Decides whether a payment of <paramref name="net"/> on <paramref name="claim"/> needs approval.</summary>
    /// <param name="claim">The claim that would hold the payment (its payments are read, nothing is changed).</param>
    /// <param name="net">The net amount of the new payment.</param>
    /// <param name="defaults">The business defaults (the thresholds).</param>
    /// <returns>The need, the trigger and the threshold in force.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static ApprovalNeed Evaluate(Claim claim, Money net, BusinessDefaultsSnapshot defaults)
    {
        ArgumentNullException.ThrowIfNull(claim);
        ArgumentNullException.ThrowIfNull(net);
        ArgumentNullException.ThrowIfNull(defaults);

        if (!defaults.ApprovalThresholds.TryGetValue(claim.Currency, out var threshold))
        {
            return ApprovalNeed.None;
        }

        if (net.CompareTo(threshold) >= 0)
        {
            return new ApprovalNeed(true, ApprovalTrigger.PaymentAmount, threshold);
        }

        var committed = claim.Payments
            .Where(static p => p.Status is PaymentStatus.Confirmed or PaymentStatus.Requested or PaymentStatus.Authorised)
            .Aggregate(net, static (sum, p) => sum.Add(p.Net));

        return committed.CompareTo(threshold) >= 0
            ? new ApprovalNeed(true, ApprovalTrigger.ClaimTotal, threshold)
            : new ApprovalNeed(false, null, threshold);
    }
}
