namespace ProtectYou.Application.Caseload;

/// <summary>
/// The caseload list queries (design.md "Read-port signatures (G-2)", LLD-6). Each list runs its statements (rows, count,
/// totals) in one read-only REPEATABLE READ transaction it opens itself (LD-11), builds its own flag context from one
/// <see cref="TimeProvider"/> read and uses that instant as <c>AsOf</c>. Implemented in Infrastructure.
/// </summary>
public interface ICaseloadQueries
{
    /// <summary>E06: the adjuster's open claims, plus their closed claims with a reply owed (FR-08, FR-13).</summary>
    /// <param name="adjusterId">The signed-in adjuster.</param>
    /// <param name="filter">The validated filter and paging.</param>
    /// <param name="ct">The abort token.</param>
    /// <returns>The page with per-currency outstanding totals over the whole filtered set.</returns>
    Task<Page<CaseloadRow>> GetMineAsync(Guid adjusterId, CaseloadFilter filter, CancellationToken ct);

    /// <summary>E07: Lodged claims with no assignee, oldest reported first (FR-09).</summary>
    /// <param name="filter">The validated filter and paging.</param>
    /// <param name="ct">The abort token.</param>
    /// <returns>The page with per-currency outstanding totals over the whole filtered set.</returns>
    Task<Page<CaseloadRow>> GetUnassignedAsync(UnassignedFilter filter, CancellationToken ct);

    /// <summary>E08: every open claim, optionally filtered, in the FR-13 order (FR-103, FR-107).</summary>
    /// <param name="filter">The validated filter and paging.</param>
    /// <param name="ct">The abort token.</param>
    /// <returns>The page with per-currency Indemnity, Expense and total outstanding over the whole filtered set.</returns>
    Task<Page<OpenClaimRow>> GetOpenAsync(OpenClaimsFilter filter, CancellationToken ct);

    /// <summary>E09: exposure per currency, market and line, counts by status and flag, over the filtered open set (FR-104…FR-106).</summary>
    /// <param name="filter">The validated filter.</param>
    /// <param name="ct">The abort token.</param>
    /// <returns>The summary; every figure is over the filtered set.</returns>
    Task<OpenSummary> GetOpenSummaryAsync(OpenSummaryFilter filter, CancellationToken ct);

    /// <summary>E10: closed claims, latest closure first (FR-10, FR-12).</summary>
    /// <param name="filter">The validated filter and paging.</param>
    /// <param name="ct">The abort token.</param>
    /// <returns>The page; it carries no totals.</returns>
    Task<Page<ClosedClaimRow>> GetClosedAsync(ClosedClaimsFilter filter, CancellationToken ct);
}
