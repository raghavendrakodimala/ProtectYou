namespace ProtectYou.Domain.SharedKernel;

/// <summary>
/// The business calendar (LLD-2.1, HLD-6.5, ADR-0010, DOM-101): "today" is one reference calendar date for the whole
/// business, worked out from the instant Application passes in. The Domain never reads a clock.
/// </summary>
public static class BusinessCalendar
{
    /// <summary>The reference-date rule code of the only implemented rule: the UTC calendar date (DOM-101).</summary>
    public const string UtcRule = "Utc";

    /// <summary>The business date of <paramref name="now"/> under the market's reference-date rule.</summary>
    /// <param name="now">The request's instant.</param>
    /// <param name="market">The market whose rule applies.</param>
    /// <exception cref="InvalidOperationException">The rule code is not implemented (configuration is validated at
    /// start-up, so this is a programming error).</exception>
    public static DateOnly Today(DateTimeOffset now, MarketDefaults market)
    {
        ArgumentNullException.ThrowIfNull(market);
        return market.ReferenceDateRule switch
        {
            UtcRule => DateOnly.FromDateTime(now.UtcDateTime),
            _ => throw new InvalidOperationException($"Reference-date rule '{market.ReferenceDateRule}' is not implemented."),
        };
    }
}
