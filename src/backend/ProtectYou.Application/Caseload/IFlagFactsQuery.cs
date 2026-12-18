using ProtectYou.Domain.Claims.Flags;

namespace ProtectYou.Application.Caseload;

/// <summary>
/// The read-side source of one claim's flag facts and flags (LLD-2.8, G-2, HLD-9.9, ADR-0006, LD-10). BCL and Domain
/// types only; the composable queries the list reads use are members of the Infrastructure implementation
/// (<c>EfFlagFactsQuery</c>), not of this port. The Domain's <see cref="FlagRules"/> stays the only definition of
/// every rule.
/// </summary>
public interface IFlagFactsQuery
{
    /// <summary>One claim's flag facts, for the agreement test that evaluates <see cref="FlagRules"/> in memory on them.</summary>
    /// <param name="claimId">The claim's id.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The facts, or <c>null</c> for an unknown id.</returns>
    Task<ClaimFlagFacts?> GetFactsAsync(Guid claimId, CancellationToken ct);

    /// <summary>One claim's seven predicates evaluated in the database, in <see cref="NeedsAttentionFlag"/> order.</summary>
    /// <param name="claimId">The claim's id.</param>
    /// <param name="context">The evaluation context (clock, today, thresholds).</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The flags that are set, in enum order; empty for an unknown id.</returns>
    Task<IReadOnlyList<NeedsAttentionFlag>> GetFlagsAsync(Guid claimId, FlagEvaluationContext context, CancellationToken ct);
}
