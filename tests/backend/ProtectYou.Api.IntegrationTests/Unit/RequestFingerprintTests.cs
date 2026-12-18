using System.Text;
using System.Text.Json;
using ProtectYou.Application.Common;

namespace ProtectYou.Api.IntegrationTests.Unit;

/// <summary>
/// Task T3.09: <see cref="RequestFingerprint"/> (CP-3, HLD-6.3; "T3.09 blocker ruling" item 4; Q-07, TA-09). Pure: no
/// host, no database. Stable under key order, white space and escape spelling; different for any value change, another
/// method, route pattern or route value; numbers keep their token text.
/// </summary>
public sealed class RequestFingerprintTests
{
    private const string Post = "POST";
    private const string PickUp = "/api/claims/{claimNumber}/pick-up";
    private const string BackToAssessment = "/api/claims/{claimNumber}/back-to-assessment";
    private const string Payments = "/api/claims/{claimNumber}/payments";

    private static readonly Dictionary<string, string> Claim150 = new() { ["claimNumber"] = "UK-MOT-000150" };

    [Fact]
    public void The_hash_is_64_lowercase_hexadecimal_characters_and_repeatable()
    {
        var first = Compute(Payments, Claim150, """{"amount":"1500.00","currency":"GBP"}""");
        var second = Compute(Payments, Claim150, """{"amount":"1500.00","currency":"GBP"}""");

        Assert.Equal(64, first.Length);
        Assert.Matches("^[0-9a-f]{64}$", first);
        Assert.Equal(first, second);
    }

    [Fact]
    public void Key_order_does_not_change_the_fingerprint_at_any_depth()
    {
        var a = Compute(Payments, Claim150, """{"payee":{"type":"Claimant","name":"A"},"amount":1500.00,"lines":[{"x":1,"y":2}]}""");
        var b = Compute(Payments, Claim150, """{"lines":[{"y":2,"x":1}],"amount":1500.00,"payee":{"name":"A","type":"Claimant"}}""");

        Assert.Equal(a, b);
    }

    [Fact]
    public void White_space_does_not_change_the_fingerprint()
    {
        var compact = Compute(Payments, Claim150, """{"amount":1500.00,"tags":["a","b"]}""");
        var spaced = Compute(Payments, Claim150, "\r\n {  \"amount\" :\t1500.00 ,\n \"tags\" : [ \"a\" , \"b\" ] }  \n");

        Assert.Equal(compact, spaced);
    }

    [Fact]
    public void Escape_spelling_does_not_change_the_fingerprint()
    {
        var plain = Compute(Payments, Claim150, """{"reason":"Ab/c"}""");
        var escaped = Compute(Payments, Claim150, """{"re\u0061son":"\u0041b\/c"}""");

        Assert.Equal(plain, escaped);
    }

    [Theory]
    [InlineData("""{"amount":1500.01,"currency":"GBP"}""")]
    [InlineData("""{"amount":1500.00,"currency":"EUR"}""")]
    [InlineData("""{"amount":1500.00,"currency":"GBP","extra":null}""")]
    [InlineData("""{"amount":1500.00}""")]
    [InlineData("""{"amount":"1500.00","currency":"GBP"}""")]
    [InlineData("""{"amount":1500.00,"currency":"gbp"}""")]
    [InlineData("""{"amount":1500.0,"currency":"GBP"}""")]
    [InlineData("""{"Amount":1500.00,"currency":"GBP"}""")]
    [InlineData("""[1500.00,"GBP"]""")]
    [InlineData("")]
    public void Any_value_change_changes_the_fingerprint(string changed)
    {
        var original = Compute(Payments, Claim150, """{"amount":1500.00,"currency":"GBP"}""");

        Assert.NotEqual(original, Compute(Payments, Claim150, changed));
    }

    [Fact]
    public void Numbers_keep_their_token_text()
    {
        Assert.NotEqual(
            Compute(Payments, Claim150, """{"amount":1500.00}"""),
            Compute(Payments, Claim150, """{"amount":1500.0}"""));
    }

    [Fact]
    public void Array_order_changes_the_fingerprint()
    {
        Assert.NotEqual(
            Compute(Payments, Claim150, """{"ids":[1,2]}"""),
            Compute(Payments, Claim150, """{"ids":[2,1]}"""));
    }

    [Fact]
    public void A_different_route_pattern_with_the_same_values_and_body_changes_the_fingerprint()
    {
        // E23 pick up and E27 back to assessment: both POST, no body, the same claim (ruling item 4, Amendment A).
        Assert.NotEqual(Compute(PickUp, Claim150, string.Empty), Compute(BackToAssessment, Claim150, string.Empty));
    }

    [Fact]
    public void A_changed_route_value_changes_the_fingerprint()
    {
        var other = new Dictionary<string, string> { ["claimNumber"] = "UK-MOT-000151" };

        Assert.NotEqual(Compute(PickUp, Claim150, string.Empty), Compute(PickUp, other, string.Empty));
    }

    [Fact]
    public void Route_value_order_does_not_change_the_fingerprint_but_key_value_framing_does()
    {
        var ab = new Dictionary<string, string> { ["claimNumber"] = "UK-MOT-000150", ["paymentNumber"] = "3" };
        var ba = new Dictionary<string, string> { ["paymentNumber"] = "3", ["claimNumber"] = "UK-MOT-000150" };
        var shifted = new Dictionary<string, string> { ["claimNumber"] = "UK-MOT-0001503", ["paymentNumber"] = string.Empty };

        Assert.Equal(Compute(Payments, ab, string.Empty), Compute(Payments, ba, string.Empty));
        Assert.NotEqual(Compute(Payments, ab, string.Empty), Compute(Payments, shifted, string.Empty));
    }

    [Fact]
    public void The_method_is_compared_without_case_but_a_different_method_changes_the_fingerprint()
    {
        var upper = RequestFingerprint.Compute("POST", PickUp, Claim150, []);

        Assert.Equal(upper, RequestFingerprint.Compute("post", PickUp, Claim150, []));
        Assert.NotEqual(upper, RequestFingerprint.Compute("PUT", PickUp, Claim150, []));
    }

    [Fact]
    public void Repeated_member_names_keep_their_order()
    {
        Assert.NotEqual(
            Compute(Payments, Claim150, """{"a":1,"a":2}"""),
            Compute(Payments, Claim150, """{"a":2,"a":1}"""));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"a":1} {"b":2}""")]
    [InlineData("""{"a":1,}""")]
    [InlineData("""{"a":1""")]
    public void Bytes_that_are_not_one_json_value_throw(string body)
    {
        Assert.ThrowsAny<JsonException>(() => Compute(Payments, Claim150, body));
    }

    [Fact]
    public void Null_arguments_throw()
    {
        Assert.Throws<ArgumentNullException>(() => RequestFingerprint.Compute(null!, PickUp, Claim150, []));
        Assert.Throws<ArgumentNullException>(() => RequestFingerprint.Compute(Post, null!, Claim150, []));
        Assert.Throws<ArgumentNullException>(() => RequestFingerprint.Compute(Post, PickUp, null!, []));
        Assert.Throws<ArgumentNullException>(() =>
            RequestFingerprint.Compute(Post, PickUp, new Dictionary<string, string> { ["claimNumber"] = null! }, []));
    }

    private static string Compute(string routePattern, IReadOnlyDictionary<string, string> routeValues, string body) =>
        RequestFingerprint.Compute(Post, routePattern, routeValues, Encoding.UTF8.GetBytes(body));
}
