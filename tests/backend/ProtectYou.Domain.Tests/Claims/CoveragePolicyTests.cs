using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Policy;
using ProtectYou.Domain.Tests.Support;

namespace ProtectYou.Domain.Tests.Claims;

/// <summary>
/// The coverage alert rule (T2.05; LLD-2.2 <c>CoveragePolicy.IsAlertActive</c>, same rule as flag (e); DOM-22, FR-46;
/// AC-31.1…31.4): a loss before inception, after expiry, or on or after the cancellation date raises the alert; a loss
/// on the inception or expiry date is covered.
/// </summary>
public sealed class CoveragePolicyTests
{
    private static readonly DateOnly Inception = new(2025, 12, 1);
    private static readonly DateOnly Expiry = new(2026, 11, 30);
    private static readonly DateOnly Cancellation = new(2026, 6, 15);

    [Theory]
    [InlineData("2025-11-30", true)] // AC-31.3: the day before inception.
    [InlineData("2025-12-01", false)] // On inception: covered.
    [InlineData("2026-06-01", false)] // Inside the cover.
    [InlineData("2026-11-30", false)] // AC-31.1: on expiry, covered.
    [InlineData("2026-12-01", true)] // AC-31.2: the day after expiry.
    [InlineData("2020-01-01", true)]
    [InlineData("2030-01-01", true)]
    public void Alert_is_active_only_outside_inception_to_expiry_inclusive(string dateOfLoss, bool expected)
    {
        var terms = Terms(cancellation: null);

        Assert.Equal(expected, CoveragePolicy.IsAlertActive(terms, DateOnly.Parse(dateOfLoss)));
    }

    [Theory]
    [InlineData("2026-06-14", false)] // AC-31.4: the day before cancellation.
    [InlineData("2026-06-15", true)] // AC-31.4: on the cancellation date.
    [InlineData("2026-06-16", true)] // After cancellation, still before expiry.
    [InlineData("2026-11-30", true)] // On expiry, but after cancellation.
    [InlineData("2025-11-30", true)] // Before inception.
    public void Alert_is_active_on_or_after_the_cancellation_date(string dateOfLoss, bool expected)
    {
        var terms = Terms(Cancellation);

        Assert.Equal(expected, CoveragePolicy.IsAlertActive(terms, DateOnly.Parse(dateOfLoss)));
    }

    [Fact]
    public void Cancellation_on_inception_makes_every_loss_an_alert()
    {
        var terms = Terms(Inception);

        Assert.True(CoveragePolicy.IsAlertActive(terms, Inception));
        Assert.True(CoveragePolicy.IsAlertActive(terms, Expiry));
    }

    [Fact]
    public void Null_terms_throw()
    {
        Assert.Throws<ArgumentNullException>(() => CoveragePolicy.IsAlertActive(null!, Inception));
    }

    private static PolicyTerms Terms(DateOnly? cancellation) =>
        new PolicyTermsBuilder().WithCover(Inception, Expiry).WithCancellation(cancellation).Build();
}
