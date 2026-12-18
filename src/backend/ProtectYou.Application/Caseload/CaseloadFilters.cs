using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Caseload;

// Filters of the caseload lists (design.md "Read-port signatures (G-2)" Filters). The Api validates the query string first,
// so these hold defined values only and PageSize is 1 to 50. T5.04 and T5.05 add their filters here.

/// <summary>The E06 filter.</summary>
/// <param name="Status">Only claims in this status.</param>
/// <param name="Market">Only claims of this market.</param>
/// <param name="Page">The 1-based page.</param>
/// <param name="PageSize">The page size, 1 to 50.</param>
public sealed record CaseloadFilter(ClaimStatus? Status, MarketCode? Market, int Page, int PageSize);

/// <summary>The E07 filter.</summary>
/// <param name="Market">Only claims of this market.</param>
/// <param name="Page">The 1-based page.</param>
/// <param name="PageSize">The page size, 1 to 50.</param>
public sealed record UnassignedFilter(MarketCode? Market, int Page, int PageSize);

/// <summary>The E08 filter.</summary>
/// <param name="Status">Only claims in this status (an open status; <c>Closed</c> gives an empty list).</param>
/// <param name="Market">Only claims of this market.</param>
/// <param name="AssigneeId">Only claims assigned to this user.</param>
/// <param name="Page">The 1-based page.</param>
/// <param name="PageSize">The page size, 1 to 50.</param>
public sealed record OpenClaimsFilter(ClaimStatus? Status, MarketCode? Market, Guid? AssigneeId, int Page, int PageSize);

/// <summary>The E09 filter: the E08 filters without paging.</summary>
/// <param name="Status">Only claims in this status.</param>
/// <param name="Market">Only claims of this market.</param>
/// <param name="AssigneeId">Only claims assigned to this user.</param>
public sealed record OpenSummaryFilter(ClaimStatus? Status, MarketCode? Market, Guid? AssigneeId);

/// <summary>The E10 filter (status is always Closed).</summary>
/// <param name="Market">Only claims of this market.</param>
/// <param name="Page">The 1-based page.</param>
/// <param name="PageSize">The page size, 1 to 50.</param>
public sealed record ClosedClaimsFilter(MarketCode? Market, int Page, int PageSize);
