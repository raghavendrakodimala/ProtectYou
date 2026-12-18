using ProtectYou.Api.Claims;
using ProtectYou.Api.Common;
using ProtectYou.Application.Approvals;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.Approvals;

/// <summary>
/// One payment awaiting the Claims Manager's decision (Stretch 2, E42; API contracts "DTOs", Stretch). <c>Trigger</c> is
/// the <c>ApprovalTrigger</c> code (<c>PaymentAmount</c> or <c>ClaimTotal</c>); <c>Threshold</c> the threshold in force;
/// <c>ClaimVersion</c> the claim version the decision's <c>If-Match</c> carries.
/// </summary>
public sealed record ApprovalRowDto(
    string ClaimNumber,
    int PaymentNumber,
    string Market,
    string CostType,
    string PayeeName,
    MoneyDto Net,
    string Trigger,
    MoneyDto Threshold,
    UserRefDto RequestedBy,
    DateTimeOffset RequestedAt,
    int ClaimVersion)
{
    /// <summary>Maps the read record field for field.</summary>
    /// <param name="row">The read record.</param>
    /// <param name="currencies">The currency table (minor units).</param>
    /// <returns>The wire record.</returns>
    public static ApprovalRowDto From(ApprovalRow row, CurrencyTable currencies)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(currencies);

        return new ApprovalRowDto(
            row.ClaimNumber.Value,
            row.PaymentNumber,
            row.Market.Value,
            row.CostType.ToString(),
            row.PayeeName,
            MoneyDto.From(row.Net, currencies),
            row.Trigger.ToString(),
            MoneyDto.From(row.Threshold, currencies),
            UserRefDto.From(row.RequestedBy),
            row.RequestedAt,
            row.ClaimVersion);
    }
}
