using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Claims;

// REBASE (T5.06): T5.02 owns PaymentSummaryRecord (design.md "Where the read records live": Claims/ClaimSummary.cs). This
// copy exists only so E14 compiles before T5.02 merges; delete it when T5.02's lands and keep T5.02's members.

/// <summary>
/// A payment's summary fields (read record of <c>PaymentSummaryDto</c>; LD-28: <paramref name="PayeeMaskDigits"/> and
/// <paramref name="RetryUnavailableReasonCode"/> stand in for the two display texts).
/// </summary>
/// <param name="PaymentNumber">The per-claim payment number.</param>
/// <param name="CostType">The cost type.</param>
/// <param name="PayeeType">The payee type.</param>
/// <param name="PayeeId">The payee id.</param>
/// <param name="PayeeName">The payee name.</param>
/// <param name="PayeeMaskDigits">The LD-17 digits (<see cref="Caseload.PayeeMask"/>).</param>
/// <param name="ExpenseLabel">The expense label code, or null.</param>
/// <param name="Gross">The gross amount.</param>
/// <param name="ExcessApplied">The excess applied.</param>
/// <param name="Net">The net amount.</param>
/// <param name="Status">The status.</param>
/// <param name="AwaitingApproval">Stretch 2: whether the payment waits for the Claims Manager's decision (FR-139).</param>
/// <param name="RequestedAt">When it was requested.</param>
/// <param name="ConfirmedAt">When it was confirmed, or null.</param>
/// <param name="Reference">The payment reference, or null.</param>
/// <param name="RetryOfPaymentNumber">The number of the payment this one retries, or null.</param>
/// <param name="RetriedByPaymentNumber">The number of the payment that retries this one, or null.</param>
/// <param name="AllowedActions">The actions the viewer may take (E11 only; empty on E14).</param>
/// <param name="RetryUnavailableReasonCode">The reason Retry is unavailable (E11 only; null on E14).</param>
public sealed record PaymentSummaryRecord(
    int PaymentNumber,
    CostType CostType,
    PayeeType PayeeType,
    Guid PayeeId,
    string PayeeName,
    int? PayeeMaskDigits,
    string? ExpenseLabel,
    Money Gross,
    Money ExcessApplied,
    Money Net,
    PaymentStatus Status,
    bool AwaitingApproval,
    DateTimeOffset RequestedAt,
    DateTimeOffset? ConfirmedAt,
    string? Reference,
    int? RetryOfPaymentNumber,
    int? RetriedByPaymentNumber,
    IReadOnlyList<PaymentAction> AllowedActions,
    string? RetryUnavailableReasonCode);
