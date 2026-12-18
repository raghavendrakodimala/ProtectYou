using System.Globalization;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Text.Formatting;

namespace ProtectYou.Api.IntegrationTests.Unit.Text;

/// <summary>
/// Values by kind (Task T3.01c; LLD-2.11 "Named-placeholder formatter", LD-25, LD-29, T-FMT; HLD-6.7, DOM-100,
/// R7.1-7, E-T9.03): money grouping and signs, invariant dates, instant specs after UTC conversion, numbers, enum
/// names and reference labels through the context, and output unchanged under a non-invariant current culture.
/// Tested once, through Infrastructure's copy (T-LINK).
/// </summary>
public sealed class TextValueFormatterTests
{
    private static readonly FakeTextValueContext Context = new();

    private static string Amount(decimal amount, string currency) =>
        TextValueFormatter.Format(MessageArg.Amount("amount", new Money(amount, new Currency(currency))), null, Context);

    // ---- Amount -------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("1500", "GBP", "GBP 1,500.00")]
    [InlineData("135000", "INR", "INR 1,35,000.00")]
    [InlineData("12000", "JPY", "JPY 12,000")]
    [InlineData("1234.5", "BHD", "BHD 1,234.500")]
    [InlineData("-1250", "GBP", "GBP -1,250.00")]
    [InlineData("-125000", "INR", "INR -1,25,000.00")]
    [InlineData("0", "GBP", "GBP 0.00")]
    [InlineData("0", "JPY", "JPY 0")]
    [InlineData("0.5", "GBP", "GBP 0.50")]
    [InlineData("999", "GBP", "GBP 999.00")]
    [InlineData("1000", "INR", "INR 1,000.00")]
    [InlineData("100000", "INR", "INR 1,00,000.00")]
    [InlineData("12345678.9", "INR", "INR 1,23,45,678.90")]
    [InlineData("1234567890.12", "USD", "USD 1,234,567,890.12")]
    [InlineData("99999999999999.9999", "GBP", "GBP 100,000,000,000,000.00")]
    public void Amounts_use_the_currency_minor_units_and_grouping(string amount, string currency, string expected)
    {
        Assert.Equal(expected, Amount(decimal.Parse(amount, CultureInfo.InvariantCulture), currency));
    }

    [Fact]
    public void Code_and_amount_are_joined_by_a_plain_space()
    {
        var text = Amount(1500m, "GBP");

        Assert.Equal(' ', text[3]);
        Assert.Equal(' ', text[3]);
    }

    [Theory]
    [InlineData("-0.001", "GBP")]
    [InlineData("-0.4", "JPY")]
    public void An_amount_that_shows_as_zero_never_carries_a_sign(string amount, string currency)
    {
        Assert.DoesNotContain("-", Amount(decimal.Parse(amount, CultureInfo.InvariantCulture), currency), StringComparison.Ordinal);
    }

    [Fact]
    public void Negative_zero_never_carries_a_sign()
    {
        var negativeZero = decimal.Negate(0.00m);

        Assert.Equal("GBP 0.00", Amount(negativeZero, "GBP"));
    }

    [Fact]
    public void Minor_units_come_from_the_context()
    {
        var context = new FakeTextValueContext(new Dictionary<string, int> { ["GBP"] = 3 });

        var text = TextValueFormatter.Format(MessageArg.Amount("amount", new Money(1500m, new Currency("GBP"))), null, context);

        Assert.Equal("GBP 1,500.000", text);
    }

    // ---- Other kinds --------------------------------------------------------------------------------------

    [Fact]
    public void Text_and_code_are_output_as_is()
    {
        Assert.Equal("Priya Fernsby", TextValueFormatter.Format(MessageArg.Text("name", "Priya Fernsby"), null, Context));
        Assert.Equal("SIM-0042", TextValueFormatter.Format(MessageArg.Code("code", "SIM-0042"), null, Context));
    }

    [Theory]
    [InlineData(1000L, "1000")]
    [InlineData(0L, "0")]
    [InlineData(-42L, "-42")]
    [InlineData(1234567L, "1234567")]
    public void Numbers_are_invariant_integers_without_grouping(long value, string expected)
    {
        Assert.Equal(expected, TextValueFormatter.Format(MessageArg.Number("count", value), null, Context));
    }

    [Theory]
    [InlineData(2026, 12, 14, "14 Dec 2026")]
    [InlineData(2026, 9, 1, "1 Sep 2026")]
    [InlineData(2027, 1, 31, "31 Jan 2027")]
    public void Dates_use_invariant_month_abbreviations(int year, int month, int day, string expected)
    {
        Assert.Equal(expected, TextValueFormatter.Format(MessageArg.Date("on", new DateOnly(year, month, day)), null, Context));
    }

    [Theory]
    [InlineData("time", "23:42")]
    [InlineData("date", "14 Dec 2026")]
    [InlineData("dateTime", "14 Dec 2026 23:42")]
    public void Instants_are_converted_to_UTC_then_formatted_by_spec(string spec, string expected)
    {
        // 15 Dec 2026 05:12 at +05:30 is 14 Dec 2026 23:42 UTC: the date also changes.
        var instant = new DateTimeOffset(2026, 12, 15, 5, 12, 0, TimeSpan.FromHours(5.5));

        Assert.Equal(expected, TextValueFormatter.Format(MessageArg.Instant("at", instant), spec, Context));
    }

    [Fact]
    public void An_instant_without_a_spec_is_malformed()
    {
        var arg = MessageArg.Instant("at", DateTimeOffset.UnixEpoch);

        var error = Assert.Throws<TemplateFormatException>(() => TextValueFormatter.Format(arg, null, Context));
        Assert.Contains("at", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("time")]
    [InlineData("date")]
    [InlineData("dateTime")]
    public void A_spec_on_a_value_that_is_not_an_instant_is_malformed(string spec)
    {
        Assert.Throws<TemplateFormatException>(() => TextValueFormatter.Format(MessageArg.Date("on", new DateOnly(2026, 12, 14)), spec, Context));
        Assert.Throws<TemplateFormatException>(() => TextValueFormatter.Format(MessageArg.Text("name", "x"), spec, Context));
    }

    [Fact]
    public void Enum_names_come_from_the_context()
    {
        Assert.Equal("enum:DayOfWeek.Monday", TextValueFormatter.Format(MessageArg.Enum("day", DayOfWeek.Monday), null, Context));
    }

    [Fact]
    public void Labels_pass_the_label_kind_and_the_code_string_to_the_context()
    {
        var arg = MessageArg.Label("reason", ReferenceLabelKind.DeclineReason, "PolicyExclusion");

        Assert.Equal("label:DeclineReason.PolicyExclusion", TextValueFormatter.Format(arg, null, Context));
    }

    // ---- Culture independence (LD-29) ---------------------------------------------------------------------

    [Theory]
    [InlineData("fr-FR")]
    [InlineData("de-DE")]
    [InlineData("hi-IN")]
    [InlineData("ar-SA")]
    public void Output_is_unchanged_under_a_non_invariant_current_culture(string culture)
    {
        var saved = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);

            Assert.Equal("GBP 1,500.00", Amount(1500m, "GBP"));
            Assert.Equal("INR -1,25,000.00", Amount(-125000m, "INR"));
            Assert.Equal("BHD 1,234.500", Amount(1234.5m, "BHD"));
            Assert.Equal("1234567", TextValueFormatter.Format(MessageArg.Number("count", 1234567), null, Context));
            Assert.Equal("14 Dec 2026", TextValueFormatter.Format(MessageArg.Date("on", new DateOnly(2026, 12, 14)), null, Context));
            Assert.Equal(
                "14 Dec 2026 23:42",
                TextValueFormatter.Format(MessageArg.Instant("at", new DateTimeOffset(2026, 12, 14, 23, 42, 0, TimeSpan.Zero)), "dateTime", Context));
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = saved;
        }
    }
}

/// <summary>
/// A test <see cref="ITextValueContext"/>: minor units from a table (GBP, USD, INR 2; JPY 0; BHD 3 by default), enum
/// names as <c>enum:Type.Value</c>, labels as <c>label:Kind.code</c>, so tests can see what the formatter passed.
/// </summary>
internal sealed class FakeTextValueContext(IReadOnlyDictionary<string, int>? minorUnits = null) : ITextValueContext
{
    private readonly IReadOnlyDictionary<string, int> minorUnits = minorUnits ?? new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["GBP"] = 2,
        ["USD"] = 2,
        ["INR"] = 2,
        ["JPY"] = 0,
        ["BHD"] = 3,
    };

    public int MinorUnits(string currency) => minorUnits[currency];

    public string EnumName(Enum value) => $"enum:{value.GetType().Name}.{value}";

    public string ReferenceLabel(ReferenceLabelKind kind, string code) => $"label:{kind}.{code}";
}
