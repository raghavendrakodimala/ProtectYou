using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Claims.Flags;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Caseload;

// Read records of the caseload lists (design.md "Read-port signatures (G-2)": each is its wire DTO with the Dto suffix
// dropped, the same members in the same order, Domain types in place of codes and money strings). T5.03 creates this file;
// T5.04 and T5.05 add to it.

/// <summary>A staff member as the lists name one (<c>UserRefDto</c>).</summary>
/// <param name="Id">The user's id.</param>
/// <param name="DisplayName">The display name.</param>
public sealed record UserRef(Guid Id, string DisplayName);

/// <summary>One page of a list with its paging facts (<c>PageDto&lt;T&gt;</c>).</summary>
/// <typeparam name="T">The row type.</typeparam>
/// <param name="Items">The rows of the page, in the list's order.</param>
/// <param name="PageNumber">The 1-based page number asked for (not named <c>Page</c>: a member cannot share its type's name, CS0542; the wire name is <c>page</c>).</param>
/// <param name="PageSize">The page size asked for, 1 to 50.</param>
/// <param name="TotalCount">The size of the whole filtered set.</param>
/// <param name="AsOf">The instant the query ran (FR-17).</param>
/// <param name="Totals">Per-currency totals over the whole filtered set (FR-16); null for a list without totals.</param>
public sealed record Page<T>(
    IReadOnlyList<T> Items,
    int PageNumber,
    int PageSize,
    int TotalCount,
    DateTimeOffset AsOf,
    IReadOnlyList<CurrencyTotal>? Totals);

/// <summary>One currency's outstanding total over a whole filtered set (<c>CurrencyTotalDto</c>).</summary>
/// <param name="Currency">The currency of every amount.</param>
/// <param name="Outstanding">Indemnity plus Expense outstanding.</param>
/// <param name="IndemnityOutstanding">Indemnity outstanding; null where the list gives no split.</param>
/// <param name="ExpenseOutstanding">Expense outstanding; null where the list gives no split.</param>
public sealed record CurrencyTotal(
    Currency Currency,
    Money Outstanding,
    Money? IndemnityOutstanding,
    Money? ExpenseOutstanding);

/// <summary>A row of "My open claims" (E06) and "Unassigned" (E07) (<c>CaseloadRowDto</c>).</summary>
/// <param name="ClaimNumber">The claim number.</param>
/// <param name="ClaimantName">The claimant's name (the only personal value a row carries).</param>
/// <param name="Status">The claim's status.</param>
/// <param name="Market">The claim's market.</param>
/// <param name="Line">The line of business.</param>
/// <param name="Flags">The needs-attention flags that hold, in the fixed flag order.</param>
/// <param name="AgeDays">Whole UTC days from the reported date to the business today (<c>ClaimAge.Days</c>).</param>
/// <param name="FollowUpDate">The follow-up date, if any.</param>
/// <param name="Outstanding">Indemnity plus Expense outstanding, in the claim currency.</param>
public sealed record CaseloadRow(
    ClaimNumber ClaimNumber,
    string ClaimantName,
    ClaimStatus Status,
    MarketCode Market,
    LineOfBusiness Line,
    IReadOnlyList<NeedsAttentionFlag> Flags,
    int AgeDays,
    DateOnly? FollowUpDate,
    Money Outstanding);

/// <summary>A row of "All open claims" (E08) (<c>OpenClaimRowDto</c>).</summary>
/// <param name="ClaimNumber">The claim number.</param>
/// <param name="ClaimantName">The claimant's name.</param>
/// <param name="Status">The claim's status.</param>
/// <param name="Market">The claim's market.</param>
/// <param name="Line">The line of business.</param>
/// <param name="Assignee">The assignee; null for an unassigned claim.</param>
/// <param name="Flags">The needs-attention flags that hold, in the fixed flag order.</param>
/// <param name="AgeDays">Whole UTC days from the reported date to the business today.</param>
/// <param name="FollowUpDate">The follow-up date, if any.</param>
/// <param name="IndemnityOutstanding">Indemnity outstanding.</param>
/// <param name="ExpenseOutstanding">Expense outstanding.</param>
public sealed record OpenClaimRow(
    ClaimNumber ClaimNumber,
    string ClaimantName,
    ClaimStatus Status,
    MarketCode Market,
    LineOfBusiness Line,
    UserRef? Assignee,
    IReadOnlyList<NeedsAttentionFlag> Flags,
    int AgeDays,
    DateOnly? FollowUpDate,
    Money IndemnityOutstanding,
    Money ExpenseOutstanding);

/// <summary>The open-claims exposure and counts over a filtered set (E09) (<c>OpenSummaryDto</c>).</summary>
/// <param name="AsOf">The instant the query ran.</param>
/// <param name="Exposure">Per currency, then market, then line (HLD-6.7: no field combines two currencies).</param>
/// <param name="CountsByStatus">Open claims per open status, zero included.</param>
/// <param name="CountsByFlag">Open claims per flag, all seven flags, zero included.</param>
/// <param name="UnassignedLodged">Lodged claims with no assignee.</param>
/// <param name="OpenCount">Open claims in the filtered set.</param>
public sealed record OpenSummary(
    DateTimeOffset AsOf,
    IReadOnlyList<CurrencyExposure> Exposure,
    IReadOnlyDictionary<ClaimStatus, int> CountsByStatus,
    IReadOnlyDictionary<NeedsAttentionFlag, int> CountsByFlag,
    int UnassignedLodged,
    int OpenCount);

/// <summary>One currency's exposure with its lines (<c>CurrencyExposureDto</c>); each total is the sum of the lines, in this currency.</summary>
/// <param name="Currency">The currency of every amount.</param>
/// <param name="Lines">The market and line breakdown.</param>
/// <param name="IndemnityOutstanding">Indemnity outstanding.</param>
/// <param name="ExpenseOutstanding">Expense outstanding.</param>
/// <param name="TotalOutstanding">Indemnity plus Expense outstanding.</param>
/// <param name="IndemnityIncurred">Indemnity incurred.</param>
/// <param name="ExpenseIncurred">Expense incurred.</param>
/// <param name="TotalIncurred">Indemnity plus Expense incurred.</param>
public sealed record CurrencyExposure(
    Currency Currency,
    IReadOnlyList<ExposureLine> Lines,
    Money IndemnityOutstanding,
    Money ExpenseOutstanding,
    Money TotalOutstanding,
    Money IndemnityIncurred,
    Money ExpenseIncurred,
    Money TotalIncurred);

/// <summary>One market and line of a currency's exposure (<c>ExposureLineDto</c>).</summary>
/// <param name="Market">The market.</param>
/// <param name="Line">The line of business.</param>
/// <param name="IndemnityOutstanding">Indemnity outstanding.</param>
/// <param name="ExpenseOutstanding">Expense outstanding.</param>
/// <param name="TotalOutstanding">Indemnity plus Expense outstanding.</param>
/// <param name="IndemnityIncurred">Indemnity incurred.</param>
/// <param name="ExpenseIncurred">Expense incurred.</param>
/// <param name="TotalIncurred">Indemnity plus Expense incurred.</param>
public sealed record ExposureLine(
    MarketCode Market,
    LineOfBusiness Line,
    Money IndemnityOutstanding,
    Money ExpenseOutstanding,
    Money TotalOutstanding,
    Money IndemnityIncurred,
    Money ExpenseIncurred,
    Money TotalIncurred);

/// <summary>A row of "Closed claims" (E10) (<c>ClosedClaimRowDto</c>).</summary>
/// <param name="ClaimNumber">The claim number.</param>
/// <param name="ClaimantName">The claimant's name.</param>
/// <param name="Market">The claim's market.</param>
/// <param name="Line">The line of business.</param>
/// <param name="Outcome">How the claim closed.</param>
/// <param name="DeclineReason">The configured decline code; non-null only for a Declined claim (from the closure).</param>
/// <param name="ClosedAt">The instant of the latest <c>Closed</c> audit event.</param>
/// <param name="IndemnityPaid">Indemnity paid (Confirmed payments, net).</param>
/// <param name="ExpensePaid">Expense paid (Confirmed payments, net).</param>
/// <param name="Flags">The needs-attention flags that hold on the closed claim, in the fixed flag order.</param>
public sealed record ClosedClaimRow(
    ClaimNumber ClaimNumber,
    string ClaimantName,
    MarketCode Market,
    LineOfBusiness Line,
    ClosureOutcome Outcome,
    string? DeclineReason,
    DateTimeOffset ClosedAt,
    Money IndemnityPaid,
    Money ExpensePaid,
    IReadOnlyList<NeedsAttentionFlag> Flags);
