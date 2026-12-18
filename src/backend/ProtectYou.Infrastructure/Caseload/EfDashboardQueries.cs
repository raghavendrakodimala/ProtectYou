using System.Data;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using ProtectYou.Application.Caseload;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Claims.Flags;
using ProtectYou.Domain.Identity;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Persistence;

namespace ProtectYou.Infrastructure.Caseload;

/// <summary>
/// The S1 dashboard query (LLD-6 "S1 dashboard (E41)", FR-133…FR-138, DOM-93…DOM-98, DOM-103, H46…H48): <c>AsNoTracking</c>
/// aggregate projections, one statement per tile group (a fixed number whatever the data), run in one read-only
/// <c>REPEATABLE READ</c> transaction (LD-11) from one clock read. The market, line and adjuster filters apply to every figure;
/// the period (the claim's reported date, H48) only to the period figures (pick-up rate, reopens, outcome mix, average days
/// to close, failed payments). The flags are the Domain's <see cref="FlagRules"/> through <see cref="EfFlagFactsQuery"/>, never
/// SQL written here. Scoped, on the request's <see cref="WorkbenchDbContext"/>.
/// </summary>
/// <param name="context">The request's context.</param>
/// <param name="flagFacts">The flag source (T5.01).</param>
/// <param name="defaults">The business defaults snapshot (pick-up hours, India settlement days, ageing buckets).</param>
/// <param name="time">The clock.</param>
public sealed class EfDashboardQueries(
    WorkbenchDbContext context,
    EfFlagFactsQuery flagFacts,
    IBusinessDefaults defaults,
    TimeProvider time) : IDashboardQueries
{
    /// <summary>The shadow foreign key of payments and reserve movements (the aggregate holds no claim id).</summary>
    private const string ClaimIdProperty = "ClaimId";

    /// <summary>The India market of the "IN open claims 30+ days since report (approximate)" tile (DOM-96, H40).</summary>
    private static readonly MarketCode India = new("IN");

    private static readonly ClaimStatus[] OpenStatuses =
        [ClaimStatus.Lodged, ClaimStatus.InAssessment, ClaimStatus.AwaitingInformation, ClaimStatus.Approved];

    /// <inheritdoc />
    public async Task<Dashboard> GetAsync(DashboardFilter filter, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var now = time.GetUtcNow();
        var statements = Build(filter, now);
        var snapshot = defaults.Current;
        var today = DateOnly.FromDateTime(now.UtcDateTime);

        return await InSnapshotAsync(
            async () =>
            {
                var counts = await statements.Workload.SingleOrDefaultAsync(ct) ?? RawWorkload.Empty;
                var loads = await statements.Loads.ToListAsync(ct);
                var buckets = await statements.Buckets.ToListAsync(ct);
                var oldest = await statements.Oldest.ToListAsync(ct);
                var inCount = statements.InSettlement is { } inQuery ? await inQuery.CountAsync(ct) : (int?)null;
                var pickTotal = await statements.PickedUp.CountAsync(ct);
                var pickWithin = await statements.PickedUpWithinHours.CountAsync(ct);
                var quality = await statements.Quality.SingleOrDefaultAsync(ct) ?? RawQuality.Empty;
                var outcomes = (await statements.Outcomes.ToListAsync(ct)).ToDictionary(o => o.Outcome, o => o.Count);
                var reopens = await statements.Reopens.ToListAsync(ct);
                var average = await statements.Average.SingleOrDefaultAsync(ct) ?? new RawAverage(0, null);
                var exposure = await statements.Exposure.ToListAsync(ct);
                var payments = await statements.Payments.ToListAsync(ct);

                // The names of every adjuster the figures mention, in one statement.
                var userIds = loads.Select(l => l.AssigneeId).Concat([filter.AdjusterId]).OfType<Guid>().Distinct().ToList();
                var users = userIds.Count == 0
                    ? []
                    : await context.Set<User>().AsNoTracking()
                        .Where(u => userIds.Contains(u.Id))
                        .Select(u => new RawUser(u.Id, u.DisplayName))
                        .ToListAsync(ct);
                var names = users.ToDictionary(u => u.Id, u => u.DisplayName);

                return new Dashboard(
                    now,
                    new DashboardFilters(
                        filter.Market,
                        filter.Line,
                        filter.AdjusterId is { } id && names.TryGetValue(id, out var adjusterName) ? new UserRef(id, adjusterName) : null,
                        filter.PeriodFrom,
                        filter.PeriodTo),
                    WorkloadOf(counts, loads, names),
                    AgeingOf(snapshot.AgeingBuckets, buckets, oldest, today),
                    new ServiceLevels(
                        RateOf(pickWithin, pickTotal),
                        counts.PickUpOverdue,
                        counts.FollowUpOverdue,
                        inCount is { } count ? new InApproximate(count, snapshot.InSettlementDays) : null),
                    new Quality(
                        RateOf(quality.Reopened, quality.ClosedOrReopened),
                        [.. reopens.Select(r => new ReopenEntry(r.Number, r.ReopenedAt, r.Reason ?? string.Empty))],
                        reopens.Count,
                        new OutcomeMix(
                            outcomes.GetValueOrDefault(ClosureOutcome.Settled),
                            outcomes.GetValueOrDefault(ClosureOutcome.Declined),
                            outcomes.GetValueOrDefault(ClosureOutcome.Withdrawn),
                            outcomes.GetValueOrDefault(ClosureOutcome.Duplicate),
                            UsesPeriod: true),
                        new AverageDays(
                            average.Count == 0 || average.Days is null ? null : Math.Round((decimal)average.Days.Value, 1, MidpointRounding.AwayFromZero),
                            average.Count,
                            UsesPeriod: true)),
                    MoneyOf(exposure, payments));
            },
            ct);
    }

    /// <summary>Builds every statement of the dashboard, unexecuted (also read by the translation unit test).</summary>
    /// <param name="filter">The filter.</param>
    /// <param name="now">The read's instant.</param>
    /// <returns>The statements.</returns>
    internal DashboardStatements Build(DashboardFilter filter, DateTimeOffset now)
    {
        var snapshot = defaults.Current;
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var rules = new FlagRules(FlagEvaluationContext.Create(now, today, snapshot));
        var periodStart = StartOf(filter.PeriodFrom);
        var periodEnd = StartOf(filter.PeriodTo.AddDays(1));

        var claims = Claims(filter);
        var open = claims.Where(c => c.Status != ClaimStatus.Closed);
        var inPeriod = claims.Where(c => c.ReportedAt >= periodStart && c.ReportedAt < periodEnd);
        var audit = context.Set<AuditEvent>().AsNoTracking();

        var (workload, loads) = WorkloadStatements(open, flagFacts, rules);
        var (buckets, oldest, inSettlement) = AgeingStatements(open, filter, snapshot, today);
        var (picked, pickedWithin, quality, outcomes, reopens, average) = QualityStatements(inPeriod, audit, snapshot);
        var (exposure, payments) = MoneyStatements(open, claims, periodStart, periodEnd);

        return new DashboardStatements(workload, loads, buckets, oldest, inSettlement, picked, pickedWithin, quality, outcomes, reopens, average, exposure, payments);
    }

    /// <summary>Workload: the open book with its flags (no period, H46), and the load per assignee.</summary>
    private static (IQueryable<RawWorkload> Workload, IQueryable<RawLoad> Loads) WorkloadStatements(
        IQueryable<Claim> open, EfFlagFactsQuery flagFacts, FlagRules rules)
    {
        var openFlagged = open.Join(
            flagFacts.Flags(rules),
            c => c.Id,
            f => f.ClaimId,
            (c, f) => new OpenFlagged { Claim = c, Flags = f });
        var workload = openFlagged
            .GroupBy(_ => 1)
            .Select(g => new RawWorkload(
                g.Count(x => x.Claim.Status == ClaimStatus.Lodged),
                g.Count(x => x.Claim.Status == ClaimStatus.InAssessment),
                g.Count(x => x.Claim.Status == ClaimStatus.AwaitingInformation),
                g.Count(x => x.Claim.Status == ClaimStatus.Approved),
                g.Count(x => x.Claim.Status == ClaimStatus.Lodged && x.Claim.AssigneeId == null),
                g.Count(x => x.Flags.FollowUpOverdue),
                g.Count(x => x.Flags.ReplyOwed),
                g.Count(x => x.Flags.PickUpOverdue),
                g.Count(x => x.Flags.CoverageAlert),
                g.Count(x => x.Flags.NoReserveSet),
                g.Count(x => x.Flags.NoFollowUpDate),
                g.Count(x => x.Flags.PaymentNeedsAction)));
        var loads = openFlagged
            .Where(x => x.Claim.AssigneeId != null)
            .GroupBy(x => x.Claim.AssigneeId)
            .Select(g => new RawLoad(g.Key, g.Count(), g.Count(x => x.Flags.IsFlagged)));

        return (workload, loads);
    }

    /// <summary>Ageing of the open book (no period): the buckets, the oldest claim and the IN settlement tile.</summary>
    private static (IQueryable<RawBucket> Buckets, IQueryable<RawOldest> Oldest, IQueryable<Claim>? InSettlement) AgeingStatements(
        IQueryable<Claim> open, DashboardFilter filter, BusinessDefaultsSnapshot snapshot, DateOnly today)
    {
        // Ageing of the open book by reported date (no period): one CASE over the configured buckets.
        var buckets = open
            .GroupBy(BucketOf(snapshot.AgeingBuckets, today))
            .Select(g => new RawBucket(g.Key, g.Count()));
        var oldest = open
            .OrderBy(c => c.ReportedAt)
            .ThenBy(c => c.Id)
            .Select(c => new RawOldest(c.Number, c.ReportedAt))
            .Take(1);

        // The IN tile: only when the market filter is empty or IN; days since report above the settlement days.
        var settlementCutoff = StartOf(today.AddDays(-snapshot.InSettlementDays));
        IQueryable<Claim>? inSettlement = filter.Market is null || filter.Market == India
            ? open.Where(c => c.Market == India && c.ReportedAt < settlementCutoff)
            : null;

        return (buckets, oldest, inSettlement);
    }

    /// <summary>Quality (period): the pick-up rate facts, reopen rate counts, outcome mix, reopens and average days to close.</summary>
    private static (
        IQueryable<PickedClaim> Picked,
        IQueryable<PickedClaim> PickedWithin,
        IQueryable<RawQuality> Quality,
        IQueryable<RawOutcome> Outcomes,
        IQueryable<RawReopen> Reopens,
        IQueryable<RawAverage> Average) QualityStatements(
        IQueryable<Claim> inPeriod, IQueryable<AuditEvent> audit, BusinessDefaultsSnapshot snapshot)
    {
        // Pick-up rate (period): claims with a PickedUp event, the first one within the market's pick-up hours of the report.
        var picked = inPeriod
            .Select(c => new PickedClaim
            {
                Market = c.Market,
                ReportedAt = c.ReportedAt,
                FirstPickUp = audit
                    .Where(a => a.ClaimId == c.Id && a.Type == AuditEventType.PickedUp)
                    .Min(a => (DateTimeOffset?)a.OccurredAt),
            })
            .Where(x => x.FirstPickUp != null);
        var pickedWithin = picked.Where(WithinPickUpHours(snapshot));

        // Quality (period): reopen rate counts and outcome mix in one statement.
        var quality = inPeriod
            .GroupBy(_ => 1)
            .Select(g => new RawQuality(
                g.Count(c => c.Status == ClaimStatus.Closed || c.ReopenCount > 0),
                g.Count(c => c.ReopenCount > 0)));
        var outcomes = inPeriod
            .Where(c => c.Status == ClaimStatus.Closed)
            .GroupBy(c => c.Closure!.Outcome)
            .Select(g => new RawOutcome(g.Key, g.Count()));
        var reopens = audit
            .Where(a => a.Type == AuditEventType.Reopened)
            .Join(inPeriod, a => a.ClaimId, c => c.Id, (a, c) => new ReopenJoin { Number = c.Number, At = a.OccurredAt, Reason = a.Reason, EventId = a.Id })
            .OrderByDescending(x => x.At)
            .ThenByDescending(x => x.EventId)
            .Select(x => new RawReopen(x.Number, x.At, x.Reason));
        var closed = inPeriod
            .Where(c => c.Status == ClaimStatus.Closed)
            .Select(c => new ClosedClaim
            {
                ReportedAt = c.ReportedAt,
                ClosedAt = audit
                    .Where(a => a.ClaimId == c.Id && a.Type == AuditEventType.Closed)
                    .Max(a => (DateTimeOffset?)a.OccurredAt),
            })
            .Where(x => x.ClosedAt != null);
        var average = closed
            .GroupBy(_ => 1)
            .Select(g => new RawAverage(g.Count(), g.Average(x => (x.ClosedAt!.Value - x.ReportedAt).TotalDays)));

        return (picked, pickedWithin, quality, outcomes, reopens, average);
    }

    /// <summary>Money: the open book's exposure, and the payments waiting to be sent and failed in the period.</summary>
    private (IQueryable<RawExposure> Exposure, IQueryable<RawPayments> Payments) MoneyStatements(
        IQueryable<Claim> open, IQueryable<Claim> claims, DateTimeOffset periodStart, DateTimeOffset periodEnd)
    {
        // The open book per currency, market and line (reserve and paid per cost type, no period), then the
        // payments waiting to be sent and the failed payments of claims reported in the period.
        var exposure = open
            .Select(c => new MoneyCandidate
            {
                Claim = c,
                IndemnityReserve = context.Set<ReserveMovement>()
                    .Where(m => EF.Property<Guid>(m, ClaimIdProperty) == c.Id && m.CostType == CostType.Indemnity)
                    .Sum(m => (decimal?)m.Delta.Amount) ?? 0m,
                ExpenseReserve = context.Set<ReserveMovement>()
                    .Where(m => EF.Property<Guid>(m, ClaimIdProperty) == c.Id && m.CostType == CostType.Expense)
                    .Sum(m => (decimal?)m.Delta.Amount) ?? 0m,
                IndemnityPaid = context.Set<Payment>()
                    .Where(p => EF.Property<Guid>(p, ClaimIdProperty) == c.Id
                        && p.CostType == CostType.Indemnity && p.Status == PaymentStatus.Confirmed)
                    .Sum(p => (decimal?)p.Net.Amount) ?? 0m,
                ExpensePaid = context.Set<Payment>()
                    .Where(p => EF.Property<Guid>(p, ClaimIdProperty) == c.Id
                        && p.CostType == CostType.Expense && p.Status == PaymentStatus.Confirmed)
                    .Sum(p => (decimal?)p.Net.Amount) ?? 0m,
            })
            .GroupBy(x => new { x.Claim.Currency, x.Claim.Market, x.Claim.Line })
            .Select(g => new RawExposure(
                g.Key.Currency,
                g.Key.Market,
                g.Key.Line,
                g.Sum(x => x.IndemnityReserve),
                g.Sum(x => x.IndemnityPaid),
                g.Sum(x => x.ExpenseReserve),
                g.Sum(x => x.ExpensePaid)));
        var payments = context.Set<Payment>().AsNoTracking()
            .Where(p => p.Status == PaymentStatus.Requested || p.Status == PaymentStatus.Failed)
            .Join(
                claims,
                p => EF.Property<Guid>(p, ClaimIdProperty),
                c => c.Id,
                (p, c) => new PaymentFact { Currency = c.Currency, Status = p.Status, Net = p.Net.Amount, ClaimReportedAt = c.ReportedAt })
            .GroupBy(x => x.Currency)
            .Select(g => new RawPayments(
                g.Key,
                g.Count(x => x.Status == PaymentStatus.Requested),
                g.Sum(x => x.Status == PaymentStatus.Requested ? x.Net : 0m),
                g.Count(x => x.Status == PaymentStatus.Failed && x.ClaimReportedAt >= periodStart && x.ClaimReportedAt < periodEnd)));

        return (exposure, payments);
    }

    /// <summary>The claims of the market, line and adjuster filters (they apply to every figure).</summary>
    private IQueryable<Claim> Claims(DashboardFilter filter)
    {
        var set = context.Set<Claim>().AsNoTracking();
        if (filter.Market is { } market)
        {
            set = set.Where(c => c.Market == market);
        }

        if (filter.Line is { } line)
        {
            set = set.Where(c => c.Line == line);
        }

        if (filter.AdjusterId is { } adjuster)
        {
            set = set.Where(c => c.AssigneeId == adjuster);
        }

        return set;
    }

    /// <summary>The first instant (UTC) of a calendar date.</summary>
    private static DateTimeOffset StartOf(DateOnly date) => new(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    /// <summary>A value as a member access on a closure, which EF Core turns into a query parameter.</summary>
    private static Expression Captured<T>(T value)
    {
        Expression<Func<T>> capture = () => value;
        return capture.Body;
    }

    /// <summary>
    /// The bucket index of a claim as one <c>CASE</c>: the youngest bucket is tested first, and a claim older than every
    /// bounded bucket falls into the last (open-ended) one. Age is whole UTC days from the reported date (<see cref="ClaimAge"/>),
    /// so "age at most N days" is "reported on or after the start of (today minus N days)".
    /// </summary>
    private static Expression<Func<Claim, int>> BucketOf(IReadOnlyList<AgeingBucket> buckets, DateOnly today)
    {
        var claim = Expression.Parameter(typeof(Claim), "c");
        var reportedAt = Expression.Property(claim, nameof(Claim.ReportedAt));
        Expression index = Expression.Constant(Math.Max(0, buckets.Count - 1));
        for (var i = buckets.Count - 2; i >= 0; i--)
        {
            var lower = StartOf(today.AddDays(-buckets[i].ToDays!.Value));
            index = Expression.Condition(
                Expression.GreaterThanOrEqual(reportedAt, Captured(lower)),
                Expression.Constant(i),
                index);
        }

        return Expression.Lambda<Func<Claim, int>>(index, claim);
    }

    /// <summary>
    /// "First pick-up within the market's pick-up hours of the report" as one predicate; the hours are the market's
    /// <c>PickUpOverdueHours</c> (flag (c), 48 by default), chosen by a <c>CASE</c> over the configured markets.
    /// </summary>
    private static Expression<Func<PickedClaim, bool>> WithinPickUpHours(BusinessDefaultsSnapshot snapshot)
    {
        var claim = Expression.Parameter(typeof(PickedClaim), "x");
        var market = Expression.Property(claim, nameof(PickedClaim.Market));
        Expression hours = Expression.Constant(0d);
        foreach (var (code, defaultsOfMarket) in snapshot.Markets.OrderByDescending(m => m.Key.Value, StringComparer.Ordinal))
        {
            hours = Expression.Condition(
                Expression.Equal(market, Captured(code)),
                Captured((double)defaultsOfMarket.PickUpOverdueHours),
                hours);
        }

        var reportedAt = Expression.Property(claim, nameof(PickedClaim.ReportedAt));
        var deadline = Expression.Call(reportedAt, typeof(DateTimeOffset).GetMethod(nameof(DateTimeOffset.AddHours))!, hours);
        var firstPickUp = Expression.Property(Expression.Property(claim, nameof(PickedClaim.FirstPickUp)), nameof(Nullable<DateTimeOffset>.Value));
        return Expression.Lambda<Func<PickedClaim, bool>>(Expression.LessThanOrEqual(firstPickUp, deadline), claim);
    }

    private static Rate RateOf(int numerator, int denominator) =>
        new(
            numerator,
            denominator,
            denominator == 0 ? null : (int)Math.Round(100m * numerator / denominator, 0, MidpointRounding.AwayFromZero),
            UsesPeriod: true);

    private static Workload WorkloadOf(RawWorkload counts, List<RawLoad> loads, Dictionary<Guid, string> names)
    {
        var byStatus = new Dictionary<ClaimStatus, int>
        {
            [ClaimStatus.Lodged] = counts.Lodged,
            [ClaimStatus.InAssessment] = counts.InAssessment,
            [ClaimStatus.AwaitingInformation] = counts.AwaitingInformation,
            [ClaimStatus.Approved] = counts.Approved,
        };
        var byFlag = new Dictionary<NeedsAttentionFlag, int>
        {
            [NeedsAttentionFlag.FollowUpOverdue] = counts.FollowUpOverdue,
            [NeedsAttentionFlag.ReplyOwed] = counts.ReplyOwed,
            [NeedsAttentionFlag.PickUpOverdue] = counts.PickUpOverdue,
            [NeedsAttentionFlag.CoverageAlert] = counts.CoverageAlert,
            [NeedsAttentionFlag.NoReserveSet] = counts.NoReserveSet,
            [NeedsAttentionFlag.NoFollowUpDate] = counts.NoFollowUpDate,
            [NeedsAttentionFlag.PaymentNeedsAction] = counts.PaymentNeedsAction,
        };
        return new Workload(
            OpenStatuses.Sum(s => byStatus[s]),
            [.. OpenStatuses.Select(s => new StatusCount(s, byStatus[s]))],
            counts.UnassignedLodged,
            [.. Enum.GetValues<NeedsAttentionFlag>().Select(f => new FlagCount(f, byFlag[f]))],
            [.. loads
                .Where(l => l.AssigneeId is { } id && names.ContainsKey(id))
                .Select(l => new AdjusterLoad(new UserRef(l.AssigneeId!.Value, names[l.AssigneeId.Value]), l.Open, l.Flagged))
                .OrderBy(l => l.Adjuster.DisplayName, StringComparer.Ordinal)
                .ThenBy(l => l.Adjuster.Id)]);
    }

    private static Ageing AgeingOf(IReadOnlyList<AgeingBucket> configured, List<RawBucket> buckets, List<RawOldest> oldest, DateOnly today) =>
        new(
            [.. configured.Select((b, i) => new AgeBucket(b.FromDays, b.ToDays, buckets.Where(x => x.Index == i).Sum(x => x.Count)))],
            oldest.Count == 0 ? null : new OldestClaim(oldest[0].Number, ClaimAge.Days(oldest[0].ReportedAt, today)));

    /// <summary>One tile per currency in currency-code order, each line market, then line, then cost type (Indemnity first).</summary>
    private static List<MoneyTile> MoneyOf(List<RawExposure> exposure, List<RawPayments> payments)
    {
        var currencies = exposure.Select(e => e.Currency).Concat(payments.Select(p => p.Currency))
            .GroupBy(c => c.Code, StringComparer.Ordinal)
            .Select(g => g.First())
            .OrderBy(c => c.Code, StringComparer.Ordinal);
        return [.. currencies.Select(currency =>
        {
            var zero = Money.Zero(currency);
            var lines = exposure
                .Where(e => e.Currency.Code == currency.Code)
                .OrderBy(e => e.Market.Value, StringComparer.Ordinal)
                .ThenBy(e => e.Line)
                .SelectMany(e => new[]
                {
                    Line(e, CostType.Indemnity, new CostTypeBalance(new Money(e.IndemnityReserve, currency), new Money(e.IndemnityPaid, currency), zero)),
                    Line(e, CostType.Expense, new CostTypeBalance(new Money(e.ExpenseReserve, currency), new Money(e.ExpensePaid, currency), zero)),
                })
                .ToList();
            var lineTotals = lines
                .GroupBy(l => (l.Market.Value, l.Line))
                .Select(g => new MoneyLineTotal(
                    g.First().Market,
                    g.Key.Line,
                    g.Aggregate(zero, (sum, l) => sum.Add(l.Outstanding)),
                    g.Aggregate(zero, (sum, l) => sum.Add(l.Paid)),
                    g.Aggregate(zero, (sum, l) => sum.Add(l.Incurred))))
                .ToList();
            var paymentRow = payments.FirstOrDefault(p => p.Currency.Code == currency.Code);
            return new MoneyTile(
                currency,
                lines.Aggregate(zero, (sum, l) => sum.Add(l.Outstanding)),
                lines.Aggregate(zero, (sum, l) => sum.Add(l.Paid)),
                lines.Aggregate(zero, (sum, l) => sum.Add(l.Incurred)),
                lines,
                lineTotals,
                paymentRow?.WaitingCount ?? 0,
                new Money(paymentRow?.WaitingAmount ?? 0m, currency),
                new FailedInPeriod(paymentRow?.FailedInPeriod ?? 0, UsesPeriod: true));
        })];
    }

    private static MoneyLine Line(RawExposure e, CostType costType, CostTypeBalance balance) =>
        new(e.Market, e.Line, costType, balance.Outstanding, balance.Paid, balance.Incurred);

    /// <summary>Runs <paramref name="body"/> in one read-only <c>REPEATABLE READ</c> transaction (LD-11, SA-03).</summary>
    private async Task<T> InSnapshotAsync<T>(Func<Task<T>> body, CancellationToken ct)
    {
        if (context.Database.CurrentTransaction is not null)
        {
            throw new InvalidOperationException("The dashboard query opens its own snapshot and never runs inside another transaction.");
        }

        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var result = await body();
        await transaction.CommitAsync(ct);
        return result;
    }

    /// <summary>Every statement of one dashboard read, unexecuted.</summary>
    /// <param name="Workload">Counts of the open book by status and flag.</param>
    /// <param name="Loads">Open and flagged claims per assignee.</param>
    /// <param name="Buckets">Open claims per ageing bucket index.</param>
    /// <param name="Oldest">The oldest open claim.</param>
    /// <param name="InSettlement">Open IN claims beyond the settlement days; null when the market filter excludes IN.</param>
    /// <param name="PickedUp">Claims reported in the period that have been picked up.</param>
    /// <param name="PickedUpWithinHours">Those whose first pick-up was within their market's pick-up hours of the report.</param>
    /// <param name="Quality">Claims closed or reopened, and claims reopened, of those reported in the period.</param>
    /// <param name="Outcomes">Closed claims of the period by outcome.</param>
    /// <param name="Reopens">Each reopen of a claim reported in the period, newest first.</param>
    /// <param name="Average">Closed claims of the period and their average days to close.</param>
    /// <param name="Exposure">Reserve and paid of the open book per currency, market and line.</param>
    /// <param name="Payments">Waiting and failed payments per currency.</param>
    internal sealed record DashboardStatements(
        IQueryable<RawWorkload> Workload,
        IQueryable<RawLoad> Loads,
        IQueryable<RawBucket> Buckets,
        IQueryable<RawOldest> Oldest,
        IQueryable<Claim>? InSettlement,
        IQueryable<PickedClaim> PickedUp,
        IQueryable<PickedClaim> PickedUpWithinHours,
        IQueryable<RawQuality> Quality,
        IQueryable<RawOutcome> Outcomes,
        IQueryable<RawReopen> Reopens,
        IQueryable<RawAverage> Average,
        IQueryable<RawExposure> Exposure,
        IQueryable<RawPayments> Payments)
    {
        /// <summary>The statements by name, in execution order.</summary>
        internal IEnumerable<(string Name, IQueryable Query)> All()
        {
            yield return (nameof(Workload), Workload);
            yield return (nameof(Loads), Loads);
            yield return (nameof(Buckets), Buckets);
            yield return (nameof(Oldest), Oldest);
            if (InSettlement is not null)
            {
                yield return (nameof(InSettlement), InSettlement);
            }

            yield return (nameof(PickedUp), PickedUp);
            yield return (nameof(PickedUpWithinHours), PickedUpWithinHours);
            yield return (nameof(Quality), Quality);
            yield return (nameof(Outcomes), Outcomes);
            yield return (nameof(Reopens), Reopens);
            yield return (nameof(Average), Average);
            yield return (nameof(Exposure), Exposure);
            yield return (nameof(Payments), Payments);
        }
    }

    /// <summary>An open claim with its flags (initialiser-built, so EF Core can filter and group on its members).</summary>
    private sealed class OpenFlagged
    {
        public required Claim Claim { get; init; }

        public required ClaimFlags Flags { get; init; }
    }

    /// <summary>A claim with its first pick-up instant.</summary>
    internal sealed class PickedClaim
    {
        public required MarketCode Market { get; init; }

        public required DateTimeOffset ReportedAt { get; init; }

        public required DateTimeOffset? FirstPickUp { get; init; }
    }

    /// <summary>A closed claim with its closed instant.</summary>
    private sealed class ClosedClaim
    {
        public required DateTimeOffset ReportedAt { get; init; }

        public required DateTimeOffset? ClosedAt { get; init; }
    }

    /// <summary>A reopen event with its claim number.</summary>
    private sealed class ReopenJoin
    {
        public required ClaimNumber Number { get; init; }

        public required DateTimeOffset At { get; init; }

        public required string? Reason { get; init; }

        public required Guid EventId { get; init; }
    }

    /// <summary>An open claim with its reserve and paid sums per cost type.</summary>
    private sealed class MoneyCandidate
    {
        public required Claim Claim { get; init; }

        public required decimal IndemnityReserve { get; init; }

        public required decimal ExpenseReserve { get; init; }

        public required decimal IndemnityPaid { get; init; }

        public required decimal ExpensePaid { get; init; }
    }

    /// <summary>A waiting or failed payment with its claim's currency and reported instant.</summary>
    private sealed class PaymentFact
    {
        public required Currency Currency { get; init; }

        public required PaymentStatus Status { get; init; }

        public required decimal Net { get; init; }

        public required DateTimeOffset ClaimReportedAt { get; init; }
    }

    /// <summary>The workload counts as the database returns them.</summary>
    internal sealed record RawWorkload(
        int Lodged,
        int InAssessment,
        int AwaitingInformation,
        int Approved,
        int UnassignedLodged,
        int FollowUpOverdue,
        int ReplyOwed,
        int PickUpOverdue,
        int CoverageAlert,
        int NoReserveSet,
        int NoFollowUpDate,
        int PaymentNeedsAction)
    {
        /// <summary>No open claim.</summary>
        internal static RawWorkload Empty { get; } = new(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
    }

    /// <summary>One assignee's open and flagged counts.</summary>
    internal sealed record RawLoad(Guid? AssigneeId, int Open, int Flagged);

    /// <summary>One ageing bucket index with its count.</summary>
    internal sealed record RawBucket(int Index, int Count);

    /// <summary>The oldest open claim as the database returns it.</summary>
    internal sealed record RawOldest(ClaimNumber Number, DateTimeOffset ReportedAt);

    /// <summary>The period quality counts as the database returns them.</summary>
    internal sealed record RawQuality(int ClosedOrReopened, int Reopened)
    {
        /// <summary>No claim in the period.</summary>
        internal static RawQuality Empty { get; } = new(0, 0);
    }

    /// <summary>Closed claims of one outcome.</summary>
    internal sealed record RawOutcome(ClosureOutcome Outcome, int Count);

    /// <summary>One reopen as the database returns it.</summary>
    internal sealed record RawReopen(ClaimNumber Number, DateTimeOffset ReopenedAt, string? Reason);

    /// <summary>The closed claims of the period and their average days to close.</summary>
    internal sealed record RawAverage(int Count, double? Days);

    /// <summary>One currency, market and line's reserve and paid sums.</summary>
    internal sealed record RawExposure(
        Currency Currency,
        MarketCode Market,
        LineOfBusiness Line,
        decimal IndemnityReserve,
        decimal IndemnityPaid,
        decimal ExpenseReserve,
        decimal ExpensePaid);

    /// <summary>One currency's waiting and failed payments.</summary>
    internal sealed record RawPayments(Currency Currency, int WaitingCount, decimal WaitingAmount, int FailedInPeriod);

    /// <summary>A user's name.</summary>
    private sealed record RawUser(Guid Id, string DisplayName);
}
