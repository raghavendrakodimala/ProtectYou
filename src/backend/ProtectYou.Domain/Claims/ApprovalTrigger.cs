namespace ProtectYou.Domain.Claims;

/// <summary>
/// Stretch 2: which check made a payment need the Claims Manager's approval (FR-139, INV-43). Stored as text in
/// <c>payments.approval_trigger</c> and as the <c>trigger</c> audit fact; the queue shows it as "Why approval needed".
/// </summary>
public enum ApprovalTrigger
{
    /// <summary>The payment's own net amount is at or above the threshold of the claim's currency.</summary>
    PaymentAmount,

    /// <summary>The claim's net Confirmed, Requested and Authorised payments, including this one, reach the threshold.</summary>
    ClaimTotal,
}
