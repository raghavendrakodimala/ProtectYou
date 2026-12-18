using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Claims.Flags;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Caseload;

/// <summary>
/// The S1 manager dashboard query (design.md LLD-6 "S1 dashboard (E41)", FR-133…FR-138, DOM-93…DOM-98, DOM-103). Runs a fixed
/// number of aggregate statements in one read-only REPEATABLE READ transaction it opens itself (LD-11), reads the clock
/// once and uses that instant as <c>AsOf</c>. Writes nothing. Implemented in Infrastructure.
/// </summary>
public interface IDashboardQueries
{
    /// <summary>E41: every dashboard tile for the filters (market, line and adjuster apply to every figure; the period only to the period figures).</summary>
    /// <param name="filter">The validated filter, the period already defaulted.</param>
    /// <param name="ct">The abort token.</param>
    /// <returns>The dashboard.</returns>
    Task<Dashboard> GetAsync(DashboardFilter filter, CancellationToken ct);
}

/// <summary>The E41 filter (<c>DashboardQuery</c> with the period defaulted to the current month, AC-65.1). The period is the claim's reported date, both ends inclusive (H48).</summary>
/// <param name="Market">Only claims of this market.</param>
/// <param name="Line">Only claims of this line of business.</param>
/// <param name="AdjusterId">Only claims assigned to this user.</param>
/// <param name="PeriodFrom">The first reported date of the period.</param>
/// <param name="PeriodTo">The last reported date of the period.</param>
public sealed record DashboardFilter(MarketCode? Market, LineOfBusiness? Line, Guid? AdjusterId, DateOnly PeriodFrom, DateOnly PeriodTo);

// Read records of the dashboard (design.md API DTOs "S1 dashboard"): each is its wire DTO with the Dto suffix dropped, the
// same members in the same order, Domain types in place of codes and money strings.

/// <summary>The dashboard (<c>DashboardDto</c>).</summary>
/// <param name="AsOf">The instant the query ran.</param>
/// <param name="Filters">The applied filters.</param>
/// <param name="Workload">Open claims today (FR-134).</param>
/// <param name="Ageing">Open claims by age (FR-135).</param>
/// <param name="ServiceLevels">Pick-up, deadline and follow-up figures (FR-136).</param>
/// <param name="Quality">Reopens, outcomes and time to close (FR-137).</param>
/// <param name="Money">One tile per currency, in currency-code order (FR-138).</param>
public sealed record Dashboard(
    DateTimeOffset AsOf,
    DashboardFilters Filters,
    Workload Workload,
    Ageing Ageing,
    ServiceLevels ServiceLevels,
    Quality Quality,
    IReadOnlyList<MoneyTile> Money);

/// <summary>The applied filters (<c>DashboardFiltersDto</c>).</summary>
/// <param name="Market">The market filter, or null.</param>
/// <param name="Line">The line filter, or null.</param>
/// <param name="Adjuster">The adjuster filter, or null.</param>
/// <param name="PeriodFrom">The first reported date of the period.</param>
/// <param name="PeriodTo">The last reported date of the period.</param>
public sealed record DashboardFilters(MarketCode? Market, LineOfBusiness? Line, UserRef? Adjuster, DateOnly PeriodFrom, DateOnly PeriodTo);

/// <summary>Workload of the open book (<c>WorkloadDto</c>).</summary>
/// <param name="OpenTotal">Open claims under the filters, the sum of <paramref name="OpenByStatus"/> (LD-33).</param>
/// <param name="OpenByStatus">Every open status, zero included, in lifecycle order.</param>
/// <param name="UnassignedLodged">Lodged claims with no assignee.</param>
/// <param name="FlagCounts">All seven flags, zero included, in flag order.</param>
/// <param name="PerAdjuster">Open and flagged claims per adjuster, in display-name order.</param>
public sealed record Workload(
    int OpenTotal,
    IReadOnlyList<StatusCount> OpenByStatus,
    int UnassignedLodged,
    IReadOnlyList<FlagCount> FlagCounts,
    IReadOnlyList<AdjusterLoad> PerAdjuster);

/// <summary>Open claims in one status (<c>StatusCountDto</c>).</summary>
/// <param name="Status">The status.</param>
/// <param name="Count">The count.</param>
public sealed record StatusCount(ClaimStatus Status, int Count);

/// <summary>Open claims with one flag (<c>FlagCountDto</c>).</summary>
/// <param name="Flag">The flag.</param>
/// <param name="Count">The count.</param>
public sealed record FlagCount(NeedsAttentionFlag Flag, int Count);

/// <summary>One adjuster's open claims (<c>AdjusterLoadDto</c>).</summary>
/// <param name="Adjuster">The adjuster.</param>
/// <param name="Open">Open claims assigned to the adjuster.</param>
/// <param name="Flagged">How many of them carry at least one flag.</param>
public sealed record AdjusterLoad(UserRef Adjuster, int Open, int Flagged);

/// <summary>Ageing of the open book (<c>AgeingDto</c>).</summary>
/// <param name="Buckets">The configured buckets, in order, zero included.</param>
/// <param name="Oldest">The oldest open claim, or null when none is open.</param>
public sealed record Ageing(IReadOnlyList<AgeBucket> Buckets, OldestClaim? Oldest);

/// <summary>One ageing bucket (<c>AgeBucketDto</c>).</summary>
/// <param name="FromDays">The first day of the bucket.</param>
/// <param name="ToDays">The last day of the bucket, or null for the open-ended last bucket.</param>
/// <param name="Count">Open claims in the bucket.</param>
public sealed record AgeBucket(int FromDays, int? ToDays, int Count);

/// <summary>The oldest open claim (<c>OldestClaimDto</c>).</summary>
/// <param name="ClaimNumber">The claim number.</param>
/// <param name="AgeDays">Whole UTC days since the reported date.</param>
public sealed record OldestClaim(ClaimNumber ClaimNumber, int AgeDays);

/// <summary>Service levels (<c>ServiceLevelsDto</c>).</summary>
/// <param name="PickUpWithin48h">Claims picked up within the pick-up hours of their market, of those picked up (period).</param>
/// <param name="PastPickUpDeadline">Open Lodged claims past the pick-up deadline now.</param>
/// <param name="FollowUpsOverdue">Open claims with the follow-up overdue flag.</param>
/// <param name="InOpenBeyondSettlementDays">The IN settlement tile; null unless the market filter is empty or IN.</param>
public sealed record ServiceLevels(
    Rate PickUpWithin48h,
    int PastPickUpDeadline,
    int FollowUpsOverdue,
    InApproximate? InOpenBeyondSettlementDays);

/// <summary>The approximate IN settlement count (<c>InApproximateDto</c>).</summary>
/// <param name="Count">Open IN claims whose days since report exceed the settlement days.</param>
/// <param name="SettlementDays">The configured India settlement days.</param>
public sealed record InApproximate(int Count, int SettlementDays);

/// <summary>A rate with its counts (<c>RateDto</c>).</summary>
/// <param name="Numerator">The numerator.</param>
/// <param name="Denominator">The denominator.</param>
/// <param name="RatePercent">100 × numerator ÷ denominator rounded half away from zero; null when the denominator is 0.</param>
/// <param name="UsesPeriod">Always true: the rate covers claims reported in the period (H46).</param>
public sealed record Rate(int Numerator, int Denominator, int? RatePercent, bool UsesPeriod);

/// <summary>Quality figures (<c>QualityDto</c>).</summary>
/// <param name="ReopenRate">Claims reopened at least once, of claims closed or reopened.</param>
/// <param name="Reopens">Each reopen, newest first.</param>
/// <param name="ReopenTotal">The number of reopens listed.</param>
/// <param name="OutcomeMix">Closed claims by outcome.</param>
/// <param name="AverageDaysToClose">Average days from report to close.</param>
public sealed record Quality(
    Rate ReopenRate,
    IReadOnlyList<ReopenEntry> Reopens,
    int ReopenTotal,
    OutcomeMix OutcomeMix,
    AverageDays AverageDaysToClose);

/// <summary>One reopen (<c>ReopenEntryDto</c>).</summary>
/// <param name="ClaimNumber">The claim number.</param>
/// <param name="ReopenedAt">The instant of the reopen.</param>
/// <param name="Reason">The reason text as typed.</param>
public sealed record ReopenEntry(ClaimNumber ClaimNumber, DateTimeOffset ReopenedAt, string Reason);

/// <summary>Closed claims by outcome (<c>OutcomeMixDto</c>).</summary>
/// <param name="Settled">Settled claims.</param>
/// <param name="Declined">Declined claims.</param>
/// <param name="Withdrawn">Withdrawn claims.</param>
/// <param name="Duplicate">Duplicate claims.</param>
/// <param name="UsesPeriod">Always true.</param>
public sealed record OutcomeMix(int Settled, int Declined, int Withdrawn, int Duplicate, bool UsesPeriod);

/// <summary>Average days to close (<c>AverageDaysDto</c>).</summary>
/// <param name="Days">The average to one decimal; null when <paramref name="Count"/> is 0.</param>
/// <param name="Count">Closed claims in the average.</param>
/// <param name="UsesPeriod">Always true.</param>
public sealed record AverageDays(decimal? Days, int Count, bool UsesPeriod);

/// <summary>One currency's money tile (<c>MoneyTileDto</c>).</summary>
/// <param name="Currency">The currency of every amount.</param>
/// <param name="Outstanding">Headline total outstanding, all markets, lines and cost types of this currency only (LD-33).</param>
/// <param name="Paid">Headline total paid, this currency only.</param>
/// <param name="Incurred">Headline total incurred, this currency only.</param>
/// <param name="Lines">Market, line and cost type figures of the open book.</param>
/// <param name="LineTotals">Per market and line, the sum over cost types (LD-33).</param>
/// <param name="WaitingCount">Payments waiting to be sent.</param>
/// <param name="WaitingAmount">Their net amount.</param>
/// <param name="Failed">Failed payments on claims reported in the period.</param>
public sealed record MoneyTile(
    Currency Currency,
    Money Outstanding,
    Money Paid,
    Money Incurred,
    IReadOnlyList<MoneyLine> Lines,
    IReadOnlyList<MoneyLineTotal> LineTotals,
    int WaitingCount,
    Money WaitingAmount,
    FailedInPeriod Failed);

/// <summary>One market and line of a money tile, summed over cost types (<c>MoneyLineTotalDto</c>).</summary>
/// <param name="Market">The market.</param>
/// <param name="Line">The line of business.</param>
/// <param name="Outstanding">Outstanding over both cost types.</param>
/// <param name="Paid">Paid over both cost types.</param>
/// <param name="Incurred">Incurred over both cost types.</param>
public sealed record MoneyLineTotal(MarketCode Market, LineOfBusiness Line, Money Outstanding, Money Paid, Money Incurred);

/// <summary>One market, line and cost type of a money tile (<c>MoneyLineDto</c>).</summary>
/// <param name="Market">The market.</param>
/// <param name="Line">The line of business.</param>
/// <param name="CostType">The cost type.</param>
/// <param name="Outstanding">Reserve less paid.</param>
/// <param name="Paid">Confirmed payments, net.</param>
/// <param name="Incurred">Paid plus outstanding.</param>
public sealed record MoneyLine(MarketCode Market, LineOfBusiness Line, CostType CostType, Money Outstanding, Money Paid, Money Incurred);

/// <summary>Failed payments in the period (<c>FailedInPeriodDto</c>).</summary>
/// <param name="Count">The count.</param>
/// <param name="UsesPeriod">Always true.</param>
public sealed record FailedInPeriod(int Count, bool UsesPeriod);
