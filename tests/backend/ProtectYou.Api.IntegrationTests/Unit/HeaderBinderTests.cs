using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using ProtectYou.Api.Common;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.IntegrationTests.Unit;

/// <summary>
/// Task T3.09: <see cref="IdempotencyKeyBinder"/> and <see cref="IfMatchBinder"/> (CP-2; "T3.09 blocker ruling" item 3).
/// Pure: no host, no database. Each refusal is an <see cref="ApiErrors"/> value with a <see cref="ValidationRules"/>
/// token and the header name as its field (H52); the binders' own check order is proven here, the end-to-end precedence
/// in T6.01.
/// </summary>
public sealed class HeaderBinderTests
{
    [Theory]
    [InlineData("k")]
    [InlineData("3f2b8c1e-6a4d-4e2f-9b1a-0c5d7e8f9a10")]
    [InlineData(" !\"#$%&'()*+,-./09:;<=>?@AZ[\\]^_`az{|}~")]
    public void A_printable_ascii_key_binds_as_received(string key)
    {
        var result = IdempotencyKeyBinder.Bind(Headers(IdempotencyKeyBinder.HeaderName, key));

        Assert.True(result.IsSuccess);
        Assert.Equal(key, result.Value);
    }

    [Fact]
    public void A_key_of_exactly_100_characters_binds()
    {
        var key = new string('a', IdempotencyKeyBinder.MaxLength);

        Assert.Equal(key, IdempotencyKeyBinder.Bind(Headers(IdempotencyKeyBinder.HeaderName, key)).Value);
    }

    [Fact]
    public void No_header_no_value_or_an_empty_value_is_idempotency_key_required()
    {
        AssertCode(ApiErrors.IdempotencyKeyRequiredCode, IdempotencyKeyBinder.Bind(new HeaderDictionary()));
        AssertCode(ApiErrors.IdempotencyKeyRequiredCode, IdempotencyKeyBinder.Bind(Headers(IdempotencyKeyBinder.HeaderName, StringValues.Empty)));
        AssertCode(ApiErrors.IdempotencyKeyRequiredCode, IdempotencyKeyBinder.Bind(Headers(IdempotencyKeyBinder.HeaderName, string.Empty)));
    }

    [Fact]
    public void A_key_longer_than_100_characters_is_too_long()
    {
        var result = IdempotencyKeyBinder.Bind(Headers(IdempotencyKeyBinder.HeaderName, new string('a', IdempotencyKeyBinder.MaxLength + 1)));

        AssertField(result, IdempotencyKeyBinder.HeaderName, ValidationRules.TooLong);
    }

    [Theory]
    [InlineData("tab\there")]
    [InlineData("new\nline")]
    [InlineData("caf\u00e9")]
    [InlineData("del\u007f")]
    public void A_key_with_a_character_outside_printable_ascii_is_invalid(string key)
    {
        AssertField(IdempotencyKeyBinder.Bind(Headers(IdempotencyKeyBinder.HeaderName, key)), IdempotencyKeyBinder.HeaderName, ValidationRules.Invalid);
    }

    [Fact]
    public void More_than_one_key_value_is_invalid_even_when_one_is_empty()
    {
        AssertField(
            IdempotencyKeyBinder.Bind(Headers(IdempotencyKeyBinder.HeaderName, new StringValues(["a", "b"]))),
            IdempotencyKeyBinder.HeaderName,
            ValidationRules.Invalid);
        AssertField(
            IdempotencyKeyBinder.Bind(Headers(IdempotencyKeyBinder.HeaderName, new StringValues(["", "b"]))),
            IdempotencyKeyBinder.HeaderName,
            ValidationRules.Invalid);
    }

    [Fact]
    public void Length_is_checked_before_characters()
    {
        var result = IdempotencyKeyBinder.Bind(Headers(IdempotencyKeyBinder.HeaderName, new string('\t', IdempotencyKeyBinder.MaxLength + 1)));

        AssertField(result, IdempotencyKeyBinder.HeaderName, ValidationRules.TooLong);
    }

    [Theory]
    [InlineData("\"5\"", 5)]
    [InlineData("\"0\"", 0)]
    [InlineData("\"007\"", 7)]
    [InlineData("\"2147483647\"", int.MaxValue)]
    public void A_quoted_integer_binds_to_the_version(string header, int expected)
    {
        var result = IfMatchBinder.Bind(Headers(IfMatchBinder.HeaderName, header));

        Assert.True(result.IsSuccess);
        Assert.Equal(expected, result.Value);
    }

    [Fact]
    public void No_header_no_value_or_a_single_empty_value_is_if_match_required()
    {
        AssertCode(ApiErrors.IfMatchRequiredCode, IfMatchBinder.Bind(new HeaderDictionary()));
        AssertCode(ApiErrors.IfMatchRequiredCode, IfMatchBinder.Bind(Headers(IfMatchBinder.HeaderName, StringValues.Empty)));
        AssertCode(ApiErrors.IfMatchRequiredCode, IfMatchBinder.Bind(Headers(IfMatchBinder.HeaderName, string.Empty)));
    }

    [Theory]
    [InlineData("5")]
    [InlineData("W/\"5\"")]
    [InlineData("*")]
    [InlineData("\"-5\"")]
    [InlineData("\"+5\"")]
    [InlineData("\" 5\"")]
    [InlineData("\"5 \"")]
    [InlineData("\"1 2\"")]
    [InlineData("\"5\", \"6\"")]
    [InlineData("\"\"")]
    [InlineData("\"")]
    [InlineData("\"2147483648\"")]
    [InlineData("\"12345678901\"")]
    [InlineData("\"5.0\"")]
    [InlineData("\"\u0665\"")]
    public void A_value_that_is_not_a_quoted_integer_is_invalid(string header)
    {
        AssertField(IfMatchBinder.Bind(Headers(IfMatchBinder.HeaderName, header)), IfMatchBinder.HeaderName, ValidationRules.Invalid);
    }

    [Fact]
    public void More_than_one_if_match_value_is_invalid()
    {
        AssertField(
            IfMatchBinder.Bind(Headers(IfMatchBinder.HeaderName, new StringValues(["\"5\"", "\"6\""]))),
            IfMatchBinder.HeaderName,
            ValidationRules.Invalid);
    }

    private static HeaderDictionary Headers(string name, StringValues values) => new() { [name] = values };

    private static void AssertCode<T>(string code, Result<T> result)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(code, result.Error.Code);
        Assert.Null(result.Error.Variant);
    }

    private static void AssertField<T>(Result<T> result, string field, string rule)
    {
        AssertCode(ApiErrors.ValidationFailedCode, result);
        var errors = Assert.IsAssignableFrom<IReadOnlyList<FieldError>>(result.Error.Details[ApiErrors.ErrorsDetail]);
        var error = Assert.Single(errors);
        Assert.Equal(field, error.Field);
        Assert.Equal(rule, error.Rule);
    }
}
