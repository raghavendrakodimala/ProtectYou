using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Errors;

/// <summary>
/// JSON options and the validation rewriter (Task T3.02; API conventions: camelCase, enums as strings through
/// <c>ConfigureHttpJsonOptions</c>; LLD-2.11 "<c>ProblemDetailsMapper</c> and validation"; SEC-11). T3.02b: enums on
/// input take defined names only, and the framework's JSON-path keys fold into one <c>body</c> entry. Needs no database.
/// </summary>
public sealed class JsonOptionsTests
{
    [Fact]
    public async Task The_record_probe_writes_camelCase_names_and_enum_values_as_strings()
    {
        await using var factory = new ProbeWorkbenchFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/probe/record", UriKind.Relative), TestContext.Current.CancellationToken);
        var raw = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("""{"pascalName":"Value","status":"InAssessment"}""", raw);
    }

    [Fact]
    public async Task A_framework_validation_failure_becomes_VALIDATION_FAILED_with_resource_messages_and_no_echo()
    {
        await using var factory = new ProbeWorkbenchFactory();
        using var client = factory.CreateClient();
        const string Submitted = "<b>secret-note-value</b>";
        using var content = new StringContent(
            $$"""{"note":"{{Submitted}}","digits":"abc-echo-me"}""", Encoding.UTF8, "application/json");

        using var response = await client.PostAsync(new Uri("/probe/json", UriKind.Relative), content, TestContext.Current.CancellationToken);
        var raw = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var body = JsonNode.Parse(raw)!.AsObject();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("VALIDATION_FAILED", (string?)body["code"]);
        Assert.Equal("https://protectyou.local/problems/validation-failed", (string?)body["type"]);
        Assert.Equal("Invalid request", (string?)body["title"]);
        Assert.Equal("The request is incomplete or malformed.", (string?)body["detail"]);
        Assert.Equal(400, (int?)body["status"]);
        Assert.Matches("^[0-9a-f]{32}$", (string?)body["traceId"]);
        var errors = body["errors"]!.AsObject();
        Assert.Equal("A follow-up date is required.", (string?)errors["followUpDate"]![0]);
        Assert.Equal("This value is too long.", (string?)errors["note"]![0]);
        Assert.Equal("This value isn't valid.", (string?)errors["digits"]![0]);
        Assert.DoesNotContain("secret-note-value", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("abc-echo-me", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("NotARealToken", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("TooLong\"", raw, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_body_that_does_not_parse_gets_VALIDATION_FAILED_without_echoing_the_parser_message()
    {
        var (raw, _) = await PostBodyAsync("""{"followUpDate": 5, "note": "echo-me"}""");

        Assert.DoesNotContain("echo-me", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("System.", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("could not be converted", raw, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"followUpDate":"2026-12-20","status":7}""")]
    [InlineData("""{"followUpDate":"2026-12-20","status":"NotAStatus"}""")]
    public async Task A_numeric_or_unknown_enum_value_gets_one_body_entry(string json)
    {
        var (raw, _) = await PostBodyAsync(json);

        Assert.DoesNotContain("NotAStatus", raw, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"followUpDate":""")]
    [InlineData("""not json at all""")]
    [InlineData("""[1, 2]""")]
    public async Task A_body_that_is_not_valid_JSON_gets_one_body_entry(string json)
    {
        await PostBodyAsync(json);
    }

    [Fact]
    public async Task A_defined_enum_name_binds()
    {
        await using var factory = new ProbeWorkbenchFactory();
        using var client = factory.CreateClient();
        using var content = new StringContent("""{"followUpDate":"2026-12-20","status":"InAssessment"}""", Encoding.UTF8, "application/json");

        using var response = await client.PostAsync(new Uri("/probe/json", UriKind.Relative), content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    /// <summary>
    /// Posts <paramref name="json"/> to the JSON probe and asserts 400 <c>VALIDATION_FAILED</c> with exactly one
    /// <c>errors</c> entry, <c>body</c>, message "This value isn't valid.", and no <c>$</c>-prefixed key anywhere.
    /// </summary>
    private static async Task<(string Raw, JsonObject Body)> PostBodyAsync(string json)
    {
        await using var factory = new ProbeWorkbenchFactory();
        using var client = factory.CreateClient();
        using var content = new StringContent(json, Encoding.UTF8, "application/json");

        using var response = await client.PostAsync(new Uri("/probe/json", UriKind.Relative), content, TestContext.Current.CancellationToken);
        var raw = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var body = JsonNode.Parse(raw)!.AsObject();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("VALIDATION_FAILED", (string?)body["code"]);
        var entry = Assert.Single(body["errors"]!.AsObject());
        Assert.Equal("body", entry.Key);
        Assert.Equal("This value isn't valid.", (string?)Assert.Single(entry.Value!.AsArray()));
        Assert.DoesNotContain("\"$", raw, StringComparison.Ordinal);
        return (raw, body);
    }
}
