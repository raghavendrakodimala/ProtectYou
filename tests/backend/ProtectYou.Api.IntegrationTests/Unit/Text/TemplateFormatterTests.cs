using System.Globalization;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Text.Formatting;

namespace ProtectYou.Api.IntegrationTests.Unit.Text;

/// <summary>
/// The named-placeholder formatter (LLD-2.11 "Named-placeholder formatter", LD-25, T-FMT, T-INJ formatter part): the
/// string entry point (Task T0.06a) and the typed entry point (Task T3.01c): single pass, <c>{{ }}</c>, strictness,
/// injection, specs by kind. Tested once, through Infrastructure's copy (the Api's linked copy is the same source,
/// T-LINK).
/// </summary>
public sealed class TemplateFormatterTests
{
    private const string Key = "Test.Key";

    private static Dictionary<string, string> Values(params (string Name, string Value)[] values) =>
        values.ToDictionary(v => v.Name, v => v.Value, StringComparer.Ordinal);

    // ---- Filling ------------------------------------------------------------------------------------------

    [Fact]
    public void Fills_every_placeholder_including_repeats()
    {
        var text = TemplateFormatter.Fill(Key, "{a} and {b}, then {a} again.", Values(("a", "one"), ("b", "two")));

        Assert.Equal("one and two, then one again.", text);
    }

    [Fact]
    public void Template_without_placeholders_is_returned_as_is()
    {
        Assert.Equal("Plain text: no braces.", TemplateFormatter.Fill(Key, "Plain text: no braces.", Values()));
        Assert.Equal(string.Empty, TemplateFormatter.Fill(Key, string.Empty, Values()));
    }

    [Fact]
    public void Doubled_braces_are_literal_braces()
    {
        var text = TemplateFormatter.Fill(Key, "{{literal}} {name} }}{{", Values(("name", "x")));

        Assert.Equal("{literal} x }{", text);
    }

    [Fact]
    public void Names_are_case_sensitive()
    {
        Assert.Throws<TemplateFormatException>(() => TemplateFormatter.Fill(Key, "{Name}", Values(("name", "x"))));
    }

    // ---- Single pass and injection (T-INJ) ----------------------------------------------------------------

    [Theory]
    [InlineData("{assignee}")]
    [InlineData("{{")]
    [InlineData("}}")]
    [InlineData("<script>alert(1)</script>")]
    [InlineData("&amp;")]
    [InlineData("{b}")]
    public void Values_are_output_literally_and_once(string value)
    {
        var text = TemplateFormatter.Fill(Key, "[{a}|{b}]", Values(("a", value), ("b", "B")));

        Assert.Equal($"[{value}|B]", text);
    }

    // ---- Strictness ---------------------------------------------------------------------------------------

    [Fact]
    public void Placeholder_without_argument_throws_naming_key_and_placeholder()
    {
        var error = Assert.Throws<TemplateFormatException>(() => TemplateFormatter.Fill(Key, "{a} {missing}", Values(("a", "secret-value"))));

        Assert.Contains(Key, error.Message, StringComparison.Ordinal);
        Assert.Contains("missing", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-value", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Argument_no_placeholder_uses_throws_without_echoing_values()
    {
        var error = Assert.Throws<TemplateFormatException>(() => TemplateFormatter.Fill(Key, "{a}", Values(("a", "x"), ("extra", "secret-value"))));

        Assert.Contains(Key, error.Message, StringComparison.Ordinal);
        Assert.Contains("extra", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-value", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("unclosed {name")]
    [InlineData("empty {} name")]
    [InlineData("stray } brace")]
    [InlineData("digit first {1a}")]
    [InlineData("bad char {a-b}")]
    [InlineData("space {a b}")]
    [InlineData("unknown spec {a:currency}")]
    [InlineData("empty spec {a:}")]
    [InlineData("nested {a{b}}")]
    public void Malformed_templates_throw(string template)
    {
        var error = Assert.Throws<TemplateFormatException>(() => TemplateFormatter.Fill(Key, template, Values(("a", "x"), ("name", "y"))));
        Assert.Contains(Key, error.Message, StringComparison.Ordinal);

        Assert.Throws<TemplateFormatException>(() => TemplateFormatter.Placeholders(template));
    }

    [Theory]
    [InlineData("{at:time}")]
    [InlineData("{at:date}")]
    [InlineData("{at:dateTime}")]
    public void Instant_specs_are_valid_syntax_but_not_for_string_values(string template)
    {
        Assert.Equal(["at"], TemplateFormatter.Placeholders(template));

        Assert.Throws<TemplateFormatException>(() => TemplateFormatter.Fill(Key, template, Values(("at", "10:42"))));
    }

    // ---- Placeholders -------------------------------------------------------------------------------------

    [Fact]
    public void Placeholders_are_distinct_in_order_of_first_appearance()
    {
        Assert.Equal(["b", "a", "c2"], TemplateFormatter.Placeholders("{b} {{x}} {a} {b} {c2:date}"));
        Assert.Empty(TemplateFormatter.Placeholders("no placeholders {{here}}"));
    }

    // ---- Typed entry point (T3.01c) -----------------------------------------------------------------------

    private static readonly FakeTextValueContext Context = new();

    private static string FillTyped(string template, params MessageArg[] args) =>
        TemplateFormatter.Fill(Key, template, args, Context);

    [Fact]
    public void Typed_fill_formats_each_argument_by_kind()
    {
        var at = new DateTimeOffset(2026, 12, 15, 5, 12, 0, TimeSpan.FromHours(5.5));

        var text = FillTyped(
            "{name} paid {amount} on {on}; logged {at:dateTime} ({at:time}, {at:date}); {count} items; {status}; {reason}; {market}.",
            MessageArg.Text("name", "Priya Fernsby"),
            MessageArg.Amount("amount", new Money(135000m, new Currency("INR"))),
            MessageArg.Date("on", new DateOnly(2026, 12, 14)),
            MessageArg.Instant("at", at),
            MessageArg.Number("count", 1000),
            MessageArg.Enum("status", DayOfWeek.Friday),
            MessageArg.Label("reason", ReferenceLabelKind.DeclineReason, "PolicyExclusion"),
            MessageArg.Code("market", "UK"));

        Assert.Equal(
            "Priya Fernsby paid INR 1,35,000.00 on 14 Dec 2026; logged 14 Dec 2026 23:42 (23:42, 14 Dec 2026); 1000 items; "
                + "enum:DayOfWeek.Friday; label:DeclineReason.PolicyExclusion; UK.",
            text);
    }

    [Fact]
    public void Typed_fill_keeps_doubled_braces_literal_and_fills_repeats()
    {
        Assert.Equal("{x} a a }", FillTyped("{{x}} {v} {v} }}", MessageArg.Text("v", "a")));
        Assert.Equal("Plain.", FillTyped("Plain."));
    }

    [Theory]
    [InlineData("{assignee}")]
    [InlineData("{{")]
    [InlineData("}}")]
    [InlineData("<script>alert(1)</script>")]
    [InlineData("&amp;")]
    [InlineData("{b}")]
    public void Typed_values_are_output_literally_and_once(string value)
    {
        var text = FillTyped("[{a}|{b}]", MessageArg.Text("a", value), MessageArg.Text("b", "B"));

        Assert.Equal($"[{value}|B]", text);
    }

    [Fact]
    public void Typed_label_and_code_values_are_output_literally()
    {
        var text = FillTyped("{c} {l}", MessageArg.Code("c", "{assignee}"), MessageArg.Label("l", ReferenceLabelKind.DocumentType, "{{x}}"));

        Assert.Equal("{assignee} label:DocumentType.{{x}}", text);
    }

    [Fact]
    public void Typed_placeholder_without_argument_throws_naming_key_and_placeholder()
    {
        var error = Assert.Throws<TemplateFormatException>(() => FillTyped("{a} {missing}", MessageArg.Text("a", "secret-value")));

        Assert.Contains(Key, error.Message, StringComparison.Ordinal);
        Assert.Contains("missing", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-value", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Typed_argument_no_placeholder_uses_throws_without_echoing_values()
    {
        var error = Assert.Throws<TemplateFormatException>(() =>
            FillTyped("{a}", MessageArg.Text("a", "x"), MessageArg.Text("extra", "secret-value"), MessageArg.Amount("more", new Money(1500m, new Currency("GBP")))));

        Assert.Contains(Key, error.Message, StringComparison.Ordinal);
        Assert.Contains("extra", error.Message, StringComparison.Ordinal);
        Assert.Contains("more", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-value", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("1,500", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Typed_argument_given_twice_throws()
    {
        var error = Assert.Throws<TemplateFormatException>(() => FillTyped("{a}", MessageArg.Text("a", "x"), MessageArg.Text("a", "secret-value")));

        Assert.Contains(Key, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-value", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("unclosed {a")]
    [InlineData("empty {} name")]
    [InlineData("stray } brace")]
    [InlineData("unknown spec {a:currency}")]
    [InlineData("empty spec {a:}")]
    [InlineData("nested {a{b}}")]
    public void Typed_malformed_templates_throw(string template)
    {
        var error = Assert.Throws<TemplateFormatException>(() => FillTyped(template, MessageArg.Text("a", "x")));

        Assert.Contains(Key, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Typed_instant_without_spec_is_malformed()
    {
        var error = Assert.Throws<TemplateFormatException>(() => FillTyped("{at}", MessageArg.Instant("at", DateTimeOffset.UnixEpoch)));

        Assert.Contains(Key, error.Message, StringComparison.Ordinal);
        Assert.Contains("at", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{v:time}")]
    [InlineData("{v:date}")]
    [InlineData("{v:dateTime}")]
    public void Typed_spec_on_a_value_that_is_not_an_instant_is_malformed(string template)
    {
        Assert.Throws<TemplateFormatException>(() => FillTyped(template, MessageArg.Date("v", new DateOnly(2026, 12, 14))));
        Assert.Throws<TemplateFormatException>(() => FillTyped(template, MessageArg.Amount("v", new Money(1m, new Currency("GBP")))));
        Assert.Throws<TemplateFormatException>(() => FillTyped(template, MessageArg.Text("v", "x")));
    }

    [Fact]
    public void Typed_output_is_unchanged_under_a_non_invariant_current_culture()
    {
        const string template = "{amount} {on} {at:dateTime} {count}";
        MessageArg[] args =
        [
            MessageArg.Amount("amount", new Money(-1250m, new Currency("GBP"))),
            MessageArg.Date("on", new DateOnly(2026, 12, 14)),
            MessageArg.Instant("at", new DateTimeOffset(2026, 12, 14, 10, 42, 0, TimeSpan.Zero)),
            MessageArg.Number("count", 12000),
        ];
        var invariant = TemplateFormatter.Fill(Key, template, args, Context);

        var saved = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de-DE");

            Assert.Equal(invariant, TemplateFormatter.Fill(Key, template, args, Context));
            Assert.Equal("GBP -1,250.00 14 Dec 2026 14 Dec 2026 10:42 12000", invariant);
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = saved;
        }
    }
}
