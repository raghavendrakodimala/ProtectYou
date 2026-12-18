using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// Stretch 2: the answer of <see cref="PaymentApprovalPolicy.Evaluate"/> (INV-43): whether a new payment request needs
/// the Claims Manager's approval, which check said so, and the threshold in force. A derived value (LLD-H54 P3:
/// record struct, positional, value equality); <see cref="None"/> when approval is not needed.
/// </summary>
/// <param name="Required">Whether the payment must wait for approval.</param>
/// <param name="Trigger">The check that triggered the approval; null when none did.</param>
/// <param name="Threshold">The threshold of the claim's currency in force; null when none is configured.</param>
public readonly record struct ApprovalNeed(bool Required, ApprovalTrigger? Trigger, Money? Threshold)
{
    /// <summary>No approval needed and no threshold configured.</summary>
    public static ApprovalNeed None => new(false, null, null);
}
