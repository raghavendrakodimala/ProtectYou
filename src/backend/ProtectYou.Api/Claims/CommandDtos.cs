using ProtectYou.Api.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.Claims;

// The one location of the claim-command request bodies (API contracts "Commands"). Each record is the wire body of one
// endpoint family; the Domain checks lengths and rules, the Api refuses only a missing required field (400).

/// <summary>The E24 request body: a reason and a follow-up date.</summary>
/// <param name="Reason">The reason; the Domain checks its length (422 <c>REASON_LENGTH_INVALID</c>).</param>
/// <param name="FollowUpDate">The follow-up date; missing gives 400 <c>VALIDATION_FAILED</c> on <c>followUpDate</c>.</param>
public sealed record AskForInformationRequest(string? Reason, DateOnly? FollowUpDate);

/// <summary>The E31 request body: the new follow-up date.</summary>
/// <param name="FollowUpDate">The follow-up date; missing gives 400 <c>VALIDATION_FAILED</c> on <c>followUpDate</c>.</param>
public sealed record FollowUpDateRequest(DateOnly? FollowUpDate);

/// <summary>The body of a command that takes one reason: E27 and E29, E30, E36 (API contracts "Commands").</summary>
/// <param name="Reason">The reason entered; its length rule is the Domain's (<c>REASON_LENGTH_INVALID</c>).</param>
public sealed record ReasonRequest(string? Reason);

/// <summary>The E26 body (API contracts "Commands").</summary>
/// <param name="CoverageOverrideReason">The coverage override reason; asked for only while the coverage alert is active.</param>
public sealed record ApproveRequest(string? CoverageOverrideReason);

/// <summary>The E21 request body (API contracts "Commands (E21-E40)"; FR-50).</summary>
/// <param name="CostType">The cost type name (<c>Indemnity</c> or <c>Expense</c>).</param>
/// <param name="NewTotal">The new reserve total as entered; parsed by the Domain, the same under any <c>Accept-Language</c> (LD-29).</param>
public sealed record ReservePreviewRequest(string CostType, string NewTotal);

/// <summary>The E32 request body (API contracts "Commands (E21-E40)"; FR-49…FR-52).</summary>
/// <param name="CostType">The cost type name (<c>Indemnity</c> or <c>Expense</c>).</param>
/// <param name="NewTotal">The new reserve total as entered.</param>
/// <param name="Reason">The reason; its length is checked by the Domain (<c>REASON_LENGTH_INVALID</c>).</param>
public sealed record SetReserveRequest(string CostType, string NewTotal, string? Reason);

/// <summary>The E21 response: the figures of D-09 (FR-50, FR-52; LD-19).</summary>
/// <param name="Kind"><c>Initial</c> or <c>Adjustment</c>; null when nothing would change.</param>
/// <param name="Delta">The change to the reserve; null when nothing would change.</param>
/// <param name="NewTotal">The reserve total after the movement (the current total when nothing would change).</param>
/// <param name="Floor">The lowest total allowed for the cost type: paid + waiting.</param>
/// <param name="NoChange">True when the new total equals the current reserve (INV-21).</param>
public sealed record ReservePreviewDto(string? Kind, MoneyDto? Delta, MoneyDto NewTotal, MoneyDto Floor, bool NoChange)
{
    /// <summary>Maps the Domain evaluation field for field.</summary>
    /// <param name="preview">The evaluation.</param>
    /// <param name="currencies">The configured currencies (minor units).</param>
    /// <returns>The wire record.</returns>
    public static ReservePreviewDto From(ReservePreview preview, CurrencyTable currencies)
    {
        ArgumentNullException.ThrowIfNull(preview);
        ArgumentNullException.ThrowIfNull(currencies);

        return new ReservePreviewDto(
            preview.Kind?.ToString(),
            preview.Delta is { } delta ? MoneyDto.From(delta, currencies) : null,
            MoneyDto.From(preview.NewTotal, currencies),
            MoneyDto.From(preview.Floor, currencies),
            preview.Kind is null);
    }
}

/// <summary>
/// The E22 and E33 request body (API contracts "DTOs", "Commands"). <see cref="PayeeId"/> is always the payee's real id:
/// <c>RepairerDto.Id</c> (E04), <c>VendorDto.Id</c> (E05) or <c>ClaimantDto.Id</c> (E11); a retry sends the failed
/// payment's <c>payeeId</c> (T9.16 D-10 claimant payee ruling). Enum members arrive as names and are checked by
/// <see cref="PaymentRequestMapping"/>.
/// </summary>
/// <param name="CostType">The cost type name (<c>Indemnity</c> or <c>Expense</c>).</param>
/// <param name="PayeeType">The payee type name (<c>Claimant</c>, <c>Repairer</c> or <c>Vendor</c>).</param>
/// <param name="PayeeId">The payee's id.</param>
/// <param name="ExpenseLabel">The Expense label name; only with an Expense payment.</param>
/// <param name="GrossAmount">The gross amount as entered (the claim's currency; FR-120 format).</param>
/// <param name="RetryOfPaymentNumber">The number of the failed payment this request retries, or null.</param>
public sealed record PaymentRequest(
    string CostType,
    string PayeeType,
    Guid PayeeId,
    string? ExpenseLabel,
    string GrossAmount,
    int? RetryOfPaymentNumber);

/// <summary>
/// The E22 response: the figures a payment request would record (FR-57, FR-58; LD-19). Informational: the command's
/// <c>If-Match</c> catches changes.
/// </summary>
/// <param name="Gross">The gross amount.</param>
/// <param name="ExcessApplied">The policy excess the payment takes.</param>
/// <param name="Net">Gross less excess applied.</param>
/// <param name="RemainingExcessAfter">The claim's remaining excess once the payment is requested.</param>
/// <param name="AvailableToPayAfter">Available to pay of the cost type once the payment is requested.</param>
/// <param name="RequiresApproval">Stretch 2: whether the payment will wait for the Claims Manager (FR-139).</param>
/// <param name="ApprovalThreshold">Stretch 2: the threshold of the claim's currency in force, when one is configured.</param>
public sealed record PaymentPreviewDto(
    MoneyDto Gross,
    MoneyDto ExcessApplied,
    MoneyDto Net,
    MoneyDto RemainingExcessAfter,
    MoneyDto AvailableToPayAfter,
    bool RequiresApproval,
    MoneyDto? ApprovalThreshold)
{
    /// <summary>Maps the Domain preview field for field.</summary>
    /// <param name="preview">The preview.</param>
    /// <param name="currencies">The configured currency table.</param>
    /// <returns>The wire record.</returns>
    public static PaymentPreviewDto From(PaymentPreview preview, CurrencyTable currencies)
    {
        ArgumentNullException.ThrowIfNull(preview);
        ArgumentNullException.ThrowIfNull(currencies);

        return new PaymentPreviewDto(
            MoneyDto.From(preview.Gross, currencies),
            MoneyDto.From(preview.ExcessApplied, currencies),
            MoneyDto.From(preview.Net, currencies),
            MoneyDto.From(preview.RemainingExcessAfter, currencies),
            MoneyDto.From(preview.AvailableToPayAfter, currencies),
            preview.RequiresApproval,
            preview.ApprovalThreshold is { } threshold ? MoneyDto.From(threshold, currencies) : null);
    }
}

/// <summary>E28 request body (API contracts "DTOs"): the outcome by name and its details, which one depends on the outcome.</summary>
/// <param name="Outcome">The closure outcome name (<c>Settled</c>, <c>Declined</c>, <c>Withdrawn</c> or <c>Duplicate</c>).</param>
/// <param name="DeclineReason">The configured decline reason code (Declined).</param>
/// <param name="CustomerExplanation">The explanation for the customer (Declined).</param>
/// <param name="Text">The closure text (Withdrawn and Duplicate).</param>
/// <param name="OriginalClaimNumber">The original's claim number (Duplicate).</param>
public sealed record CloseRequestDto(
    string Outcome,
    string? DeclineReason,
    string? CustomerExplanation,
    string? Text,
    string? OriginalClaimNumber);
