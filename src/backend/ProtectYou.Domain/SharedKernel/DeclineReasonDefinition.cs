using System.Collections.Frozen;

namespace ProtectYou.Domain.SharedKernel;

/// <summary>
/// A configured decline reason (LLD-2.1, LLD-4 <c>DeclineReasons[]</c>). Code and rules only (H52, LD-27): the label
/// is the reference label <c>DeclineReason.&lt;code&gt;</c> in Infrastructure resources.
/// </summary>
public sealed record DeclineReasonDefinition
{
    /// <summary>Creates a decline reason definition.</summary>
    /// <param name="code">The decline reason code.</param>
    /// <param name="excludedMarkets">Markets where the reason may not be used (for example IN for <c>InformationNotProvided</c>, H42).</param>
    /// <param name="requiresCoverageAlert">Whether the reason needs an active coverage alert (<c>OutsidePolicyPeriod</c>).</param>
    public DeclineReasonDefinition(string code, IReadOnlySet<MarketCode> excludedMarkets, bool requiresCoverageAlert)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentNullException.ThrowIfNull(excludedMarkets);
        Code = code;
        ExcludedMarkets = excludedMarkets.ToFrozenSet();
        RequiresCoverageAlert = requiresCoverageAlert;
    }

    /// <summary>The decline reason code.</summary>
    public string Code { get; }

    /// <summary>Markets where the reason may not be used.</summary>
    public IReadOnlySet<MarketCode> ExcludedMarkets { get; }

    /// <summary>Whether the reason needs an active coverage alert.</summary>
    public bool RequiresCoverageAlert { get; }
}
