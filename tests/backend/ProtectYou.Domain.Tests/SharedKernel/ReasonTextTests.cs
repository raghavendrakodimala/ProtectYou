using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Tests.SharedKernel;

/// <summary>
/// Unit tests for <see cref="ReasonText"/> (T2.02; INV-36, FR-39, AC-27.1): the limits come from the
/// <see cref="LengthRule"/> passed in, never from literals in the Domain.
/// </summary>
public sealed class ReasonTextTests
{
    private static readonly LengthRule Default = new(10, 1000);

    [Theory]
    [InlineData(10)]
    [InlineData(11)]
    [InlineData(999)]
    [InlineData(1000)]
    public void A_reason_inside_the_rule_is_accepted(int length)
    {
        var raw = new string('r', length);

        var result = ReasonText.Create(raw, Default, "reason");

        Assert.True(result.IsSuccess);
        Assert.Equal(raw, result.Value.Value);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(9)]
    [InlineData(1001)]
    public void A_reason_outside_the_rule_is_refused(int length)
    {
        AssertRefused(ReasonText.Create(new string('r', length), Default, "reason"), 10, 1000, "reason");
    }

    [Fact]
    public void A_missing_reason_is_refused()
    {
        AssertRefused(ReasonText.Create(null, Default, "reason"), 10, 1000, "reason");
    }

    [Fact]
    public void The_limits_follow_the_configured_rule()
    {
        var rule = new LengthRule(3, 5);

        Assert.True(ReasonText.Create("abc", rule, "reason").IsSuccess);
        Assert.True(ReasonText.Create("abcde", rule, "reason").IsSuccess);
        AssertRefused(ReasonText.Create("ab", rule, "reason"), 3, 5, "reason");
        AssertRefused(ReasonText.Create("abcdef", rule, "reason"), 3, 5, "reason");
    }

    [Theory]
    [InlineData("reason")]
    [InlineData("coverageOverrideReason")]
    [InlineData("customerExplanation")]
    [InlineData("text")]
    public void The_refusal_names_the_request_field_that_carried_the_reason(string field)
    {
        AssertRefused(ReasonText.Create("too short", Default, field), 10, 1000, field);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void A_blank_field_name_is_a_programming_error(string field)
    {
        Assert.Throws<ArgumentException>(() => ReasonText.Create(new string('r', 20), Default, field));
    }

    [Fact]
    public void A_null_field_name_is_a_programming_error()
    {
        Assert.Throws<ArgumentNullException>(() => ReasonText.Create(new string('r', 20), Default, null!));
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(5, 4)]
    public void A_length_rule_outside_one_to_max_throws(int min, int max)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new LengthRule(min, max));
    }

    private static void AssertRefused(Result<ReasonText> result, long min, long max, string field)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal("REASON_LENGTH_INVALID", result.Error.Code);
        Assert.Equal(["min", "max"], result.Error.Args.Select(a => a.Name));
        Assert.All(result.Error.Args, a => Assert.Equal(MessageArgKind.Number, a.Kind));
        Assert.Equal([min, max], result.Error.Args.Select(a => (long)a.Value));
        Assert.Equal(field, result.Error.Details["field"]);
    }
}
