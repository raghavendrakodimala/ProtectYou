using System.Data;
using Microsoft.EntityFrameworkCore;
using ProtectYou.Application.Approvals;
using ProtectYou.Application.Caseload;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Persistence;

namespace ProtectYou.Infrastructure.Caseload;

/// <summary>
/// The Stretch 2 approval queue (E42; LLD-6 "S2 approval queue"): payments <c>Requested</c> with
/// <c>requires_approval</c>, oldest request first, optionally of one market. Scoped, an <c>AsNoTracking</c> projection;
/// the count, the rows and the names beside them come from one read-only <c>REPEATABLE READ</c> transaction (LD-11).
/// The threshold shown is the one in force now (<see cref="IBusinessDefaults"/>).
/// </summary>
/// <param name="context">The request's context.</param>
/// <param name="defaults">The business defaults (the thresholds).</param>
/// <param name="time">The clock.</param>
public sealed class EfApprovalQueueQueries(WorkbenchDbContext context, IBusinessDefaults defaults, TimeProvider time)
    : IApprovalQueueQueries
{
    private const string ClaimIdProperty = "ClaimId";

    /// <inheritdoc />
    public async Task<Page<ApprovalRow>> GetAsync(MarketCode? market, int page, int pageSize, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);

        var asOf = time.GetUtcNow();
        await using var transaction = context.Database.CurrentTransaction is null
            ? await context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct)
            : null;

        var set = from p in context.Set<Payment>().AsNoTracking()
                  where p.Status == PaymentStatus.Requested && p.RequiresApproval
                  join c in context.Set<Claim>().AsNoTracking() on EF.Property<Guid>(p, ClaimIdProperty) equals c.Id
                  select new { Payment = p, Claim = c };
        if (market is { } wanted)
        {
            set = set.Where(x => x.Claim.Market == wanted);
        }

        var total = await set.CountAsync(ct);
        var rows = await set
            .OrderBy(x => x.Payment.RequestedAt)
            .ThenBy(x => x.Payment.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new
            {
                ClaimId = x.Claim.Id,
                x.Claim.Number,
                x.Claim.Market,
                x.Claim.Currency,
                x.Claim.Version,
                PaymentNumber = x.Payment.Number,
                x.Payment.CostType,
                x.Payment.PayeeType,
                x.Payment.PayeeId,
                NetAmount = x.Payment.Net.Amount,
                x.Payment.ApprovalTrigger,
                x.Payment.RequestedBy,
                x.Payment.RequestedAt,
            })
            .ToListAsync(ct);

        var staffIds = rows.Select(r => r.RequestedBy).ToHashSet();
        var staff = await context.Users.AsNoTracking()
            .Where(u => staffIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.DisplayName, ct);
        var claimIds = rows.Select(r => r.ClaimId).ToHashSet();
        var claimants = (await context.Set<Claimant>().AsNoTracking()
            .Where(c => claimIds.Contains(EF.Property<Guid>(c, ClaimIdProperty)))
            .Select(c => new { ClaimId = EF.Property<Guid>(c, ClaimIdProperty), c.Name })
            .ToListAsync(ct)).ToDictionary(c => c.ClaimId, c => c.Name);
        var payeeIds = rows.Select(r => r.PayeeId).ToHashSet();
        var repairers = await context.Repairers.AsNoTracking().Where(r => payeeIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.Name, ct);
        var vendors = await context.Vendors.AsNoTracking().Where(v => payeeIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id, v => v.Name, ct);
        if (transaction is not null)
        {
            await transaction.CommitAsync(ct);
        }

        var thresholds = defaults.Current.ApprovalThresholds;
        var items = rows.Select(r =>
        {
            var name = r.PayeeType switch
            {
                PayeeType.Claimant => claimants.GetValueOrDefault(r.ClaimId),
                PayeeType.Repairer => repairers.GetValueOrDefault(r.PayeeId),
                _ => vendors.GetValueOrDefault(r.PayeeId),
            } ?? throw new InvalidOperationException("The payment's payee row is missing.");
            return new ApprovalRow(
                r.Number,
                r.PaymentNumber,
                r.Market,
                r.CostType,
                name,
                new Money(r.NetAmount, r.Currency),
                r.ApprovalTrigger ?? throw new InvalidOperationException("A payment awaiting approval has a trigger."),
                thresholds.GetValueOrDefault(r.Currency) ?? Money.Zero(r.Currency),
                new UserRef(r.RequestedBy, staff[r.RequestedBy]),
                r.RequestedAt,
                r.Version);
        }).ToList();

        return new Page<ApprovalRow>(items, page, pageSize, total, asOf, null);
    }
}
