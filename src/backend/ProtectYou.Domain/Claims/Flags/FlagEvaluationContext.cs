using System.Collections.Frozen;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Claims.Flags;

/// <summary>
/// The reference values the flag rules are built from (LLD-2.8, DOM-101): the business today, the read's instant and
/// the per-market cut-off instants. Thresholds come only from the snapshot (VN-02); the Domain never reads a clock.
/// A data carrier without invariants (H54-1 P4); its equality is never relied on (collection members).
/// </summary>
/// <param name="Today">The business today (<see cref="BusinessCalendar.Today"/>).</param>
/// <param name="Now">The read's instant (UTC).</param>
/// <param name="PickUpCutoffs">Per market code: <c>Now − PickUpOverdueHours</c> (flag c).</param>
/// <param name="PaymentCutoffs">Per market code: <c>Now − PaymentNeedsActionHours</c> (flag i).</param>
public sealed record FlagEvaluationContext(
    DateOnly Today,
    DateTimeOffset Now,
    IReadOnlyDictionary<string, DateTimeOffset> PickUpCutoffs,
    IReadOnlyDictionary<string, DateTimeOffset> PaymentCutoffs)
{
    /// <summary>Builds the context from the read's instant, the business today and the snapshot's markets.</summary>
    /// <param name="now">The read's instant (UTC).</param>
    /// <param name="today">The business today.</param>
    /// <param name="defaults">The business defaults snapshot; every configured market gets its two cut-offs.</param>
    /// <returns>The evaluation context.</returns>
    public static FlagEvaluationContext Create(DateTimeOffset now, DateOnly today, BusinessDefaultsSnapshot defaults)
    {
        ArgumentNullException.ThrowIfNull(defaults);
        var markets = defaults.Markets.Values;
        return new FlagEvaluationContext(
            today,
            now,
            markets.ToFrozenDictionary(m => m.Code.Value, m => now - TimeSpan.FromHours(m.PickUpOverdueHours), StringComparer.Ordinal),
            markets.ToFrozenDictionary(m => m.Code.Value, m => now - TimeSpan.FromHours(m.PaymentNeedsActionHours), StringComparer.Ordinal));
    }
}
