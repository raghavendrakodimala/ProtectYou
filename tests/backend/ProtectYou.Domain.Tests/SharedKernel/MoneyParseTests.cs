using System.Globalization;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Tests.SharedKernel;

/// <summary>
/// Unit tests for <see cref="Money.Parse"/> (T2.02, moved from T2.01; LLD-2.1 notes, INV-25, DOM-16, DOM-100, FR-120,
/// SAR-1-19): digits with one optional decimal point, at most 14 integer digits, scale within the minor units;
/// everything else is <c>AMOUNT_INVALID</c> with arguments <c>currency</c> and <c>minorUnits</c>.
/// </summary>
public sealed class MoneyParseTests
{
    private static readonly Currency Gbp = new("GBP");
    private static readonly Currency Jpy = new("JPY");
    private static readonly Currency Kwd = new("KWD");

    [Theory]
    [InlineData("0", "0")]
    [InlineData("1500", "1500")]
    [InlineData("1500.5", "1500.5")]
    [InlineData("1500.50", "1500.50")]
    [InlineData("0.01", "0.01")]
    public void Two_minor_units_accepts_up_to_two_decimals(string raw, string expected)
    {
        var result = Money.Parse(raw, Gbp, 2);

        Assert.True(result.IsSuccess);
        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), result.Value.Amount);
        Assert.Equal(Gbp, result.Value.Currency);
    }

    [Fact]
    public void Zero_minor_units_accepts_whole_numbers_only()
    {
        Assert.Equal(12000m, Money.Parse("12000", Jpy, 0).Value.Amount);
        AssertAmountInvalid(Money.Parse("12000.0", Jpy, 0), "JPY", 0);
        AssertAmountInvalid(Money.Parse("12000.5", Jpy, 0), "JPY", 0);
    }

    [Fact]
    public void Three_minor_units_accepts_three_decimals_and_refuses_four()
    {
        Assert.Equal(1.234m, Money.Parse("1.234", Kwd, 3).Value.Amount);
        AssertAmountInvalid(Money.Parse("1.2345", Kwd, 3), "KWD", 3);
    }

    [Fact]
    public void Too_many_decimals_are_refused()
    {
        AssertAmountInvalid(Money.Parse("10.123", Gbp, 2), "GBP", 2);
    }

    [Fact]
    public void Fourteen_integer_digits_are_accepted_and_fifteen_refused()
    {
        Assert.Equal(99999999999999.99m, Money.Parse("99999999999999.99", Gbp, 2).Value.Amount);
        AssertAmountInvalid(Money.Parse("100000000000000", Gbp, 2), "GBP", 2);
        AssertAmountInvalid(Money.Parse("100000000000000.00", Gbp, 2), "GBP", 2);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("-10")]
    [InlineData("+10")]
    [InlineData("-0.50")]
    [InlineData(" 10")]
    [InlineData("10 ")]
    [InlineData("1 000")]
    [InlineData("10\n")]
    [InlineData("1,000")]
    [InlineData("1,000.00")]
    [InlineData("10,50")]
    [InlineData("1e3")]
    [InlineData("1E3")]
    [InlineData("1.5e2")]
    [InlineData(".5")]
    [InlineData("5.")]
    [InlineData("1.2.3")]
    [InlineData("abc")]
    [InlineData("£10")]
    [InlineData("GBP 10")]
    [InlineData("١٢٣")]
    [InlineData("１２")]
    public void Malformed_amounts_are_refused(string raw)
    {
        AssertAmountInvalid(Money.Parse(raw, Gbp, 2), "GBP", 2);
    }

    [Fact]
    public void Null_is_refused()
    {
        AssertAmountInvalid(Money.Parse(null!, Gbp, 2), "GBP", 2);
    }

    [Fact]
    public void Parsing_ignores_the_current_culture()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            Assert.Equal(1500.50m, Money.Parse("1500.50", Gbp, 2).Value.Amount);
            AssertAmountInvalid(Money.Parse("1500,50", Gbp, 2), "GBP", 2);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    private static void AssertAmountInvalid(Result<Money> result, string currency, long minorUnits)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal("AMOUNT_INVALID", result.Error.Code);
        Assert.Null(result.Error.Variant);
        Assert.Collection(
            result.Error.Args,
            arg =>
            {
                Assert.Equal("currency", arg.Name);
                Assert.Equal(MessageArgKind.Code, arg.Kind);
                Assert.Equal(currency, arg.Value);
            },
            arg =>
            {
                Assert.Equal("minorUnits", arg.Name);
                Assert.Equal(MessageArgKind.Number, arg.Kind);
                Assert.Equal(minorUnits, arg.Value);
            });
        Assert.Empty(result.Error.Details);
    }
}
