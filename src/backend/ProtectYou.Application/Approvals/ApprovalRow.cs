using ProtectYou.Application.Caseload;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Approvals;

/// <summary>
/// One payment awaiting the Claims Manager's decision (Stretch 2, E42; read record of <c>ApprovalRowDto</c>; FR-140).
/// </summary>
/// <param name="ClaimNumber">The claim number.</param>
/// <param name="PaymentNumber">The per-claim payment number.</param>
/// <param name="Market">The claim's market.</param>
/// <param name="CostType">The payment's cost type.</param>
/// <param name="PayeeName">The payee's name.</param>
/// <param name="Net">The payment's net amount.</param>
/// <param name="Trigger">The check that made the payment need approval.</param>
/// <param name="Threshold">The approval threshold of the claim's currency in force now.</param>
/// <param name="RequestedBy">Who requested the payment.</param>
/// <param name="RequestedAt">When it was requested.</param>
/// <param name="ClaimVersion">The claim's current version, for the decision's <c>If-Match</c>.</param>
public sealed record ApprovalRow(
    ClaimNumber ClaimNumber,
    int PaymentNumber,
    MarketCode Market,
    CostType CostType,
    string PayeeName,
    Money Net,
    ApprovalTrigger Trigger,
    Money Threshold,
    UserRef RequestedBy,
    DateTimeOffset RequestedAt,
    int ClaimVersion);
