using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Tests.SharedKernel;

/// <summary>
/// Unit tests for <see cref="Money"/>, <see cref="Currency"/> and <see cref="CurrencyTable"/> (T2.01; LLD-2.1,
/// HLD-6.7, ADR-0011, DOM-14…DOM-17). <c>Money.Parse</c> (INV-25, <c>AMOUNT_INVALID</c>) is covered by
/// <see cref="MoneyParseTests"/> (T2.02).
/// </summary>
public sealed class MoneyTests
{
    private static readonly Currency Gbp = new("GBP");
    private static readonly Currency Inr = new("INR");
    private static readonly Currency Jpy = new("JPY");
    private static readonly Currency Kwd = new("KWD");

    private static readonly CurrencyTable Table = new(new Dictionary<string, int>
    {
        ["GBP"] = 2,
        ["INR"] = 2,
        ["JPY"] = 0,
        ["KWD"] = 3,
    });

    // Currency

    [Theory]
    [InlineData("GBP")]
    [InlineData("INR")]
    [InlineData("JPY")]
    public void Currency_accepts_three_upper_case_letters(string code)
    {
        Assert.Equal(code, new Currency(code).Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("gbp")]
    [InlineData("GB")]
    [InlineData("GBPX")]
    [InlineData("G1P")]
    [InlineData(" GB")]
    [InlineData("ÄBC")]
    public void Currency_rejects_a_code_that_is_not_three_upper_case_letters(string code)
    {
        Assert.Throws<ArgumentException>(() => new Currency(code));
    }

    [Fact]
    public void Currency_rejects_null()
    {
        Assert.Throws<ArgumentNullException>(() => new Currency(null!));
    }

    [Fact]
    public void Currencies_with_the_same_code_are_equal()
    {
        Assert.Equal(new Currency("GBP"), Gbp);
        Assert.NotEqual(Gbp, Inr);
    }

    // CurrencyTable

    [Fact]
    public void Table_gives_0_2_and_3_minor_units_from_configuration()
    {
        Assert.Equal(0, Table.MinorUnits(Jpy));
        Assert.Equal(2, Table.MinorUnits(Gbp));
        Assert.Equal(2, Table.MinorUnits(Inr));
        Assert.Equal(3, Table.MinorUnits(Kwd));
    }

    [Fact]
    public void Table_contains_only_configured_codes_ordinally()
    {
        Assert.True(Table.Contains("GBP"));
        Assert.False(Table.Contains("gbp"));
        Assert.False(Table.Contains("EUR"));
        Assert.False(Table.Contains(null!));
    }

    [Fact]
    public void Table_throws_for_a_currency_it_does_not_hold()
    {
        Assert.Throws<InvalidOperationException>(() => Table.MinorUnits(new Currency("EUR")));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(5)]
    public void Table_rejects_minor_units_outside_0_to_4(int minorUnits)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new CurrencyTable(new Dictionary<string, int> { ["GBP"] = minorUnits }));
    }

    [Fact]
    public void Table_rejects_an_invalid_code()
    {
        Assert.Throws<ArgumentException>(() => new CurrencyTable(new Dictionary<string, int> { ["gbp"] = 2 }));
    }

    // Money construction

    [Fact]
    public void Zero_is_zero_in_the_currency_and_neither_positive_nor_negative()
    {
        var zero = Money.Zero(Inr);

        Assert.Equal(0m, zero.Amount);
        Assert.Equal(Inr, zero.Currency);
        Assert.False(zero.IsPositive());
        Assert.False(zero.IsNegative());
    }

    [Fact]
    public void Money_requires_a_currency()
    {
        Assert.Throws<ArgumentNullException>(() => new Money(1m, null!));
    }

    [Fact]
    public void Money_keeps_the_amount_exactly()
    {
        var money = new Money(12345678901234.5678m, Gbp);

        Assert.Equal(12345678901234.5678m, money.Amount);
    }

    [Fact]
    public void Signs_are_reported()
    {
        Assert.True(new Money(0.01m, Gbp).IsPositive());
        Assert.False(new Money(0.01m, Gbp).IsNegative());
        Assert.True(new Money(-0.01m, Gbp).IsNegative());
        Assert.False(new Money(-0.01m, Gbp).IsPositive());
    }

    // Arithmetic and comparison

    [Fact]
    public void Add_is_exact_and_keeps_the_currency()
    {
        var sum = new Money(0.1m, Gbp).Add(new Money(0.2m, Gbp));

        Assert.Equal(0.3m, sum.Amount);
        Assert.Equal(Gbp, sum.Currency);
    }

    [Fact]
    public void Subtract_is_exact_and_may_go_below_zero()
    {
        var difference = new Money(1250.00m, Inr).Subtract(new Money(1500.50m, Inr));

        Assert.Equal(-250.50m, difference.Amount);
        Assert.Equal(Inr, difference.Currency);
        Assert.True(difference.IsNegative());
    }

    [Fact]
    public void Min_returns_the_smaller_amount()
    {
        var small = new Money(100m, Jpy);
        var large = new Money(12000m, Jpy);

        Assert.Same(small, small.Min(large));
        Assert.Same(small, large.Min(small));
    }

    [Fact]
    public void Min_of_equal_amounts_returns_this()
    {
        var a = new Money(5.000m, Kwd);
        var b = new Money(5m, Kwd);

        Assert.Same(a, a.Min(b));
    }

    [Fact]
    public void CompareTo_orders_by_amount()
    {
        var one = new Money(1m, Gbp);
        var two = new Money(2m, Gbp);

        Assert.True(one.CompareTo(two) < 0);
        Assert.True(two.CompareTo(one) > 0);
        Assert.Equal(0, one.CompareTo(new Money(1.00m, Gbp)));
    }

    [Fact]
    public void Equal_amounts_in_the_same_currency_are_equal_values()
    {
        Assert.Equal(new Money(1.00m, Gbp), new Money(1m, new Currency("GBP")));
        Assert.NotEqual(new Money(1m, Gbp), new Money(1m, Inr));
    }

    [Fact]
    public void Add_across_currencies_throws()
    {
        Assert.Throws<InvalidOperationException>(() => new Money(1m, Gbp).Add(new Money(1m, Inr)));
    }

    [Fact]
    public void Subtract_across_currencies_throws()
    {
        Assert.Throws<InvalidOperationException>(() => new Money(1m, Gbp).Subtract(new Money(1m, Inr)));
    }

    [Fact]
    public void Min_across_currencies_throws()
    {
        Assert.Throws<InvalidOperationException>(() => new Money(1m, Gbp).Min(new Money(1m, Inr)));
    }

    [Fact]
    public void CompareTo_across_currencies_throws()
    {
        Assert.Throws<InvalidOperationException>(() => new Money(1m, Gbp).CompareTo(new Money(1m, Inr)));
    }
}
