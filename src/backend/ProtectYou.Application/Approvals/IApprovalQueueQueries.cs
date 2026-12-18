using ProtectYou.Application.Caseload;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Approvals;

/// <summary>
/// The approval queue read (Stretch 2, E42; LLD-6 "S2 approval queue"; SQ-10): payments <c>Requested</c> with
/// <c>requires_approval</c>, oldest request first. Implemented in Infrastructure with an <c>AsNoTracking</c>
/// projection in one read-only <c>REPEATABLE READ</c> transaction (LD-11).
/// </summary>
public interface IApprovalQueueQueries
{
    /// <summary>One page of payments awaiting approval.</summary>
    /// <param name="market">The market filter, or null for every market.</param>
    /// <param name="page">The 1-based page.</param>
    /// <param name="pageSize">The page size.</param>
    /// <param name="ct">The abort token.</param>
    /// <returns>The page; it carries no totals.</returns>
    Task<Page<ApprovalRow>> GetAsync(MarketCode? market, int page, int pageSize, CancellationToken ct);
}
