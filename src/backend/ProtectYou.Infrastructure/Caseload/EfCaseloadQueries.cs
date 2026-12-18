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
/// The caseload list queries (LLD-6, LD-11, SA-03): <c>AsNoTracking</c> projections, no aggregate loaded, no N+1. Each
/// list runs its fixed statements (rows, count, per-currency totals) in one read-only <c>REPEATABLE READ</c> transaction it
/// opens itself, reads the clock once, builds one <see cref="FlagEvaluationContext"/> from that instant and uses it as
/// <c>AsOf</c>. The flags come from the Domain's <see cref="FlagRules"/> through <see cref="EfFlagFactsQuery"/> (T5.01), never
/// from SQL written here. Scoped, on the request's <see cref="WorkbenchDbContext"/> (design.md "Read snapshots and
/// transactions" (c), (d)).
/// </summary>
/// <param name="context">The request's context.</param>
/// <param name="flagFacts">The flag source (T5.01): its <c>Flags(rules)</c> member, an Infrastructure member that is not on the Application port (design.md "Flag composition rule").</param>
/// <param name="defaults">The business defaults snapshot, for the per-market flag cut-offs.</param>
/// <param name="time">The clock.</param>
public sealed class EfCaseloadQueries(
    WorkbenchDbContext context,
    EfFlagFactsQuery flagFacts,
    IBusinessDefaults defaults,
    TimeProvider time) : ICaseloadQueries
{
    /// <summary>The shadow foreign key of payments and reserve movements (the aggregate holds no claim id).</summary>
    private const string ClaimIdProperty = "ClaimId";

    /// <inheritdoc />
    public async Task<Page<CaseloadRow>> GetMineAsync(Guid adjusterId, CaseloadFilter filter, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var read = StartRead();
        var set = Candidates(read.Rules)
            .Where(x => x.Claim.AssigneeId == adjusterId && (x.Claim.Status != ClaimStatus.Closed || x.Flags.ReplyOwed));
        if (filter.Status is { } status)
        {
            set = set.Where(x => x.Claim.Status == status);
        }

        if (filter.Market is { } market)
        {
            set = set.Where(x => x.Claim.Market == market);
        }

        // FR-13: flagged first; follow-up date ascending with nulls last inside each group; reported ascending.
        var ordered = set
            .OrderByDescending(x => x.Flags.IsFlagged)
            .ThenBy(x => x.Claim.FollowUpDate == null)
            .ThenBy(x => x.Claim.FollowUpDate)
            .ThenBy(x => x.Claim.ReportedAt)
            .ThenBy(x => x.Claim.Id);
        return await CaseloadPageAsync(set, ordered, filter.Page, filter.PageSize, read, ct);
    }

    /// <inheritdoc />
    public async Task<Page<CaseloadRow>> GetUnassignedAsync(UnassignedFilter filter, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var read = StartRead();
        var set = Candidates(read.Rules)
            .Where(x => x.Claim.Status == ClaimStatus.Lodged && x.Claim.AssigneeId == null);
        if (filter.Market is { } market)
        {
            set = set.Where(x => x.Claim.Market == market);
        }

        // FR-09: reported ascending.
        var ordered = set.OrderBy(x => x.Claim.ReportedAt).ThenBy(x => x.Claim.Id);
        return await CaseloadPageAsync(set, ordered, filter.Page, filter.PageSize, read, ct);
    }

    /// <inheritdoc />
    public async Task<Page<OpenClaimRow>> GetOpenAsync(OpenClaimsFilter filter, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var read = StartRead();
        var set = OpenSet(read.Rules, filter.Status, filter.Market, filter.AssigneeId);

        // FR-13, as E06: flagged first; follow-up date ascending with nulls last inside each group; reported ascending.
        var ordered = set
            .OrderByDescending(x => x.Flags.IsFlagged)
            .ThenBy(x => x.Claim.FollowUpDate == null)
            .ThenBy(x => x.Claim.FollowUpDate)
            .ThenBy(x => x.Claim.ReportedAt)
            .ThenBy(x => x.Claim.Id);
        return await OpenPageAsync(set, ordered, filter.Page, filter.PageSize, read, ct);
    }

    /// <inheritdoc />
    public async Task<OpenSummary> GetOpenSummaryAsync(OpenSummaryFilter filter, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var read = StartRead();
        var set = OpenSet(read.Rules, filter.Status, filter.Market, filter.AssigneeId);
        return await InSnapshotAsync(
            async () =>
            {
                // One statement for every count (the set is one group), one for the exposure per currency, market and line.
                var counts = await set
                    .GroupBy(_ => 1)
                    .Select(g => new RawCounts(
                        g.Count(),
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
                        g.Count(x => x.Flags.PaymentNeedsAction)))
                    .SingleOrDefaultAsync(ct) ?? new RawCounts(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
                var groups = await set
                    .GroupBy(x => new { x.Claim.Currency, x.Claim.Market, x.Claim.Line })
                    .Select(g => new RawExposure(
                        g.Key.Currency,
                        g.Key.Market,
                        g.Key.Line,
                        g.Sum(x => x.IndemnityReserve),
                        g.Sum(x => x.IndemnityPaid),
                        g.Sum(x => x.ExpenseReserve),
                        g.Sum(x => x.ExpensePaid)))
                    .ToListAsync(ct);

                return new OpenSummary(
                    read.Now,
                    Exposure(groups),
                    new Dictionary<ClaimStatus, int>
                    {
                        [ClaimStatus.Lodged] = counts.Lodged,
                        [ClaimStatus.InAssessment] = counts.InAssessment,
                        [ClaimStatus.AwaitingInformation] = counts.AwaitingInformation,
                        [ClaimStatus.Approved] = counts.Approved,
                    },
                    new Dictionary<NeedsAttentionFlag, int>
                    {
                        [NeedsAttentionFlag.FollowUpOverdue] = counts.FollowUpOverdue,
                        [NeedsAttentionFlag.ReplyOwed] = counts.ReplyOwed,
                        [NeedsAttentionFlag.PickUpOverdue] = counts.PickUpOverdue,
                        [NeedsAttentionFlag.CoverageAlert] = counts.CoverageAlert,
                        [NeedsAttentionFlag.NoReserveSet] = counts.NoReserveSet,
                        [NeedsAttentionFlag.NoFollowUpDate] = counts.NoFollowUpDate,
                        [NeedsAttentionFlag.PaymentNeedsAction] = counts.PaymentNeedsAction,
                    },
                    counts.UnassignedLodged,
                    counts.Open);
            },
            ct);
    }

    /// <summary>Currency, then market, then line (HLD-6.7); every sum is of one currency, made with <see cref="Money"/> in C#.</summary>
    private static List<CurrencyExposure> Exposure(List<RawExposure> groups) =>
        [.. groups
            .GroupBy(g => g.Currency.Code, StringComparer.Ordinal)
            .OrderBy(byCurrency => byCurrency.Key, StringComparer.Ordinal)
            .Select(byCurrency =>
            {
                var currency = byCurrency.First().Currency;
                var lines = byCurrency
                    .OrderBy(g => g.Market.Value, StringComparer.Ordinal)
                    .ThenBy(g => g.Line)
                    .Select(g =>
                    {
                        // The Domain's own balance rules: outstanding = reserve - paid, incurred = paid + outstanding.
                        var zero = Money.Zero(currency);
                        var indemnity = new CostTypeBalance(new Money(g.IndemnityReserve, currency), new Money(g.IndemnityPaid, currency), zero);
                        var expense = new CostTypeBalance(new Money(g.ExpenseReserve, currency), new Money(g.ExpensePaid, currency), zero);
                        return new ExposureLine(
                            g.Market,
                            g.Line,
                            indemnity.Outstanding,
                            expense.Outstanding,
                            indemnity.Outstanding.Add(expense.Outstanding),
                            indemnity.Incurred,
                            expense.Incurred,
                            indemnity.Incurred.Add(expense.Incurred));
                    })
                    .ToList();
                var zeroMoney = Money.Zero(currency);
                Money Sum(Func<ExposureLine, Money> pick) => lines.Aggregate(zeroMoney, (sum, line) => sum.Add(pick(line)));
                return new CurrencyExposure(
                    currency,
                    lines,
                    Sum(l => l.IndemnityOutstanding),
                    Sum(l => l.ExpenseOutstanding),
                    Sum(l => l.TotalOutstanding),
                    Sum(l => l.IndemnityIncurred),
                    Sum(l => l.ExpenseIncurred),
                    Sum(l => l.TotalIncurred));
            })];

    /// <summary>Every open claim of the E08 and E09 filters.</summary>
    private IQueryable<Candidate> OpenSet(FlagRules rules, ClaimStatus? status, MarketCode? market, Guid? assigneeId)
    {
        var set = Candidates(rules).Where(x => x.Claim.Status != ClaimStatus.Closed);
        if (status is { } s)
        {
            set = set.Where(x => x.Claim.Status == s);
        }

        if (market is { } m)
        {
            set = set.Where(x => x.Claim.Market == m);
        }

        if (assigneeId is { } a)
        {
            set = set.Where(x => x.Claim.AssigneeId == a);
        }

        return set;
    }

    /// <inheritdoc />
    public async Task<Page<ClosedClaimRow>> GetClosedAsync(ClosedClaimsFilter filter, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var read = StartRead();
        var set = Candidates(read.Rules).Where(x => x.Claim.Status == ClaimStatus.Closed);
        if (filter.Market is { } market)
        {
            set = set.Where(x => x.Claim.Market == market);
        }

        // FR-10: the instant of the claim's latest Closed audit event, newest first (a closure exists only while Closed).
        var ordered = set
            .OrderByDescending(x => context.Set<AuditEvent>()
                .Where(a => a.ClaimId == x.Claim.Id && a.Type == AuditEventType.Closed)
                .Max(a => (DateTimeOffset?)a.OccurredAt))
            .ThenBy(x => x.Claim.Id);
        var skip = Skip(filter.Page, filter.PageSize);
        return await InSnapshotAsync(
            async () =>
            {
                var raw = await ordered
                    .Skip(skip)
                    .Take(filter.PageSize)
                    .Select(x => new RawClosedRow(
                        new RawRow(
                            x.Claim.Number,
                            x.Claim.Claimant.Name,
                            x.Claim.Status,
                            x.Claim.Market,
                            x.Claim.Line,
                            x.Claim.Currency,
                            x.Claim.ReportedAt,
                            x.Claim.FollowUpDate,
                            x.Flags.FollowUpOverdue,
                            x.Flags.ReplyOwed,
                            x.Flags.PickUpOverdue,
                            x.Flags.CoverageAlert,
                            x.Flags.NoReserveSet,
                            x.Flags.NoFollowUpDate,
                            x.Flags.PaymentNeedsAction,
                            0m,
                            0m),
                        x.Claim.Closure!.Outcome,
                        x.Claim.Closure!.DeclineReason,
                        context.Set<AuditEvent>()
                            .Where(a => a.ClaimId == x.Claim.Id && a.Type == AuditEventType.Closed)
                            .Max(a => (DateTimeOffset?)a.OccurredAt),
                        x.IndemnityPaid,
                        x.ExpensePaid))
                    .ToListAsync(ct);
                var count = await set.CountAsync(ct);
                var rows = raw.Select(r => new ClosedClaimRow(
                    r.Row.Number,
                    r.Row.ClaimantName,
                    r.Row.Market,
                    r.Row.Line,
                    r.Outcome,
                    r.DeclineReason,
                    r.ClosedAt ?? throw new InvalidOperationException("A closed claim has a Closed audit event."),
                    new Money(r.IndemnityPaid, r.Row.Currency),
                    new Money(r.ExpensePaid, r.Row.Currency),
                    FlagList(r.Row))).ToList();
                return new Page<ClosedClaimRow>(rows, filter.Page, filter.PageSize, count, read.Now, null);
            },
            ct);
    }

    /// <summary>The single clock read of a list, the day it falls on, and the flag rules built from both.</summary>
    private ReadMoment StartRead()
    {
        var now = time.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var rules = new FlagRules(FlagEvaluationContext.Create(now, today, defaults.Current));
        return new ReadMoment(now, today, rules);
    }

    /// <summary>Every claim with its flags and its reserve and paid figures per cost type, as one composable query.</summary>
    private IQueryable<Candidate> Candidates(FlagRules rules) =>
        context.Set<Claim>().AsNoTracking()
            .Join(
                flagFacts.Flags(rules),
                c => c.Id,
                f => f.ClaimId,
                (c, f) => new Candidate
                {
                    Claim = c,
                    Flags = f,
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
                });

    /// <summary>The E06 and E07 page: rows, count and per-currency outstanding totals in one snapshot (LD-11).</summary>
    private Task<Page<CaseloadRow>> CaseloadPageAsync(
        IQueryable<Candidate> set,
        IOrderedQueryable<Candidate> ordered,
        int page,
        int pageSize,
        ReadMoment read,
        CancellationToken ct) =>
        PageAsync(
            set,
            ordered,
            x => new RawRow(
                x.Claim.Number,
                x.Claim.Claimant.Name,
                x.Claim.Status,
                x.Claim.Market,
                x.Claim.Line,
                x.Claim.Currency,
                x.Claim.ReportedAt,
                x.Claim.FollowUpDate,
                x.Flags.FollowUpOverdue,
                x.Flags.ReplyOwed,
                x.Flags.PickUpOverdue,
                x.Flags.CoverageAlert,
                x.Flags.NoReserveSet,
                x.Flags.NoFollowUpDate,
                x.Flags.PaymentNeedsAction,
                x.IndemnityReserve - x.IndemnityPaid,
                x.ExpenseReserve - x.ExpensePaid),
            r => new CaseloadRow(
                r.Number,
                r.ClaimantName,
                r.Status,
                r.Market,
                r.Line,
                FlagList(r),
                ClaimAge.Days(r.ReportedAt, read.Today),
                r.FollowUpDate,
                new Money(r.IndemnityOutstanding + r.ExpenseOutstanding, r.Currency)),
            splitTotals: false,
            page,
            pageSize,
            read,
            ct);

    /// <summary>The E08 page: rows, count and per-currency Indemnity, Expense and total outstanding in one snapshot (LD-11).</summary>
    private Task<Page<OpenClaimRow>> OpenPageAsync(
        IQueryable<Candidate> set,
        IOrderedQueryable<Candidate> ordered,
        int page,
        int pageSize,
        ReadMoment read,
        CancellationToken ct) =>
        PageAsync(
            set,
            ordered,
            x => new RawOpenRow(
                new RawRow(
                    x.Claim.Number,
                    x.Claim.Claimant.Name,
                    x.Claim.Status,
                    x.Claim.Market,
                    x.Claim.Line,
                    x.Claim.Currency,
                    x.Claim.ReportedAt,
                    x.Claim.FollowUpDate,
                    x.Flags.FollowUpOverdue,
                    x.Flags.ReplyOwed,
                    x.Flags.PickUpOverdue,
                    x.Flags.CoverageAlert,
                    x.Flags.NoReserveSet,
                    x.Flags.NoFollowUpDate,
                    x.Flags.PaymentNeedsAction,
                    x.IndemnityReserve - x.IndemnityPaid,
                    x.ExpenseReserve - x.ExpensePaid),
                x.Claim.AssigneeId,
                context.Set<User>().Where(u => u.Id == x.Claim.AssigneeId).Select(u => u.DisplayName).FirstOrDefault()),
            o => new OpenClaimRow(
                o.Row.Number,
                o.Row.ClaimantName,
                o.Row.Status,
                o.Row.Market,
                o.Row.Line,
                o.AssigneeId is { } id && o.AssigneeName is { } name ? new UserRef(id, name) : null,
                FlagList(o.Row),
                ClaimAge.Days(o.Row.ReportedAt, read.Today),
                o.Row.FollowUpDate,
                new Money(o.Row.IndemnityOutstanding, o.Row.Currency),
                new Money(o.Row.ExpenseOutstanding, o.Row.Currency)),
            splitTotals: true,
            page,
            pageSize,
            read,
            ct);

    /// <summary>
    /// The rows, the count and the per-currency totals of one list, in one read-only snapshot (LD-11): three statements,
    /// whatever the row count.
    /// </summary>
    private async Task<Page<TRow>> PageAsync<TRaw, TRow>(
        IQueryable<Candidate> set,
        IOrderedQueryable<Candidate> ordered,
        Expression<Func<Candidate, TRaw>> project,
        Func<TRaw, TRow> map,
        bool splitTotals,
        int page,
        int pageSize,
        ReadMoment read,
        CancellationToken ct)
    {
        var skip = Skip(page, pageSize);
        return await InSnapshotAsync(
            async () =>
            {
                var raw = await ordered.Skip(skip).Take(pageSize).Select(project).ToListAsync(ct);
                var count = await set.CountAsync(ct);
                var totals = await set
                    .GroupBy(x => x.Claim.Currency)
                    .Select(g => new RawTotal(
                        g.Key,
                        g.Sum(x => x.IndemnityReserve - x.IndemnityPaid),
                        g.Sum(x => x.ExpenseReserve - x.ExpensePaid)))
                    .ToListAsync(ct);

                var currencyTotals = totals
                    .OrderBy(t => t.Currency.Code, StringComparer.Ordinal)
                    .Select(t => new CurrencyTotal(
                        t.Currency,
                        new Money(t.IndemnityOutstanding + t.ExpenseOutstanding, t.Currency),
                        splitTotals ? new Money(t.IndemnityOutstanding, t.Currency) : null,
                        splitTotals ? new Money(t.ExpenseOutstanding, t.Currency) : null))
                    .ToList();
                return new Page<TRow>([.. raw.Select(map)], page, pageSize, count, read.Now, currencyTotals);
            },
            ct);
    }

    /// <summary>The rows to skip; clamped so a very large page number cannot overflow.</summary>
    private static int Skip(int page, int pageSize) =>
        (int)Math.Min(int.MaxValue, (long)(page - 1) * pageSize);

    /// <summary>The seven flags that hold, in the fixed <see cref="NeedsAttentionFlag"/> order.</summary>
    private static List<NeedsAttentionFlag> FlagList(RawRow row)
    {
        List<NeedsAttentionFlag> flags = [];
        if (row.FollowUpOverdue)
        {
            flags.Add(NeedsAttentionFlag.FollowUpOverdue);
        }

        if (row.ReplyOwed)
        {
            flags.Add(NeedsAttentionFlag.ReplyOwed);
        }

        if (row.PickUpOverdue)
        {
            flags.Add(NeedsAttentionFlag.PickUpOverdue);
        }

        if (row.CoverageAlert)
        {
            flags.Add(NeedsAttentionFlag.CoverageAlert);
        }

        if (row.NoReserveSet)
        {
            flags.Add(NeedsAttentionFlag.NoReserveSet);
        }

        if (row.NoFollowUpDate)
        {
            flags.Add(NeedsAttentionFlag.NoFollowUpDate);
        }

        if (row.PaymentNeedsAction)
        {
            flags.Add(NeedsAttentionFlag.PaymentNeedsAction);
        }

        return flags;
    }

    /// <summary>Runs <paramref name="body"/> in one read-only <c>REPEATABLE READ</c> transaction (LD-11, SA-03).</summary>
    private async Task<T> InSnapshotAsync<T>(Func<Task<T>> body, CancellationToken ct)
    {
        if (context.Database.CurrentTransaction is not null)
        {
            throw new InvalidOperationException("A list query opens its own snapshot and never runs inside another transaction.");
        }

        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var result = await body();
        await transaction.CommitAsync(ct);
        return result;
    }

    /// <summary>The instant, the business day and the rules one list read uses.</summary>
    private sealed record ReadMoment(DateTimeOffset Now, DateOnly Today, FlagRules Rules);

    /// <summary>A claim with its flags and figures (initialiser-built, so EF Core can filter and order on its members).</summary>
    private sealed class Candidate
    {
        public required Claim Claim { get; init; }

        public required ClaimFlags Flags { get; init; }

        public required decimal IndemnityReserve { get; init; }

        public required decimal ExpenseReserve { get; init; }

        public required decimal IndemnityPaid { get; init; }

        public required decimal ExpensePaid { get; init; }
    }

    /// <summary>One page row as the database returns it.</summary>
    private sealed record RawRow(
        ClaimNumber Number,
        string ClaimantName,
        ClaimStatus Status,
        MarketCode Market,
        LineOfBusiness Line,
        Currency Currency,
        DateTimeOffset ReportedAt,
        DateOnly? FollowUpDate,
        bool FollowUpOverdue,
        bool ReplyOwed,
        bool PickUpOverdue,
        bool CoverageAlert,
        bool NoReserveSet,
        bool NoFollowUpDate,
        bool PaymentNeedsAction,
        decimal IndemnityOutstanding,
        decimal ExpenseOutstanding);

    /// <summary>One currency's sums as the database returns them.</summary>
    private sealed record RawTotal(Currency Currency, decimal IndemnityOutstanding, decimal ExpenseOutstanding);

    /// <summary>An E08 row with its assignee as the database returns it.</summary>
    private sealed record RawOpenRow(RawRow Row, Guid? AssigneeId, string? AssigneeName);

    /// <summary>An E10 row as the database returns it.</summary>
    private sealed record RawClosedRow(
        RawRow Row,
        ClosureOutcome Outcome,
        string? DeclineReason,
        DateTimeOffset? ClosedAt,
        decimal IndemnityPaid,
        decimal ExpensePaid);

    /// <summary>The E09 counts as the database returns them.</summary>
    private sealed record RawCounts(
        int Open,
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
        int PaymentNeedsAction);

    /// <summary>One currency, market and line's reserve and paid sums as the database returns them.</summary>
    private sealed record RawExposure(
        Currency Currency,
        MarketCode Market,
        LineOfBusiness Line,
        decimal IndemnityReserve,
        decimal IndemnityPaid,
        decimal ExpenseReserve,
        decimal ExpensePaid);
}
