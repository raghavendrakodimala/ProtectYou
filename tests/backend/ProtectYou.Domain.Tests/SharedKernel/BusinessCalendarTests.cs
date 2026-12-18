using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Tests.SharedKernel;

/// <summary>
/// Unit tests for <see cref="BusinessCalendar.Today"/> (T2.02; HLD-6.5, ADR-0010, DOM-101): "today" is the UTC
/// calendar date of the instant passed in, whatever its offset.
/// </summary>
public sealed class BusinessCalendarTests
{
    private static readonly MarketDefaults India = Market("IN", "INR", BusinessCalendar.UtcRule);

    [Fact]
    public void One_second_before_midnight_UTC_is_still_the_same_day()
    {
        var now = new DateTimeOffset(2026, 12, 15, 23, 59, 59, TimeSpan.Zero);

        Assert.Equal(new DateOnly(2026, 12, 15), BusinessCalendar.Today(now, India));
    }

    [Fact]
    public void Midnight_UTC_is_the_next_day()
    {
        var now = new DateTimeOffset(2026, 12, 16, 0, 0, 0, TimeSpan.Zero);

        Assert.Equal(new DateOnly(2026, 12, 16), BusinessCalendar.Today(now, India));
    }

    [Fact]
    public void A_local_offset_does_not_shift_the_business_date()
    {
        // 16 Dec 05:00 in India is still 15 Dec 23:30 UTC (DOM-101: can differ from the user's local date).
        var now = new DateTimeOffset(2026, 12, 16, 5, 0, 0, TimeSpan.FromHours(5.5));

        Assert.Equal(new DateOnly(2026, 12, 15), BusinessCalendar.Today(now, India));
    }

    [Fact]
    public void An_unimplemented_rule_is_a_programming_error()
    {
        var market = Market("UK", "GBP", "Local");

        Assert.Throws<InvalidOperationException>(() => BusinessCalendar.Today(DateTimeOffset.UnixEpoch, market));
    }

    private static MarketDefaults Market(string code, string currency, string rule) =>
        new(new MarketCode(code), new Currency(currency), rule, 48, 48);
}
