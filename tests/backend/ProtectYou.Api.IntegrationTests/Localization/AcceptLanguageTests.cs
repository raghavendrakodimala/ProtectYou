using System.Text.Json.Nodes;
using System.Net;
using ProtectYou.Api.IntegrationTests.Commands;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Localization;

/// <summary>
/// T-CULT, text part (Task T3.02; LLD-2.11 "Culture wiring" and "Resolution"; SQ-13; LD-24, LD-29): with only English
/// resources, <c>Accept-Language: fr-FR</c> and <c>de</c> give the same English <c>title</c> and <c>detail</c> on the
/// <c>/api</c> fallback and on the throwing probe (whose handler runs outside request localization but reads the
/// request's culture feature). The format and parsing part is added in T6.04. Needs no database.
/// </summary>
public sealed class AcceptLanguageTests
{
    public static TheoryData<string, string, string, string> Cases => new()
    {
        { "/api/does-not-exist", "fr-FR", "Not found", "There is no such address." },
        { "/api/does-not-exist", "de", "Not found", "There is no such address." },
        { "/api/claims/UK<bad>", "fr-FR", "Claim not found", "No claim has this number." },
        { "/probe/throw", "fr-FR", "Unexpected error", "Something went wrong. Try again." },
        { "/probe/throw", "de", "Unexpected error", "Something went wrong. Try again." },
        { "/probe/throw", "fr-FR, de;q=0.8", "Unexpected error", "Something went wrong. Try again." },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Another_requested_language_gives_the_same_English_title_and_detail(
        string path, string language, string title, string detail)
    {
        var english = await Get(path, "en");
        var other = await Get(path, language);

        Assert.Equal(title, (string?)other["title"]);
        Assert.Equal(detail, (string?)other["detail"]);
        Assert.Equal((string?)english["title"], (string?)other["title"]);
        Assert.Equal((string?)english["detail"], (string?)other["detail"]);
        Assert.Equal((string?)english["code"], (string?)other["code"]);
    }

    private static async Task<JsonObject> Get(string path, string language)
    {
        await using var factory = new ProbeWorkbenchFactory();
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        request.Headers.AcceptLanguage.ParseAdd(language);

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.False(response.Headers.Contains("Content-Language"));
        return JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!.AsObject();
    }
}

/// <summary>
/// T-CULT, format and parsing part (Task T6.04; LLD-2.11 T-CULT "same formats, same parsing"; LD-29; API conventions
/// "Language"): <c>Accept-Language: fr-FR</c> and <c>de</c> on E21 give the same figures and money strings as without the
/// header, <c>1.234,50</c> is refused with the same <c>AMOUNT_INVALID</c> English detail, and <c>1234.50</c> is accepted
/// the same way. Reads only, so the demo data is seeded once per class.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class AcceptLanguageReserveTests(ReserveTests.Host host) : IClassFixture<ReserveTests.Host>
{
    private const string Claim = "UK-MOT-000124";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("fr-FR")]
    [InlineData("de")]
    [InlineData("fr-FR, de;q=0.8")]
    public async Task Another_requested_language_gives_the_same_figures_and_money_strings(string language)
    {
        var plain = await Send("""{"costType":"Indemnity","newTotal":"1234.50"}""", null);
        var other = await Send("""{"costType":"Indemnity","newTotal":"1234.50"}""", language);

        Assert.Equal(HttpStatusCode.OK, plain.Status);
        Assert.Equal(HttpStatusCode.OK, other.Status);
        Assert.Equal("-1265.50", (string?)other.Body["delta"]!["amount"]);
        Assert.Equal("1234.50", (string?)other.Body["newTotal"]!["amount"]);
        Assert.Equal(plain.Body.ToJsonString(), other.Body.ToJsonString());
    }

    [Theory]
    [InlineData("fr-FR")]
    [InlineData("de")]
    public async Task The_comma_decimal_form_is_refused_the_same_way_under_any_language(string language)
    {
        var plain = await Send("""{"costType":"Indemnity","newTotal":"1.234,50"}""", null);
        var other = await Send("""{"costType":"Indemnity","newTotal":"1.234,50"}""", language);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, plain.Status);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, other.Status);
        Assert.Equal("AMOUNT_INVALID", (string?)other.Body["code"]);
        Assert.Equal((string?)plain.Body["title"], (string?)other.Body["title"]);
        Assert.Equal((string?)plain.Body["detail"], (string?)other.Body["detail"]);
    }

    private async Task<(HttpStatusCode Status, JsonObject Body)> Send(string json, string? language)
    {
        using var response = await host.PostAsync(Claim, host.AdjusterA, json, language);
        Assert.False(response.Headers.Contains("Content-Language"));
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync(Cancellation))!.AsObject();
        body.Remove("traceId");
        return (response.StatusCode, body);
    }
}
