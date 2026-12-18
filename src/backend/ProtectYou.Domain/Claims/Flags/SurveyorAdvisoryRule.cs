using System.Linq.Expressions;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Claims.Flags;

/// <summary>
/// The S4 India motor surveyor advisory (LLD-2.8, DOM-102, FR-144, FR-145): an open claim of the <c>IN</c> market on a
/// <c>Motor</c> policy whose Indemnity reserve plus policy excess is more than the configured threshold (INR 50,000.00).
/// Informational only, it never blocks an action and is not one of the seven flags: it is excluded from
/// <see cref="FlagRules.IsFlagged"/>, ordering, counts and the dashboard (AC-69.6). One BCL expression tree over
/// <see cref="ClaimFlagFacts"/>, like the flags, so a unit test can run it in memory with a fixed threshold.
/// </summary>
public sealed class SurveyorAdvisoryRule
{
    /// <summary>The market the advisory applies to.</summary>
    public const string AdvisedMarket = "IN";

    /// <summary>Builds the predicate from the configured threshold.</summary>
    /// <param name="threshold">The configured <c>InMotorSurveyorThreshold</c> (a claim is advised when the sum is strictly above it).</param>
    public SurveyorAdvisoryRule(Money threshold)
    {
        ArgumentNullException.ThrowIfNull(threshold);

        // Captured (not inlined) so EF Core sends it as a parameter.
        var limit = threshold.Amount;
        Predicate = f =>
            f.Status != ClaimStatus.Closed
            && f.Market == AdvisedMarket
            && f.Line == LineOfBusiness.Motor
            && f.IndemnityReserve + f.PolicyExcess > limit;
    }

    /// <summary>Open ∧ market IN ∧ Motor ∧ Indemnity reserve + policy excess &gt; threshold.</summary>
    public Expression<Func<ClaimFlagFacts, bool>> Predicate { get; }

    /// <summary>Whether the advisory applies to a claim's facts.</summary>
    /// <param name="facts">The claim's flag facts.</param>
    /// <returns><c>true</c> when a surveyor is advised.</returns>
    public bool Applies(ClaimFlagFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        return Predicate.Compile()(facts);
    }

    /// <summary>
    /// Whether the advisory applies to a loaded claim, from values the read already holds (no extra statement):
    /// the same predicate, over facts whose other members are neutral.
    /// </summary>
    /// <param name="status">The claim status.</param>
    /// <param name="market">The claim's market.</param>
    /// <param name="line">The policy's line of business.</param>
    /// <param name="indemnityReserve">The current Indemnity reserve.</param>
    /// <param name="policyExcess">The policy excess.</param>
    /// <returns><c>true</c> when a surveyor is advised.</returns>
    public bool Applies(ClaimStatus status, MarketCode market, LineOfBusiness line, Money indemnityReserve, Money policyExcess)
    {
        ArgumentNullException.ThrowIfNull(market);
        ArgumentNullException.ThrowIfNull(indemnityReserve);
        ArgumentNullException.ThrowIfNull(policyExcess);
        return Applies(new ClaimFlagFacts(
            status, market.Value, null, default, default, default, default, null, false, null, null, 0, 0m, false, null,
            indemnityReserve.Amount, policyExcess.Amount, line));
    }
}
