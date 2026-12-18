namespace ProtectYou.Domain.Claims;

/// <summary>
/// Claim age (FR-15, DOM-38, AC-06.3; LLD-6 caseload rows, E11 summary): whole UTC days between the business today and
/// the reported date. Computed in C# on read rows; nothing is stored.
/// </summary>
public static class ClaimAge
{
    /// <summary>
    /// The claim's age in whole days: <paramref name="today"/> minus the UTC date of <paramref name="reportedAt"/>
    /// (reported on 5 Dec 2026, business today 15 Dec 2026: 10). Never negative: a reported date after
    /// <paramref name="today"/> (which INV-42 rules out) gives 0.
    /// </summary>
    /// <param name="reportedAt">When the claim was reported.</param>
    /// <param name="today">The business today.</param>
    /// <returns>The age in whole days, 0 or more.</returns>
    public static int Days(DateTimeOffset reportedAt, DateOnly today) =>
        Math.Max(0, today.DayNumber - DateOnly.FromDateTime(reportedAt.UtcDateTime).DayNumber);
}
