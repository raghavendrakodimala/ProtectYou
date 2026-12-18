using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// What the assignee asks to pay (LLD-2.2; FR-56, FR-65): the input of <c>Claim.PreviewPayment</c> and
/// <c>Claim.RequestPayment</c>, mapped one to one from the Api's <c>PaymentRequest</c>. The gross amount is the entered
/// text, parsed inside <c>Claim.EvaluatePayment</c> (INV-25, INV-28). A data carrier without invariants (LLD-H54 P4);
/// the claim applies the rules.
/// </summary>
/// <param name="CostType">The cost type of the payment.</param>
/// <param name="PayeeType">The type of payee.</param>
/// <param name="PayeeId">The payee's id.</param>
/// <param name="ExpenseLabel">The Expense label (Expense only, optional), or null.</param>
/// <param name="GrossAmount">The gross amount as entered.</param>
/// <param name="RetryOfPaymentNumber">The number of the failed payment this request retries (INV-30), or null.</param>
public sealed record PaymentInstruction(
    CostType CostType,
    PayeeType PayeeType,
    Guid PayeeId,
    ExpenseLabel? ExpenseLabel,
    string GrossAmount,
    int? RetryOfPaymentNumber);
