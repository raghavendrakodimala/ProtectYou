using ProtectYou.Api.Claims;
using ProtectYou.Api.Common;
using ProtectYou.Application.Caseload;
using ProtectYou.Domain.SharedKernel;
using DashboardRead = ProtectYou.Application.Caseload.Dashboard;

namespace ProtectYou.Api.Dashboard;

// The S1 dashboard on the wire (design.md API DTOs "Stretch" block, E41; FR-133…FR-138, DOM-93…DOM-98, DOM-103, H40, H46…H48).
// Filters apply to every figure; the period (the claim's reported date, H48) only where a record carries UsesPeriod = true.

/// <summary>The E41 query string: market, line, adjuster and the period (the claim's reported date); the period defaults to the current month.</summary>
/// <param name="Market">A configured market code.</param>
/// <param name="Line">A defined <c>LineOfBusiness</c> name.</param>
/// <param name="AdjusterId">An adjuster's user id.</param>
/// <param name="PeriodFrom">The first reported date (<c>YYYY-MM-DD</c>).</param>
/// <param name="PeriodTo">The last reported date (<c>YYYY-MM-DD</c>).</param>
public sealed record DashboardQuery(string? Market, string? Line, Guid? AdjusterId, DateOnly? PeriodFrom, DateOnly? PeriodTo);

/// <summary>The E41 response.</summary>
/// <param name="AsOf">The instant the query ran.</param>
/// <param name="Filters">The applied filters.</param>
/// <param name="Workload">Open claims today.</param>
/// <param name="Ageing">Open claims by age.</param>
/// <param name="ServiceLevels">Pick-up, deadline and follow-up figures.</param>
/// <param name="Quality">Reopens, outcomes and time to close.</param>
/// <param name="Money">One tile per currency in currency-code order; no grand total.</param>
public sealed record DashboardDto(
    DateTimeOffset AsOf,
    DashboardFiltersDto Filters,
    WorkloadDto Workload,
    AgeingDto Ageing,
    ServiceLevelsDto ServiceLevels,
    QualityDto Quality,
    IReadOnlyList<MoneyTileDto> Money)
{
    /// <summary>Maps the read record field for field.</summary>
    /// <param name="dashboard">The read record.</param>
    /// <param name="currencies">The currency table (minor units).</param>
    /// <returns>The wire record.</returns>
    public static DashboardDto From(DashboardRead dashboard, CurrencyTable currencies)
    {
        ArgumentNullException.ThrowIfNull(dashboard);

        return new DashboardDto(
            dashboard.AsOf,
            DashboardFiltersDto.From(dashboard.Filters),
            WorkloadDto.From(dashboard.Workload),
            AgeingDto.From(dashboard.Ageing),
            ServiceLevelsDto.From(dashboard.ServiceLevels),
            QualityDto.From(dashboard.Quality),
            [.. dashboard.Money.Select(t => MoneyTileDto.From(t, currencies))]);
    }
}

/// <summary>The applied filters, echoed (the period defaults to the current month).</summary>
/// <param name="Market">The market filter, or null.</param>
/// <param name="Line">The line name, or null.</param>
/// <param name="Adjuster">The adjuster filter, or null.</param>
/// <param name="PeriodFrom">The first reported date of the period.</param>
/// <param name="PeriodTo">The last reported date of the period.</param>
public sealed record DashboardFiltersDto(string? Market, string? Line, UserRefDto? Adjuster, DateOnly PeriodFrom, DateOnly PeriodTo)
{
    /// <summary>Maps the read record field for field.</summary>
    /// <param name="filters">The read record.</param>
    /// <returns>The wire record.</returns>
    public static DashboardFiltersDto From(DashboardFilters filters)
    {
        ArgumentNullException.ThrowIfNull(filters);

        return new DashboardFiltersDto(
            filters.Market?.Value,
            filters.Line?.ToString(),
            UserRefDto.FromOrNull(filters.Adjuster),
            filters.PeriodFrom,
            filters.PeriodTo);
    }
}

/// <summary>Workload of the open book (FR-134; no period).</summary>
/// <param name="OpenTotal">Open claims under the filters, the sum of the status counts (LD-33).</param>
/// <param name="OpenByStatus">Every open status, zero included, in lifecycle order.</param>
/// <param name="UnassignedLodged">Lodged claims with no assignee.</param>
/// <param name="FlagCounts">All seven flags, zero included, in flag order.</param>
/// <param name="PerAdjuster">Open and flagged claims per adjuster, in display-name order.</param>
public sealed record WorkloadDto(
    int OpenTotal,
    IReadOnlyList<StatusCountDto> OpenByStatus,
    int UnassignedLodged,
    IReadOnlyList<FlagCountDto> FlagCounts,
    IReadOnlyList<AdjusterLoadDto> PerAdjuster)
{
    /// <summary>Maps the read record field for field.</summary>
    /// <param name="workload">The read record.</param>
    /// <returns>The wire record.</returns>
    public static WorkloadDto From(Workload workload)
    {
        ArgumentNullException.ThrowIfNull(workload);

        return new WorkloadDto(
            workload.OpenTotal,
            [.. workload.OpenByStatus.Select(s => new StatusCountDto(s.Status.ToString(), s.Count))],
            workload.UnassignedLodged,
            [.. workload.FlagCounts.Select(f => new FlagCountDto(f.Flag.ToString(), f.Count))],
            [.. workload.PerAdjuster.Select(a => new AdjusterLoadDto(UserRefDto.From(a.Adjuster), a.Open, a.Flagged))]);
    }
}

/// <summary>Open claims in one status.</summary>
/// <param name="Status">The status name.</param>
/// <param name="Count">The count.</param>
public sealed record StatusCountDto(string Status, int Count);

/// <summary>Open claims with one flag.</summary>
/// <param name="Flag">The flag name.</param>
/// <param name="Count">The count.</param>
public sealed record FlagCountDto(string Flag, int Count);

/// <summary>One adjuster's open claims.</summary>
/// <param name="Adjuster">The adjuster.</param>
/// <param name="Open">Open claims assigned to the adjuster.</param>
/// <param name="Flagged">How many of them carry at least one flag.</param>
public sealed record AdjusterLoadDto(UserRefDto Adjuster, int Open, int Flagged);

/// <summary>Ageing of the open book (FR-135; no period).</summary>
/// <param name="Buckets">The configured buckets, in order, zero included.</param>
/// <param name="Oldest">The oldest open claim, or null when none is open.</param>
public sealed record AgeingDto(IReadOnlyList<AgeBucketDto> Buckets, OldestClaimDto? Oldest)
{
    /// <summary>Maps the read record field for field.</summary>
    /// <param name="ageing">The read record.</param>
    /// <returns>The wire record.</returns>
    public static AgeingDto From(Ageing ageing)
    {
        ArgumentNullException.ThrowIfNull(ageing);

        return new AgeingDto(
            [.. ageing.Buckets.Select(b => new AgeBucketDto(b.FromDays, b.ToDays, b.Count))],
            ageing.Oldest is { } oldest ? new OldestClaimDto(oldest.ClaimNumber.Value, oldest.AgeDays) : null);
    }
}

/// <summary>One ageing bucket.</summary>
/// <param name="FromDays">The first day of the bucket.</param>
/// <param name="ToDays">The last day of the bucket, or null for the open-ended last bucket.</param>
/// <param name="Count">Open claims in the bucket.</param>
public sealed record AgeBucketDto(int FromDays, int? ToDays, int Count);

/// <summary>The oldest open claim.</summary>
/// <param name="ClaimNumber">The claim number.</param>
/// <param name="AgeDays">Whole UTC days since the reported date.</param>
public sealed record OldestClaimDto(string ClaimNumber, int AgeDays);

/// <summary>Service levels (FR-136).</summary>
/// <param name="PickUpWithin48h">Claims reported in the period that were picked up in time, of those picked up.</param>
/// <param name="PastPickUpDeadline">Open Lodged claims past the pick-up deadline now.</param>
/// <param name="FollowUpsOverdue">Open claims with the follow-up overdue flag.</param>
/// <param name="InOpenBeyondSettlementDays">The IN settlement tile; null unless the market filter is empty or IN.</param>
public sealed record ServiceLevelsDto(
    RateDto PickUpWithin48h,
    int PastPickUpDeadline,
    int FollowUpsOverdue,
    InApproximateDto? InOpenBeyondSettlementDays)
{
    /// <summary>Maps the read record field for field.</summary>
    /// <param name="levels">The read record.</param>
    /// <returns>The wire record.</returns>
    public static ServiceLevelsDto From(ServiceLevels levels)
    {
        ArgumentNullException.ThrowIfNull(levels);

        return new ServiceLevelsDto(
            RateDto.From(levels.PickUpWithin48h),
            levels.PastPickUpDeadline,
            levels.FollowUpsOverdue,
            levels.InOpenBeyondSettlementDays is { } inTile ? new InApproximateDto(inTile.Count, inTile.SettlementDays) : null);
    }
}

/// <summary>The approximate IN settlement count (H40).</summary>
/// <param name="Count">Open IN claims whose days since report exceed the settlement days.</param>
/// <param name="SettlementDays">The configured India settlement days.</param>
public sealed record InApproximateDto(int Count, int SettlementDays);

/// <summary>A rate with its counts.</summary>
/// <param name="Numerator">The numerator.</param>
/// <param name="Denominator">The denominator.</param>
/// <param name="RatePercent">100 × numerator ÷ denominator rounded half away from zero; null when the denominator is 0.</param>
/// <param name="UsesPeriod">Always true: the rate covers claims reported in the period.</param>
public sealed record RateDto(int Numerator, int Denominator, int? RatePercent, bool UsesPeriod)
{
    /// <summary>Maps the read record field for field.</summary>
    /// <param name="rate">The read record.</param>
    /// <returns>The wire record.</returns>
    public static RateDto From(Rate rate)
    {
        ArgumentNullException.ThrowIfNull(rate);

        return new RateDto(rate.Numerator, rate.Denominator, rate.RatePercent, rate.UsesPeriod);
    }
}

/// <summary>Quality figures (FR-137, H47).</summary>
/// <param name="ReopenRate">Claims reopened at least once, of claims closed or reopened.</param>
/// <param name="Reopens">Each reopen, newest first.</param>
/// <param name="ReopenTotal">The number of reopens listed.</param>
/// <param name="OutcomeMix">Closed claims by outcome.</param>
/// <param name="AverageDaysToClose">Average days from report to close.</param>
public sealed record QualityDto(
    RateDto ReopenRate,
    IReadOnlyList<ReopenEntryDto> Reopens,
    int ReopenTotal,
    OutcomeMixDto OutcomeMix,
    AverageDaysDto AverageDaysToClose)
{
    /// <summary>Maps the read record field for field.</summary>
    /// <param name="quality">The read record.</param>
    /// <returns>The wire record.</returns>
    public static QualityDto From(Quality quality)
    {
        ArgumentNullException.ThrowIfNull(quality);

        return new QualityDto(
            RateDto.From(quality.ReopenRate),
            [.. quality.Reopens.Select(r => new ReopenEntryDto(r.ClaimNumber.Value, r.ReopenedAt, r.Reason))],
            quality.ReopenTotal,
            new OutcomeMixDto(
                quality.OutcomeMix.Settled,
                quality.OutcomeMix.Declined,
                quality.OutcomeMix.Withdrawn,
                quality.OutcomeMix.Duplicate,
                quality.OutcomeMix.UsesPeriod),
            new AverageDaysDto(quality.AverageDaysToClose.Days, quality.AverageDaysToClose.Count, quality.AverageDaysToClose.UsesPeriod));
    }
}

/// <summary>One reopen with its reason as typed (no categories, H47).</summary>
/// <param name="ClaimNumber">The claim number.</param>
/// <param name="ReopenedAt">The instant of the reopen.</param>
/// <param name="Reason">The reason text.</param>
public sealed record ReopenEntryDto(string ClaimNumber, DateTimeOffset ReopenedAt, string Reason);

/// <summary>Closed claims by outcome.</summary>
/// <param name="Settled">Settled claims.</param>
/// <param name="Declined">Declined claims.</param>
/// <param name="Withdrawn">Withdrawn claims.</param>
/// <param name="Duplicate">Duplicate claims.</param>
/// <param name="UsesPeriod">Always true.</param>
public sealed record OutcomeMixDto(int Settled, int Declined, int Withdrawn, int Duplicate, bool UsesPeriod);

/// <summary>Average days to close.</summary>
/// <param name="Days">The average to one decimal; null when <paramref name="Count"/> is 0.</param>
/// <param name="Count">Closed claims in the average.</param>
/// <param name="UsesPeriod">Always true.</param>
public sealed record AverageDaysDto(decimal? Days, int Count, bool UsesPeriod);

/// <summary>One currency's money tile (FR-138); amounts of different currencies are never added.</summary>
/// <param name="Currency">The currency code.</param>
/// <param name="Outstanding">Headline total outstanding of this currency only (LD-33).</param>
/// <param name="Paid">Headline total paid of this currency only.</param>
/// <param name="Incurred">Headline total incurred of this currency only.</param>
/// <param name="Lines">Market, line and cost type figures of the open book.</param>
/// <param name="LineTotals">Per market and line, the sum over cost types (LD-33).</param>
/// <param name="WaitingCount">Payments waiting to be sent.</param>
/// <param name="WaitingAmount">Their net amount.</param>
/// <param name="Failed">Failed payments on claims reported in the period.</param>
public sealed record MoneyTileDto(
    string Currency,
    MoneyDto Outstanding,
    MoneyDto Paid,
    MoneyDto Incurred,
    IReadOnlyList<MoneyLineDto> Lines,
    IReadOnlyList<MoneyLineTotalDto> LineTotals,
    int WaitingCount,
    MoneyDto WaitingAmount,
    FailedInPeriodDto Failed)
{
    /// <summary>Maps the read record field for field.</summary>
    /// <param name="tile">The read record.</param>
    /// <param name="currencies">The currency table (minor units).</param>
    /// <returns>The wire record.</returns>
    public static MoneyTileDto From(MoneyTile tile, CurrencyTable currencies)
    {
        ArgumentNullException.ThrowIfNull(tile);

        return new MoneyTileDto(
            tile.Currency.Code,
            MoneyDto.From(tile.Outstanding, currencies),
            MoneyDto.From(tile.Paid, currencies),
            MoneyDto.From(tile.Incurred, currencies),
            [.. tile.Lines.Select(l => new MoneyLineDto(
                l.Market.Value,
                l.Line.ToString(),
                l.CostType.ToString(),
                MoneyDto.From(l.Outstanding, currencies),
                MoneyDto.From(l.Paid, currencies),
                MoneyDto.From(l.Incurred, currencies)))],
            [.. tile.LineTotals.Select(t => new MoneyLineTotalDto(
                t.Market.Value,
                t.Line.ToString(),
                MoneyDto.From(t.Outstanding, currencies),
                MoneyDto.From(t.Paid, currencies),
                MoneyDto.From(t.Incurred, currencies)))],
            tile.WaitingCount,
            MoneyDto.From(tile.WaitingAmount, currencies),
            new FailedInPeriodDto(tile.Failed.Count, tile.Failed.UsesPeriod));
    }
}

/// <summary>One market, line and cost type of a money tile.</summary>
/// <param name="Market">The market code.</param>
/// <param name="Line">The line name.</param>
/// <param name="CostType">The cost type name.</param>
/// <param name="Outstanding">Reserve less paid.</param>
/// <param name="Paid">Confirmed payments, net.</param>
/// <param name="Incurred">Paid plus outstanding.</param>
public sealed record MoneyLineDto(string Market, string Line, string CostType, MoneyDto Outstanding, MoneyDto Paid, MoneyDto Incurred);

/// <summary>One market and line of a money tile, summed over cost types (LD-33).</summary>
/// <param name="Market">The market code.</param>
/// <param name="Line">The line name.</param>
/// <param name="Outstanding">Outstanding over both cost types.</param>
/// <param name="Paid">Paid over both cost types.</param>
/// <param name="Incurred">Incurred over both cost types.</param>
public sealed record MoneyLineTotalDto(string Market, string Line, MoneyDto Outstanding, MoneyDto Paid, MoneyDto Incurred);

/// <summary>Failed payments on claims reported in the period.</summary>
/// <param name="Count">The count.</param>
/// <param name="UsesPeriod">Always true.</param>
public sealed record FailedInPeriodDto(int Count, bool UsesPeriod);
