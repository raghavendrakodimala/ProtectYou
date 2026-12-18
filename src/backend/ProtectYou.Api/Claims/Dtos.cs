using System.Globalization;
using ProtectYou.Api.Common;
using ProtectYou.Api.Common.Text;
using ProtectYou.Application.Caseload;
using ProtectYou.Application.Claims;
using ProtectYou.Api.Reference;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.Claims;

// Claim summary (E11 and every versioned command response). Wire records of API contracts "DTOs"; each From(...) maps
// the Application read record field for field (G-2 read-record rule). Only PaymentSummaryDto.From resolves text (LD-28).

/// <summary>
/// A staff member shown by name. The one wire record (E03, E11, E12 to E14).
/// </summary>
/// <param name="Id">The user id.</param>
/// <param name="DisplayName">The display name.</param>
public sealed record UserRefDto(Guid Id, string DisplayName)
{
    /// <summary>Maps a read record.</summary>
    /// <param name="user">The record.</param>
    /// <returns>The wire record.</returns>
    public static UserRefDto From(UserRef user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return new UserRefDto(user.Id, user.DisplayName);
    }

    /// <summary>Maps an optional read record.</summary>
    /// <param name="user">The record, or null.</param>
    /// <returns>The wire record, or null.</returns>
    public static UserRefDto? FromOrNull(UserRef? user) => user is null ? null : From(user);
}

/// <summary>The claim summary (E11 and every versioned command response).</summary>
public sealed record ClaimSummaryDto(
    string ClaimNumber,
    int Version,
    DateOnly BusinessToday,
    string Status,
    string? Outcome,
    ClosureDto? Closure,
    UserRefDto? Assignee,
    DateOnly? FollowUpDate,
    int ReopenCount,
    DateTimeOffset ReportedAt,
    int AgeDays,
    LossDto Loss,
    PolicyDto Policy,
    ClaimantDto Claimant,
    RiskObjectDto RiskObject,
    FinancialsDto Financials,
    SectionCountsDto SectionCounts,
    IReadOnlyList<string> Flags,
    bool CoverageAlert,
    bool CoverageOverridden, // H55 (B3a)
    MoneyDto? ExcessNotYetDeducted,
    bool SurveyorAdvisory, // S4 (DOM-102)
    IReadOnlyList<string> AllowedActions,
    IReadOnlyList<MoneyReleaseDto> ReleaseOnClose,
    IReadOnlyList<PaymentSummaryDto> Payments,
    LastChangeDto? LastChange)
{
    /// <summary>Maps the read record field for field.</summary>
    /// <param name="r">The read record.</param>
    /// <param name="currencies">The currency table (minor units).</param>
    /// <param name="text">The display-text resolver.</param>
    /// <param name="culture">The request UI culture.</param>
    /// <returns>The wire record.</returns>
    public static ClaimSummaryDto From(ClaimSummary r, CurrencyTable currencies, ApiText text, CultureInfo? culture)
    {
        ArgumentNullException.ThrowIfNull(r);
        ArgumentNullException.ThrowIfNull(currencies);
        ArgumentNullException.ThrowIfNull(text);

        return new ClaimSummaryDto(
            r.ClaimNumber.Value,
            r.Version,
            r.BusinessToday,
            r.Status.ToString(),
            r.Outcome?.ToString(),
            r.Closure is null ? null : ClosureDto.From(r.Closure),
            UserRefDto.FromOrNull(r.Assignee),
            r.FollowUpDate,
            r.ReopenCount,
            r.ReportedAt,
            r.AgeDays,
            LossDto.From(r.Loss),
            PolicyDto.From(r.Policy, currencies),
            ClaimantDto.From(r.Claimant),
            RiskObjectDto.From(r.RiskObject),
            FinancialsDto.From(r.Financials, currencies),
            SectionCountsDto.From(r.SectionCounts),
            [.. r.Flags.Select(f => f.ToString())],
            r.CoverageAlert,
            r.CoverageOverridden,
            MoneyDto.FromOrNull(r.ExcessNotYetDeducted, currencies),
            r.SurveyorAdvisory,
            [.. r.AllowedActions.Select(a => a.ToString())],
            [.. r.ReleaseOnClose.Select(m => MoneyReleaseDto.From(m, currencies))],
            [.. r.Payments.Select(p => PaymentSummaryDto.From(p, currencies, text, culture))],
            r.LastChange is null ? null : LastChangeDto.From(r.LastChange));
    }
}

/// <summary>Section counts (LD-21).</summary>
public sealed record SectionCountsDto(int Payments, int Documents, int Messages, int FileNotes, int Letters)
{
    /// <summary>Maps the read record.</summary>
    /// <param name="r">The read record.</param>
    /// <returns>The wire record.</returns>
    public static SectionCountsDto From(SectionCounts r) => new(r.Payments, r.Documents, r.Messages, r.FileNotes, r.Letters);
}

/// <summary>The closure of a closed claim.</summary>
public sealed record ClosureDto(string Outcome, string? DeclineReason, string? CustomerExplanation,
    string? Text, string? DuplicateOfClaimNumber, DateTimeOffset ClosedAt) // ClosedAt: H55 (B1a)
{
    /// <summary>Maps the read record.</summary>
    /// <param name="r">The read record.</param>
    /// <returns>The wire record.</returns>
    public static ClosureDto From(ClosureRecord r) =>
        new(r.Outcome.ToString(), r.DeclineReason, r.CustomerExplanation, r.Text, r.DuplicateOfClaimNumber?.Value, r.ClosedAt);
}

/// <summary>The loss event.</summary>
public sealed record LossDto(string Description, DateOnly DateOfLoss, string Location)
{
    /// <summary>Maps the read record.</summary>
    /// <param name="r">The read record.</param>
    /// <returns>The wire record.</returns>
    public static LossDto From(LossRecord r) => new(r.Description, r.DateOfLoss, r.Location);
}

/// <summary>The policy facts of a claim.</summary>
public sealed record PolicyDto(string PolicyNumber, string Line, string Market, string Currency,
    DateOnly InceptionDate, DateOnly ExpiryDate, DateOnly? CancellationDate, MoneyDto Excess,
    MoneyDto RemainingExcess, MoneyDto? SumInsured, string PolicyholderName)
{
    /// <summary>Maps the read record.</summary>
    /// <param name="r">The read record.</param>
    /// <param name="currencies">The currency table.</param>
    /// <returns>The wire record.</returns>
    public static PolicyDto From(PolicyRecord r, CurrencyTable currencies) =>
        new(
            r.PolicyNumber,
            r.Line.ToString(),
            r.Market.Value,
            r.Currency.Code,
            r.InceptionDate,
            r.ExpiryDate,
            r.CancellationDate,
            MoneyDto.From(r.Excess, currencies),
            MoneyDto.From(r.RemainingExcess, currencies),
            MoneyDto.FromOrNull(r.SumInsured, currencies),
            r.PolicyholderName);
}

/// <summary>The claimant. <c>Id</c> is <c>claimants.id</c>, the payee id of a claimant payment (T9.16 D-10).</summary>
public sealed record ClaimantDto(Guid Id, string Name, string Phone, string Email, string Address)
{
    /// <summary>Maps the read record.</summary>
    /// <param name="r">The read record.</param>
    /// <returns>The wire record.</returns>
    public static ClaimantDto From(ClaimantRecord r) => new(r.Id, r.Name, r.Phone, r.Email, r.Address);
}

/// <summary>The insured risk object.</summary>
public sealed record RiskObjectDto(string Kind, string? Registration, string? Make, string? Model, string? Address)
{
    /// <summary>Maps the read record.</summary>
    /// <param name="r">The read record.</param>
    /// <returns>The wire record.</returns>
    public static RiskObjectDto From(RiskObjectRecord r) => new(r.Kind.ToString(), r.Registration, r.Make, r.Model, r.Address);
}

/// <summary>The money position of a claim.</summary>
public sealed record FinancialsDto(CostTypeFiguresDto Indemnity, CostTypeFiguresDto Expense, CostTypeFiguresDto Total)
{
    /// <summary>Maps the read record.</summary>
    /// <param name="r">The read record.</param>
    /// <param name="currencies">The currency table.</param>
    /// <returns>The wire record.</returns>
    public static FinancialsDto From(FinancialsRecord r, CurrencyTable currencies) =>
        new(
            CostTypeFiguresDto.From(r.Indemnity, currencies),
            CostTypeFiguresDto.From(r.Expense, currencies),
            CostTypeFiguresDto.From(r.Total, currencies));
}

/// <summary>The figures of one cost type.</summary>
public sealed record CostTypeFiguresDto(MoneyDto Reserve, MoneyDto Paid, MoneyDto Waiting, MoneyDto Outstanding,
    MoneyDto AvailableToPay, MoneyDto Incurred, MoneyDto Floor)
{
    /// <summary>Maps the read record.</summary>
    /// <param name="r">The read record.</param>
    /// <param name="currencies">The currency table.</param>
    /// <returns>The wire record.</returns>
    public static CostTypeFiguresDto From(CostTypeFiguresRecord r, CurrencyTable currencies) =>
        new(
            MoneyDto.From(r.Reserve, currencies),
            MoneyDto.From(r.Paid, currencies),
            MoneyDto.From(r.Waiting, currencies),
            MoneyDto.From(r.Outstanding, currencies),
            MoneyDto.From(r.AvailableToPay, currencies),
            MoneyDto.From(r.Incurred, currencies),
            MoneyDto.From(r.Floor, currencies));
}

/// <summary>A reserve release a close would make; the amount is positive (R7.5-1).</summary>
public sealed record MoneyReleaseDto(string CostType, MoneyDto Amount)
{
    /// <summary>Maps the read record.</summary>
    /// <param name="r">The read record.</param>
    /// <param name="currencies">The currency table.</param>
    /// <returns>The wire record.</returns>
    public static MoneyReleaseDto From(MoneyRelease r, CurrencyTable currencies) =>
        new(r.CostType.ToString(), MoneyDto.From(r.Amount, currencies));
}

/// <summary>
/// A payment on the claim. <c>PayeeMaskedLabel</c> is <c>DisplayText</c> <c>PayeeMaskedLabel</c> filled with the read
/// record's digits; <c>RetryUnavailableReason</c> is the display text of the reason code (LD-28).
/// </summary>
public sealed record PaymentSummaryDto(int PaymentNumber, string CostType, string PayeeType, Guid PayeeId,
    string PayeeName, string? PayeeMaskedLabel, string? ExpenseLabel, MoneyDto Gross, MoneyDto ExcessApplied,
    MoneyDto Net, string Status, bool AwaitingApproval /* S2 */, DateTimeOffset RequestedAt,
    DateTimeOffset? ConfirmedAt, string? Reference, int? RetryOfPaymentNumber, int? RetriedByPaymentNumber,
    IReadOnlyList<string> AllowedActions, string? RetryUnavailableReason /* DQ-3 */)
{
    /// <summary>Maps the read record, resolving the two display texts.</summary>
    /// <param name="r">The read record.</param>
    /// <param name="currencies">The currency table.</param>
    /// <param name="text">The display-text resolver.</param>
    /// <param name="culture">The request UI culture.</param>
    /// <returns>The wire record.</returns>
    public static PaymentSummaryDto From(PaymentSummaryRecord r, CurrencyTable currencies, ApiText text, CultureInfo? culture)
    {
        ArgumentNullException.ThrowIfNull(r);
        ArgumentNullException.ThrowIfNull(currencies);
        ArgumentNullException.ThrowIfNull(text);

        return new PaymentSummaryDto(
            r.PaymentNumber,
            r.CostType.ToString(),
            r.PayeeType.ToString(),
            r.PayeeId,
            r.PayeeName,
            r.PayeeMaskDigits is { } digits
                ? text.Display(
                    DisplayTextKeys.PayeeMaskedLabel,
                    culture,
                    MessageArg.Code(DisplayTextKeys.DigitsArg, digits.ToString("D4", CultureInfo.InvariantCulture)))
                : null,
            r.ExpenseLabel?.ToString(),
            MoneyDto.From(r.Gross, currencies),
            MoneyDto.From(r.ExcessApplied, currencies),
            MoneyDto.From(r.Net, currencies),
            r.Status.ToString(),
            r.AwaitingApproval,
            r.RequestedAt,
            r.ConfirmedAt,
            r.Reference,
            r.RetryOfPaymentNumber,
            r.RetriedByPaymentNumber,
            [.. r.AllowedActions.Select(a => a.ToString())],
            r.RetryUnavailableReasonCode is { } code ? text.RetryUnavailable(code, culture) : null);
    }
}

/// <summary>The latest change on a claim (LD-03).</summary>
public sealed record LastChangeDto(UserRefDto? By, DateTimeOffset At, string EventType)
{
    /// <summary>Maps the read record.</summary>
    /// <param name="r">The read record.</param>
    /// <returns>The wire record.</returns>
    public static LastChangeDto From(LastChange r) => new(UserRefDto.FromOrNull(r.By), r.At, r.EventType.ToString());
}

// Claim detail lists (E15, E17 to E20). Codes are the Domain enum names; no display text is resolved here (LD-28).

/// <summary>One thread (E17): a repairer thread or the claimant thread (S3, LD-32).</summary>
/// <param name="RecipientType">The recipient type code, <c>Repairer</c> or <c>Claimant</c>.</param>
/// <param name="Repairer">The repairer; null exactly when <paramref name="RecipientType"/> is <c>Claimant</c>.</param>
/// <param name="AwaitingReply">Whether the thread's latest message is inbound; always false for the claimant thread.</param>
/// <param name="Messages">The messages, oldest first.</param>
public sealed record MessageThreadDto(string RecipientType, RepairerDto? Repairer, bool AwaitingReply, IReadOnlyList<MessageDto> Messages)
{
    /// <summary>Maps the read record field for field.</summary>
    /// <param name="r">The read record.</param>
    /// <returns>The wire record.</returns>
    public static MessageThreadDto From(MessageThreadRow r)
    {
        ArgumentNullException.ThrowIfNull(r);
        return new MessageThreadDto(r.RecipientType.ToString(), r.Repairer is null ? null : RepairerDto.From(r.Repairer), r.AwaitingReply, [.. r.Messages.Select(MessageDto.From)]);
    }
}

/// <summary>A message.</summary>
/// <param name="Id">The message id.</param>
/// <param name="Direction">The direction code.</param>
/// <param name="Subject">The subject; null for a repairer message (S3, LD-32).</param>
/// <param name="Text">The text.</param>
/// <param name="RecordedBy">Who recorded it.</param>
/// <param name="OccurredAt">When it happened.</param>
/// <param name="Attachments">The attached documents.</param>
public sealed record MessageDto(
    Guid Id,
    string Direction,
    string? Subject,
    string Text,
    UserRefDto RecordedBy,
    DateTimeOffset OccurredAt,
    IReadOnlyList<DocumentDto> Attachments)
{
    /// <summary>Maps the read record field for field.</summary>
    /// <param name="r">The read record.</param>
    /// <returns>The wire record.</returns>
    public static MessageDto From(MessageRow r)
    {
        ArgumentNullException.ThrowIfNull(r);
        return new MessageDto(r.Id, r.Direction.ToString(), r.Subject, r.Text, UserRefDto.From(r.RecordedBy), r.OccurredAt, [.. r.Attachments.Select(DocumentDto.From)]);
    }
}

/// <summary>A letter in the list (E19).</summary>
/// <param name="Id">The letter id.</param>
/// <param name="TemplateKey">The template code.</param>
/// <param name="RecipientType">The recipient type code.</param>
/// <param name="RecipientName">The recipient's name.</param>
/// <param name="Subject">The rendered subject.</param>
/// <param name="CreatedAt">When it was produced.</param>
/// <param name="TriggerAuditEventId">The audit event that produced it.</param>
public sealed record LetterSummaryDto(
    Guid Id,
    string TemplateKey,
    string RecipientType,
    string RecipientName,
    string Subject,
    DateTimeOffset CreatedAt,
    Guid TriggerAuditEventId)
{
    /// <summary>Maps the read record field for field.</summary>
    /// <param name="r">The read record.</param>
    /// <returns>The wire record.</returns>
    public static LetterSummaryDto From(LetterSummaryRow r)
    {
        ArgumentNullException.ThrowIfNull(r);
        return new LetterSummaryDto(r.Id, r.TemplateKey.ToString(), r.RecipientType.ToString(), r.RecipientName, r.Subject, r.CreatedAt, r.TriggerAuditEventId);
    }
}

/// <summary>A letter in full (E20). LD-28: <c>Channel</c> and <c>Status</c> are codes; <c>Subject</c> and <c>Body</c> are the stored rendered text.</summary>
/// <param name="Id">The letter id.</param>
/// <param name="TemplateKey">The template code.</param>
/// <param name="RecipientType">The recipient type code.</param>
/// <param name="RecipientName">The recipient's name.</param>
/// <param name="Channel">The channel code (<c>EmailSimulated</c>).</param>
/// <param name="Subject">The stored rendered subject.</param>
/// <param name="Body">The stored rendered body.</param>
/// <param name="Status">The status code (<c>SentSimulated</c>).</param>
/// <param name="CreatedAt">When it was produced.</param>
/// <param name="TriggerAuditEventId">The audit event that produced it.</param>
public sealed record LetterDto(
    Guid Id,
    string TemplateKey,
    string RecipientType,
    string RecipientName,
    string Channel,
    string Subject,
    string Body,
    string Status,
    DateTimeOffset CreatedAt,
    Guid TriggerAuditEventId)
{
    /// <summary>Maps the read record field for field.</summary>
    /// <param name="r">The read record.</param>
    /// <returns>The wire record.</returns>
    public static LetterDto From(LetterRow r)
    {
        ArgumentNullException.ThrowIfNull(r);
        return new LetterDto(
            r.Id, r.TemplateKey.ToString(), r.RecipientType.ToString(), r.RecipientName, r.Channel.ToString(), r.Subject, r.Body,
            r.Status.ToString(), r.CreatedAt, r.TriggerAuditEventId);
    }
}
