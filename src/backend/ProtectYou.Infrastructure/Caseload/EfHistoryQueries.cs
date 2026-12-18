using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ProtectYou.Application.Caseload;
using ProtectYou.Application.Claims;
using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Infrastructure.Persistence;
using AuditChange = ProtectYou.Application.Caseload.AuditChange;

namespace ProtectYou.Infrastructure.Caseload;

/// <summary>
/// The history and ledger reads (E12 to E14; LLD-6 "History" and "Claim ledgers"; G-2). Scoped, <c>AsNoTracking</c>
/// projections; each member opens its own read-only <c>REPEATABLE READ</c> transaction (LD-11, "Read snapshots and
/// transactions" (c)), so the rows and the names looked up beside them come from one snapshot.
/// </summary>
/// <param name="context">The request's context.</param>
public sealed class EfHistoryQueries(WorkbenchDbContext context) : IHistoryQueries
{
    private const string SequenceProperty = "Sequence";
    private const string ClaimIdProperty = "ClaimId";
    private const string PaymentIdProperty = "PaymentId";

    /// <inheritdoc />
    public async Task<HistoryPage> GetHistoryAsync(Guid claimId, HistoryOrder order, HistoryCursor? after, int limit, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);

        await using var transaction = await BeginAsync(ct);

        var events = context.Set<AuditEvent>().AsNoTracking().Where(e => EF.Property<Guid>(e, ClaimIdProperty) == claimId);
        if (after is { } last)
        {
            var at = last.OccurredAt;
            var seq = last.Sequence;
            events = order == HistoryOrder.Newest
                ? events.Where(e => e.OccurredAt < at || (e.OccurredAt == at && EF.Property<long>(e, SequenceProperty) < seq))
                : events.Where(e => e.OccurredAt > at || (e.OccurredAt == at && EF.Property<long>(e, SequenceProperty) > seq));
        }

        var ordered = order == HistoryOrder.Newest
            ? events.OrderByDescending(e => e.OccurredAt).ThenByDescending(e => EF.Property<long>(e, SequenceProperty))
            : events.OrderBy(e => e.OccurredAt).ThenBy(e => EF.Property<long>(e, SequenceProperty));

        // One extra row tells whether another page follows.
        var rows = await ordered
            .Take(limit + 1)
            .Select(e => new
            {
                e.Id,
                e.Type,
                e.ActorId,
                e.OccurredAt,
                e.Summary,
                e.Reason,
                e.Link,
                e.RelatedEventId,
                Sequence = EF.Property<long>(e, SequenceProperty),
            })
            .ToListAsync(ct);

        var hasMore = rows.Count > limit;
        if (hasMore)
        {
            rows.RemoveAt(limit);
        }

        var staffIds = new HashSet<Guid>();
        var repairerIds = new HashSet<Guid>();
        foreach (var row in rows)
        {
            if (row.ActorId is { } actor)
            {
                staffIds.Add(actor);
            }

            foreach (var change in row.Summary.Changes.Where(c => c.Field == AuditFields.Assignee))
            {
                AddGuid(staffIds, change.Before);
                AddGuid(staffIds, change.After);
            }

            if (row.Summary.Facts.TryGetValue(AuditFields.RepairerId, out var repairer))
            {
                AddGuid(repairerIds, repairer);
            }
        }

        var paymentIds = rows.Where(r => r.Link is { EntityType: LinkedEntityType.Payment }).Select(r => r.Link!.EntityId).ToHashSet();
        var paymentNumbers = paymentIds.Count == 0
            ? []
            : await context.Set<Payment>().AsNoTracking()
                .Where(p => EF.Property<Guid>(p, ClaimIdProperty) == claimId && paymentIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id, p => p.Number, ct);

        var staff = await StaffNamesAsync(staffIds, ct);
        var repairers = repairerIds.Count == 0
            ? []
            : await context.Repairers.AsNoTracking()
                .Where(r => repairerIds.Contains(r.Id))
                .ToDictionaryAsync(r => r.Id, r => r.Name, ct);

        var items = rows.Select(row => new AuditEventRecord(
            row.Id,
            row.Type,
            row.ActorId is { } actorId ? new UserRef(actorId, staff[actorId]) : null,
            row.OccurredAt,
            [.. row.Summary.Changes.Select(c => c.Field == AuditFields.Assignee
                ? new AuditChange(c.Field, Resolve(c.Before, staff), Resolve(c.After, staff))
                : new AuditChange(c.Field, c.Before, c.After))],
            row.Summary.Facts.ToDictionary(
                f => f.Key,
                f => f.Key == AuditFields.RepairerId ? Resolve(f.Value, repairers) ?? f.Value : f.Value,
                StringComparer.Ordinal),
            row.Reason,
            row.Link is { } link ? ToLink(link, paymentNumbers) : null,
            row.RelatedEventId)).ToList();

        HistoryCursor? next = hasMore
            ? new HistoryCursor(order, rows[^1].OccurredAt, rows[^1].Sequence)
            : null;
        if (transaction is not null)
        {
            await transaction.CommitAsync(ct);
        }

        return new HistoryPage(items, next);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ReserveMovementRecord>> GetReserveMovementsAsync(Guid claimId, CancellationToken ct)
    {
        await using var transaction = await BeginAsync(ct);

        var rows = await context.Set<ReserveMovement>().AsNoTracking()
            .Where(m => EF.Property<Guid>(m, ClaimIdProperty) == claimId)
            .OrderByDescending(m => m.OccurredAt).ThenByDescending(m => m.Id)
            .Select(m => new { m.Id, m.CostType, m.Kind, m.Delta, m.ResultingTotal, m.Reason, m.ActorId, m.OccurredAt })
            .ToListAsync(ct);
        var staff = await StaffNamesAsync(rows.Select(r => r.ActorId).ToHashSet(), ct);
        if (transaction is not null)
        {
            await transaction.CommitAsync(ct);
        }


        return [.. rows.Select(r => new ReserveMovementRecord(
            r.Id, r.CostType, r.Kind, r.Delta, r.ResultingTotal, r.Reason, new UserRef(r.ActorId, staff[r.ActorId]), r.OccurredAt))];
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<PaymentDetailRecord>> GetPaymentDetailsAsync(Guid claimId, CancellationToken ct)
    {
        await using var transaction = await BeginAsync(ct);

        var payments = await context.Set<Payment>().AsNoTracking()
            .Where(p => EF.Property<Guid>(p, ClaimIdProperty) == claimId)
            .OrderByDescending(p => p.Number)
            .ToListAsync(ct);
        var changes = await context.Set<PaymentStateChange>().AsNoTracking()
            .Where(s => context.Set<Payment>().Any(p => p.Id == EF.Property<Guid>(s, PaymentIdProperty)
                && EF.Property<Guid>(p, ClaimIdProperty) == claimId))
            .OrderBy(s => s.OccurredAt).ThenBy(s => s.Id)
            .Select(s => new { PaymentId = EF.Property<Guid>(s, PaymentIdProperty), s.From, s.To, s.ActorId, s.OccurredAt, s.Reason, s.Reference })
            .ToListAsync(ct);

        var staff = await StaffNamesAsync(changes.Select(c => c.ActorId).ToHashSet(), ct);
        var claimant = await context.Set<Claimant>().AsNoTracking()
            .Where(c => EF.Property<Guid>(c, ClaimIdProperty) == claimId)
            .Select(c => new { c.Id, c.Name })
            .SingleOrDefaultAsync(ct);
        var payeeIds = payments.Select(p => p.PayeeId).ToHashSet();
        var repairers = await context.Repairers.AsNoTracking().Where(r => payeeIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.Name, ct);
        var vendors = await context.Vendors.AsNoTracking().Where(v => payeeIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id, v => v.Name, ct);
        if (transaction is not null)
        {
            await transaction.CommitAsync(ct);
        }


        var numberById = payments.ToDictionary(p => p.Id, p => p.Number);
        var retriedBy = payments.Where(p => p.RetryOfPaymentId is not null)
            .ToDictionary(p => p.RetryOfPaymentId!.Value, p => p.Number);
        var history = changes.ToLookup(c => c.PaymentId);

        return [.. payments.Select(p => new PaymentDetailRecord(
            new PaymentSummaryRecord(
                p.Number,
                p.CostType,
                p.PayeeType,
                p.PayeeId,
                PayeeName(p, claimant is null ? null : (claimant.Id, claimant.Name), repairers, vendors),
                PayeeMask.Digits(p.PayeeId),
                p.ExpenseLabel?.ToString(),
                p.Gross,
                p.ExcessApplied,
                p.Net,
                p.Status,
                p.Status == PaymentStatus.Requested && p.RequiresApproval,
                p.RequestedAt,
                p.ConfirmedAt,
                p.Reference,
                p.RetryOfPaymentId is { } retryOf && numberById.TryGetValue(retryOf, out var retryOfNumber) ? retryOfNumber : null,
                retriedBy.TryGetValue(p.Id, out var retriedByNumber) ? retriedByNumber : null,
                [],
                null),
            p.FailureReason,
            p.CancelReason,
            [.. history[p.Id].Select(c => new PaymentStateChangeRecord(c.From, c.To, new UserRef(c.ActorId, staff[c.ActorId]), c.OccurredAt, c.Reason, c.Reference))]))];
    }

    /// <summary>
    /// Opens the read-only <c>REPEATABLE READ</c> transaction, or returns null when a transaction is already open and the
    /// query runs on it (R3-1).
    /// </summary>
    private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction?> BeginAsync(CancellationToken ct) =>
        context.Database.CurrentTransaction is null
            ? await context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct)
            : null;

    private static LinkRecord ToLink(LinkedEntity link, Dictionary<Guid, int> paymentNumbers) =>
        new(
            link.EntityType,
            link.EntityType == LinkedEntityType.Payment && paymentNumbers.TryGetValue(link.EntityId, out var number)
                ? number.ToString(CultureInfo.InvariantCulture)
                : link.EntityId.ToString("D"));

    private static string PayeeName(
        Payment payment,
        (Guid Id, string Name)? claimant,
        Dictionary<Guid, string> repairers,
        Dictionary<Guid, string> vendors)
    {
        var found = payment.PayeeType switch
        {
            PayeeType.Claimant => claimant is { } c && c.Id == payment.PayeeId ? c.Name : null,
            PayeeType.Repairer => repairers.GetValueOrDefault(payment.PayeeId),
            PayeeType.Vendor => vendors.GetValueOrDefault(payment.PayeeId),
            _ => null,
        };
        return found ?? throw new InvalidOperationException("The payment's payee row is missing.");
    }

    private static void AddGuid(HashSet<Guid> ids, string? value)
    {
        if (Guid.TryParse(value, CultureInfo.InvariantCulture, out var id))
        {
            ids.Add(id);
        }
    }

    /// <summary>The display name of a stored <c>Guid</c> token value; an id with no row, or any other text, stays as stored.</summary>
    private static string? Resolve(string? value, Dictionary<Guid, string> names) =>
        Guid.TryParse(value, CultureInfo.InvariantCulture, out var id) && names.TryGetValue(id, out var name) ? name : value;

    private async Task<Dictionary<Guid, string>> StaffNamesAsync(HashSet<Guid> ids, CancellationToken ct) =>
        ids.Count == 0
            ? []
            : await context.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, ct);
}
