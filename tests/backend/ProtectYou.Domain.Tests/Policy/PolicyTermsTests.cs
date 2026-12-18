using ProtectYou.Domain.SharedKernel;
using ProtectYou.Domain.Tests.Support;
using PolicyEntity = ProtectYou.Domain.Policy.Policy;
using PolicyTerms = ProtectYou.Domain.Policy.PolicyTerms;

namespace ProtectYou.Domain.Tests.Policy;

/// <summary>
/// Unit tests for <see cref="PolicyTerms"/> and <see cref="PolicyEntity.ToTerms"/> (T2.02a; LLD-2.3 r7.5 note,
/// HLD-6.7; DOM-15, DOM-20, DOM-22, DOM-88): the constructor contract (the <c>ck_policies_dates</c> and
/// <c>ck_policies_excess</c> rules throw, never refuse), value equality, and the eight-member projection.
/// </summary>
public sealed class PolicyTermsTests
{
    private static readonly Guid PolicyId = Guid.Parse("0197a000-0000-7000-8000-0000000000aa");
    private static readonly MarketCode Uk = new("UK");
    private static readonly Currency Gbp = new("GBP");
    private static readonly Currency Inr = new("INR");
    private static readonly DateOnly Inception = new(2025, 6, 1);
    private static readonly DateOnly Expiry = new(2026, 5, 31);

    private static PolicyTerms Create(
        MarketCode? market = null,
        Currency? currency = null,
        DateOnly? inception = null,
        DateOnly? expiry = null,
        DateOnly? cancellation = null,
        Money? excess = null) =>
        new(
            PolicyId,
            LineOfBusiness.Motor,
            market ?? Uk,
            currency ?? Gbp,
            inception ?? Inception,
            expiry ?? Expiry,
            cancellation,
            excess ?? new Money(250m, Gbp));

    [Fact]
    public void Constructor_sets_every_member()
    {
        var cancellation = new DateOnly(2025, 12, 1);

        var terms = Create(cancellation: cancellation);

        Assert.Equal(PolicyId, terms.PolicyId);
        Assert.Equal(LineOfBusiness.Motor, terms.Line);
        Assert.Equal(Uk, terms.Market);
        Assert.Equal(Gbp, terms.Currency);
        Assert.Equal(Inception, terms.InceptionDate);
        Assert.Equal(Expiry, terms.ExpiryDate);
        Assert.Equal(cancellation, terms.CancellationDate);
        Assert.Equal(new Money(250m, Gbp), terms.Excess);
    }

    [Fact]
    public void Null_market_throws_ArgumentNullException()
    {
        var ex = Assert.Throws<ArgumentNullException>(() =>
            new PolicyTerms(PolicyId, LineOfBusiness.Motor, null!, Gbp, Inception, Expiry, null, new Money(0m, Gbp)));
        Assert.Equal("market", ex.ParamName);
    }

    [Fact]
    public void Null_currency_throws_ArgumentNullException()
    {
        var ex = Assert.Throws<ArgumentNullException>(() =>
            new PolicyTerms(PolicyId, LineOfBusiness.Motor, Uk, null!, Inception, Expiry, null, new Money(0m, Gbp)));
        Assert.Equal("currency", ex.ParamName);
    }

    [Fact]
    public void Null_excess_throws_ArgumentNullException()
    {
        var ex = Assert.Throws<ArgumentNullException>(() =>
            new PolicyTerms(PolicyId, LineOfBusiness.Motor, Uk, Gbp, Inception, Expiry, null, null!));
        Assert.Equal("excess", ex.ParamName);
    }

    [Fact]
    public void Excess_in_another_currency_throws_ArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() => Create(excess: new Money(250m, Inr)));
        Assert.IsType<ArgumentException>(ex);
        Assert.Equal("excess", ex.ParamName);
    }

    [Fact]
    public void Expiry_before_inception_throws_ArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() => Create(expiry: Inception.AddDays(-1)));
        Assert.IsType<ArgumentException>(ex);
        Assert.Equal("expiryDate", ex.ParamName);
    }

    [Fact]
    public void Negative_excess_throws_ArgumentOutOfRangeException()
    {
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => Create(excess: new Money(-0.01m, Gbp)));
        Assert.Equal("excess", ex.ParamName);
    }

    [Fact]
    public void Zero_excess_is_accepted()
    {
        Assert.Equal(Money.Zero(Gbp), Create(excess: Money.Zero(Gbp)).Excess);
    }

    [Fact]
    public void Expiry_equal_to_inception_is_accepted()
    {
        var terms = Create(expiry: Inception);

        Assert.Equal(terms.InceptionDate, terms.ExpiryDate);
    }

    [Theory]
    [InlineData(2025, 5, 31)]
    [InlineData(2025, 6, 1)]
    [InlineData(2026, 5, 31)]
    [InlineData(2027, 1, 1)]
    public void Any_cancellation_date_is_accepted(int year, int month, int day)
    {
        var cancellation = new DateOnly(year, month, day);

        Assert.Equal(cancellation, Create(cancellation: cancellation).CancellationDate);
    }

    [Fact]
    public void Terms_with_the_same_values_are_equal()
    {
        var a = Create(market: new MarketCode("UK"), currency: new Currency("GBP"), excess: new Money(250m, new Currency("GBP")));
        var b = Create();

        Assert.Equal(a, b);
        Assert.True(a == b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    [Fact]
    public void Terms_that_differ_in_one_member_are_not_equal()
    {
        Assert.NotEqual(Create(), Create(cancellation: new DateOnly(2025, 12, 1)));
        Assert.NotEqual(Create(), Create(excess: new Money(251m, Gbp)));
        Assert.NotEqual(Create(), Create(market: new MarketCode("IE")));
    }

    [Fact]
    public void ToTerms_copies_the_eight_members()
    {
        var id = Guid.Parse("0197a000-0000-7000-8000-0000000000bb");
        var cancellation = new DateOnly(2026, 2, 1);
        var policy = PrivateAccess.Create<PolicyEntity>();
        PrivateAccess.Set(policy, nameof(PolicyEntity.Id), id);
        PrivateAccess.Set(policy, nameof(PolicyEntity.PolicyNumber), "POL-TEST-1");
        PrivateAccess.Set(policy, nameof(PolicyEntity.Line), LineOfBusiness.Property);
        PrivateAccess.Set(policy, nameof(PolicyEntity.Market), new MarketCode("IN"));
        PrivateAccess.Set(policy, nameof(PolicyEntity.Currency), Inr);
        PrivateAccess.Set(policy, nameof(PolicyEntity.InceptionDate), Inception);
        PrivateAccess.Set(policy, nameof(PolicyEntity.ExpiryDate), Expiry);
        PrivateAccess.Set(policy, nameof(PolicyEntity.CancellationDate), (DateOnly?)cancellation);
        PrivateAccess.Set(policy, nameof(PolicyEntity.Excess), new Money(5000m, Inr));
        PrivateAccess.Set(policy, nameof(PolicyEntity.SumInsured), (Money?)new Money(900000m, Inr));

        var terms = policy.ToTerms();

        Assert.Equal(id, terms.PolicyId);
        Assert.Equal(LineOfBusiness.Property, terms.Line);
        Assert.Equal(new MarketCode("IN"), terms.Market);
        Assert.Equal(Inr, terms.Currency);
        Assert.Equal(Inception, terms.InceptionDate);
        Assert.Equal(Expiry, terms.ExpiryDate);
        Assert.Equal(cancellation, terms.CancellationDate);
        Assert.Equal(new Money(5000m, Inr), terms.Excess);
        Assert.Equal(
            new PolicyTerms(id, LineOfBusiness.Property, new MarketCode("IN"), Inr, Inception, Expiry, cancellation, new Money(5000m, Inr)),
            terms);
    }

    [Fact]
    public void ToTerms_of_a_policy_that_was_not_cancelled_has_no_cancellation_date()
    {
        var policy = PrivateAccess.Create<PolicyEntity>();
        PrivateAccess.Set(policy, nameof(PolicyEntity.Market), Uk);
        PrivateAccess.Set(policy, nameof(PolicyEntity.Currency), Gbp);
        PrivateAccess.Set(policy, nameof(PolicyEntity.InceptionDate), Inception);
        PrivateAccess.Set(policy, nameof(PolicyEntity.ExpiryDate), Expiry);
        PrivateAccess.Set(policy, nameof(PolicyEntity.Excess), new Money(0m, Gbp));

        Assert.Null(policy.ToTerms().CancellationDate);
    }
}
