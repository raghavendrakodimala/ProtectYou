using ProtectYou.Api.Claims;
using ProtectYou.Api.Common;
using ProtectYou.Application.Caseload;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.Caseload;

/// <summary>The E06 and E07 query string (API contracts "Lists (E06-E10)"); E07 reads only <see cref="Market"/>, paging.</summary>
/// <param name="Status">A defined <c>ClaimStatus</c> name (E06 only).</param>
/// <param name="Market">A configured market code.</param>
/// <param name="Page">The 1-based page.</param>
/// <param name="PageSize">The page size, 1 to 50.</param>
public sealed record CaseloadQuery(string? Status, string? Market, int Page = 1, int PageSize = 50);

/// <summary>A row of E06 and E07 on the wire.</summary>
/// <param name="ClaimNumber">The claim number.</param>
/// <param name="ClaimantName">The claimant's name.</param>
/// <param name="Status">The status name.</param>
/// <param name="Market">The market code.</param>
/// <param name="Line">The line name.</param>
/// <param name="Flags">The flag names that hold.</param>
/// <param name="AgeDays">Claim age in whole days.</param>
/// <param name="FollowUpDate">The follow-up date, if any.</param>
/// <param name="Outstanding">Indemnity plus Expense outstanding.</param>
public sealed record CaseloadRowDto(
    string ClaimNumber,
    string ClaimantName,
    string Status,
    string Market,
    string Line,
    IReadOnlyList<string> Flags,
    int AgeDays,
    DateOnly? FollowUpDate,
    MoneyDto Outstanding)
{
    /// <summary>Maps the read record field for field (code to name, <see cref="Money"/> to <see cref="MoneyDto"/>).</summary>
    /// <param name="row">The read record.</param>
    /// <param name="currencies">The currency table (minor units).</param>
    /// <returns>The wire record.</returns>
    public static CaseloadRowDto From(CaseloadRow row, CurrencyTable currencies)
    {
        ArgumentNullException.ThrowIfNull(row);

        return new CaseloadRowDto(
            row.ClaimNumber.Value,
            row.ClaimantName,
            row.Status.ToString(),
            row.Market.Value,
            row.Line.ToString(),
            [.. row.Flags.Select(f => f.ToString())],
            row.AgeDays,
            row.FollowUpDate,
            MoneyDto.From(row.Outstanding, currencies));
    }
}

/// <summary>The E08 query string.</summary>
/// <param name="Status">A defined <c>ClaimStatus</c> name.</param>
/// <param name="Market">A configured market code.</param>
/// <param name="AssigneeId">An assignee's user id.</param>
/// <param name="Page">The 1-based page.</param>
/// <param name="PageSize">The page size, 1 to 50.</param>
public sealed record OpenClaimsQuery(string? Status, string? Market, Guid? AssigneeId, int Page = 1, int PageSize = 50);

/// <summary>The E09 query string: the E08 filters, the same checks (OQ-UI-11).</summary>
/// <param name="Status">A defined <c>ClaimStatus</c> name.</param>
/// <param name="Market">A configured market code.</param>
/// <param name="AssigneeId">An assignee's user id.</param>
public sealed record OpenSummaryQuery(string? Status, string? Market, Guid? AssigneeId);

/// <summary>A row of E08 on the wire.</summary>
/// <param name="ClaimNumber">The claim number.</param>
/// <param name="ClaimantName">The claimant's name.</param>
/// <param name="Status">The status name.</param>
/// <param name="Market">The market code.</param>
/// <param name="Line">The line name.</param>
/// <param name="Assignee">The assignee, or null.</param>
/// <param name="Flags">The flag names that hold.</param>
/// <param name="AgeDays">Claim age in whole days.</param>
/// <param name="FollowUpDate">The follow-up date, if any.</param>
/// <param name="IndemnityOutstanding">Indemnity outstanding.</param>
/// <param name="ExpenseOutstanding">Expense outstanding.</param>
public sealed record OpenClaimRowDto(
    string ClaimNumber,
    string ClaimantName,
    string Status,
    string Market,
    string Line,
    UserRefDto? Assignee,
    IReadOnlyList<string> Flags,
    int AgeDays,
    DateOnly? FollowUpDate,
    MoneyDto IndemnityOutstanding,
    MoneyDto ExpenseOutstanding)
{
    /// <summary>Maps the read record field for field.</summary>
    /// <param name="row">The read record.</param>
    /// <param name="currencies">The currency table (minor units).</param>
    /// <returns>The wire record.</returns>
    public static OpenClaimRowDto From(OpenClaimRow row, CurrencyTable currencies)
    {
        ArgumentNullException.ThrowIfNull(row);

        return new OpenClaimRowDto(
            row.ClaimNumber.Value,
            row.ClaimantName,
            row.Status.ToString(),
            row.Market.Value,
            row.Line.ToString(),
            row.Assignee is null ? null : UserRefDto.From(row.Assignee),
            [.. row.Flags.Select(f => f.ToString())],
            row.AgeDays,
            row.FollowUpDate,
            MoneyDto.From(row.IndemnityOutstanding, currencies),
            MoneyDto.From(row.ExpenseOutstanding, currencies));
    }
}

/// <summary>The E09 response.</summary>
/// <param name="AsOf">The instant the query ran.</param>
/// <param name="Exposure">Per currency, market and line.</param>
/// <param name="CountsByStatus">Open claims per open status.</param>
/// <param name="CountsByFlag">Open claims per flag, all seven.</param>
/// <param name="UnassignedLodged">Lodged claims with no assignee.</param>
/// <param name="OpenCount">Open claims in the filtered set.</param>
public sealed record OpenSummaryDto(
    DateTimeOffset AsOf,
    IReadOnlyList<CurrencyExposureDto> Exposure,
    IReadOnlyDictionary<string, int> CountsByStatus,
    IReadOnlyDictionary<string, int> CountsByFlag,
    int UnassignedLodged,
    int OpenCount)
{
    /// <summary>Maps the read record field for field (dictionary keys become their names, in the read record's order).</summary>
    /// <param name="summary">The read record.</param>
    /// <param name="currencies">The currency table (minor units).</param>
    /// <returns>The wire record.</returns>
    public static OpenSummaryDto From(OpenSummary summary, CurrencyTable currencies)
    {
        ArgumentNullException.ThrowIfNull(summary);

        return new OpenSummaryDto(
            summary.AsOf,
            [.. summary.Exposure.Select(e => CurrencyExposureDto.From(e, currencies))],
            summary.CountsByStatus.ToDictionary(kv => kv.Key.ToString(), kv => kv.Value, StringComparer.Ordinal),
            summary.CountsByFlag.ToDictionary(kv => kv.Key.ToString(), kv => kv.Value, StringComparer.Ordinal),
            summary.UnassignedLodged,
            summary.OpenCount);
    }
}

/// <summary>One currency's exposure on the wire (FR-104, AC-54.1).</summary>
/// <param name="Currency">The currency code.</param>
/// <param name="Lines">The market and line breakdown.</param>
/// <param name="IndemnityOutstanding">Indemnity outstanding.</param>
/// <param name="ExpenseOutstanding">Expense outstanding.</param>
/// <param name="TotalOutstanding">Indemnity plus Expense outstanding.</param>
/// <param name="IndemnityIncurred">Indemnity incurred.</param>
/// <param name="ExpenseIncurred">Expense incurred.</param>
/// <param name="TotalIncurred">Indemnity plus Expense incurred.</param>
public sealed record CurrencyExposureDto(
    string Currency,
    IReadOnlyList<ExposureLineDto> Lines,
    MoneyDto IndemnityOutstanding,
    MoneyDto ExpenseOutstanding,
    MoneyDto TotalOutstanding,
    MoneyDto IndemnityIncurred,
    MoneyDto ExpenseIncurred,
    MoneyDto TotalIncurred)
{
    /// <summary>Maps the read record field for field.</summary>
    /// <param name="exposure">The read record.</param>
    /// <param name="currencies">The currency table (minor units).</param>
    /// <returns>The wire record.</returns>
    public static CurrencyExposureDto From(CurrencyExposure exposure, CurrencyTable currencies)
    {
        ArgumentNullException.ThrowIfNull(exposure);

        return new CurrencyExposureDto(
            exposure.Currency.Code,
            [.. exposure.Lines.Select(l => ExposureLineDto.From(l, currencies))],
            MoneyDto.From(exposure.IndemnityOutstanding, currencies),
            MoneyDto.From(exposure.ExpenseOutstanding, currencies),
            MoneyDto.From(exposure.TotalOutstanding, currencies),
            MoneyDto.From(exposure.IndemnityIncurred, currencies),
            MoneyDto.From(exposure.ExpenseIncurred, currencies),
            MoneyDto.From(exposure.TotalIncurred, currencies));
    }
}

/// <summary>One market and line of an exposure on the wire.</summary>
/// <param name="Market">The market code.</param>
/// <param name="Line">The line name.</param>
/// <param name="IndemnityOutstanding">Indemnity outstanding.</param>
/// <param name="ExpenseOutstanding">Expense outstanding.</param>
/// <param name="TotalOutstanding">Indemnity plus Expense outstanding.</param>
/// <param name="IndemnityIncurred">Indemnity incurred.</param>
/// <param name="ExpenseIncurred">Expense incurred.</param>
/// <param name="TotalIncurred">Indemnity plus Expense incurred.</param>
public sealed record ExposureLineDto(
    string Market,
    string Line,
    MoneyDto IndemnityOutstanding,
    MoneyDto ExpenseOutstanding,
    MoneyDto TotalOutstanding,
    MoneyDto IndemnityIncurred,
    MoneyDto ExpenseIncurred,
    MoneyDto TotalIncurred)
{
    /// <summary>Maps the read record field for field.</summary>
    /// <param name="line">The read record.</param>
    /// <param name="currencies">The currency table (minor units).</param>
    /// <returns>The wire record.</returns>
    public static ExposureLineDto From(ExposureLine line, CurrencyTable currencies)
    {
        ArgumentNullException.ThrowIfNull(line);

        return new ExposureLineDto(
            line.Market.Value,
            line.Line.ToString(),
            MoneyDto.From(line.IndemnityOutstanding, currencies),
            MoneyDto.From(line.ExpenseOutstanding, currencies),
            MoneyDto.From(line.TotalOutstanding, currencies),
            MoneyDto.From(line.IndemnityIncurred, currencies),
            MoneyDto.From(line.ExpenseIncurred, currencies),
            MoneyDto.From(line.TotalIncurred, currencies));
    }
}

/// <summary>The E10 query string.</summary>
/// <param name="Market">A configured market code.</param>
/// <param name="Page">The 1-based page.</param>
/// <param name="PageSize">The page size, 1 to 50.</param>
public sealed record ClosedClaimsQuery(string? Market, int Page = 1, int PageSize = 50);

/// <summary>A row of E10 on the wire.</summary>
/// <param name="ClaimNumber">The claim number.</param>
/// <param name="ClaimantName">The claimant's name.</param>
/// <param name="Market">The market code.</param>
/// <param name="Line">The line name.</param>
/// <param name="Outcome">The closure outcome name.</param>
/// <param name="DeclineReason">The configured decline code; non-null only for a Declined claim.</param>
/// <param name="ClosedAt">When the claim closed.</param>
/// <param name="IndemnityPaid">Indemnity paid.</param>
/// <param name="ExpensePaid">Expense paid.</param>
/// <param name="Flags">The flag names that hold.</param>
public sealed record ClosedClaimRowDto(
    string ClaimNumber,
    string ClaimantName,
    string Market,
    string Line,
    string Outcome,
    string? DeclineReason,
    DateTimeOffset ClosedAt,
    MoneyDto IndemnityPaid,
    MoneyDto ExpensePaid,
    IReadOnlyList<string> Flags)
{
    /// <summary>Maps the read record field for field.</summary>
    /// <param name="row">The read record.</param>
    /// <param name="currencies">The currency table (minor units).</param>
    /// <returns>The wire record.</returns>
    public static ClosedClaimRowDto From(ClosedClaimRow row, CurrencyTable currencies)
    {
        ArgumentNullException.ThrowIfNull(row);

        return new ClosedClaimRowDto(
            row.ClaimNumber.Value,
            row.ClaimantName,
            row.Market.Value,
            row.Line.ToString(),
            row.Outcome.ToString(),
            row.DeclineReason,
            row.ClosedAt,
            MoneyDto.From(row.IndemnityPaid, currencies),
            MoneyDto.From(row.ExpensePaid, currencies),
            [.. row.Flags.Select(f => f.ToString())]);
    }
}
