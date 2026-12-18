using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Tests.SharedKernel;

/// <summary>
/// Unit tests for <see cref="BoundedText"/> (T2.02; INV-37, DOM-31, DOM-53, AC-46.4, AC-48.4): 1–4000 by default, from
/// the <see cref="LengthRule"/> passed in.
/// </summary>
public sealed class BoundedTextTests
{
    private static readonly LengthRule Default = new(1, 4000);

    [Theory]
    [InlineData(1)]
    [InlineData(4000)]
    public void A_text_inside_the_rule_is_accepted(int length)
    {
        var raw = new string('t', length);

        var result = BoundedText.Create(raw, Default, "text");

        Assert.True(result.IsSuccess);
        Assert.Equal(raw, result.Value.Value);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4001)]
    public void A_text_outside_the_rule_is_refused_naming_the_field(int length)
    {
        AssertRefused(BoundedText.Create(new string('t', length), Default, "text"), 1, 4000, "text");
    }

    [Fact]
    public void A_missing_text_is_refused()
    {
        AssertRefused(BoundedText.Create(null, Default, "text"), 1, 4000, "text");
    }

    [Fact]
    public void The_limits_and_field_follow_the_arguments()
    {
        var rule = new LengthRule(2, 3);

        Assert.True(BoundedText.Create("ab", rule, "body").IsSuccess);
        AssertRefused(BoundedText.Create("abcd", rule, "body"), 2, 3, "body");
    }

    private static void AssertRefused(Result<BoundedText> result, long min, long max, string field)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal("TEXT_LENGTH_INVALID", result.Error.Code);
        Assert.Equal(["min", "max"], result.Error.Args.Select(a => a.Name));
        Assert.Equal([min, max], result.Error.Args.Select(a => (long)a.Value));
        Assert.Equal(field, result.Error.Details["field"]);
    }
}
