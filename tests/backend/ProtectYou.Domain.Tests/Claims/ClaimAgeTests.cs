using ProtectYou.Domain.Claims;

namespace ProtectYou.Domain.Tests.Claims;

/// <summary>
/// Claim age (T2.11; <see cref="ClaimAge.Days"/>; FR-15, DOM-38, AC-06.3): whole UTC days between the business today
/// and the reported date.
/// </summary>
public sealed class ClaimAgeTests
{
    [Fact]
    public void Claim_reported_on_5_December_is_10_days_old_on_15_December()
    {
        // AC-06.3
        var reportedAt = new DateTimeOffset(2026, 12, 5, 9, 14, 0, TimeSpan.Zero);

        Assert.Equal(10, ClaimAge.Days(reportedAt, new DateOnly(2026, 12, 15)));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(41, 41)]
    [InlineData(400, 400)]
    public void Age_is_whole_days_whatever_the_time_of_day(int daysLater, int expected)
    {
        var reportedAt = new DateTimeOffset(2026, 3, 1, 23, 59, 59, TimeSpan.Zero);

        Assert.Equal(expected, ClaimAge.Days(reportedAt, new DateOnly(2026, 3, 1).AddDays(daysLater)));
    }

    [Fact]
    public void Reported_date_is_taken_in_UTC()
    {
        // 5 Dec 23:30 at UTC-02:00 is 6 Dec 01:30 UTC.
        var reportedAt = new DateTimeOffset(2026, 12, 5, 23, 30, 0, TimeSpan.FromHours(-2));

        Assert.Equal(9, ClaimAge.Days(reportedAt, new DateOnly(2026, 12, 15)));
    }

    [Fact]
    public void Reported_date_after_today_gives_0_not_a_negative_age()
    {
        var reportedAt = new DateTimeOffset(2026, 12, 16, 8, 0, 0, TimeSpan.Zero);

        Assert.Equal(0, ClaimAge.Days(reportedAt, new DateOnly(2026, 12, 15)));
    }
}
