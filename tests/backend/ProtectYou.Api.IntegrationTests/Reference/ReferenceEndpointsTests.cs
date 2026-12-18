using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using Npgsql;
using ProtectYou.Api.IntegrationTests.Identity;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Text;

namespace ProtectYou.Api.IntegrationTests.Reference;

/// <summary>
/// Task T3.07: E03 to E05 (design.md "Endpoints", API conventions "Language", LD-27, HLD-9.12; AC-22.x, FR-56, FR-79,
/// FR-117, FR-123, FR-125). Labels are asserted against the <c>ReferenceLabels.resx</c> values; another requested
/// language gives the same English text; <c>businessToday</c> is the UTC date of the fake clock; repairers and vendors
/// are filtered by market; no token is a 401; a missing or unconfigured market is a 400. Calls sign in as the seeded adjuster.a. Reads demo data, so it
/// reseeds first.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class ReferenceEndpointsTests(TestDatabase database) : IAsyncLifetime
{
    private static readonly DateTimeOffset FakeNow = new(2099, 3, 14, 23, 59, 0, TimeSpan.FromHours(-5));

    private readonly IdentityWorkbenchFactory factory = new(database);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await factory.ReseedAsync();

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public async Task Reference_data_carries_the_codes_and_the_resource_labels()
    {
        var labels = new ReferenceLabels();
        var json = await GetJsonAsync("/api/reference", null);

        var declineReasons = json["declineReasons"]!.AsArray();
        Assert.NotEmpty(declineReasons);
        foreach (var reason in declineReasons)
        {
            var code = (string)reason!["code"]!;
            Assert.Equal(labels.Get(ReferenceLabelKind.DeclineReason, code, CultureInfo.InvariantCulture), (string?)reason["label"]);
        }

        var documentTypes = json["documentTypes"]!.AsArray();
        Assert.Equal(
            ["Photo", "RepairEstimate", "Invoice", "PoliceIncidentReport", "ProofOfOwnership", "Correspondence", "Other"],
            documentTypes.Select(t => (string)t!["code"]!).ToArray());
        foreach (var type in documentTypes)
        {
            var code = (string)type!["code"]!;
            Assert.Equal(labels.Get(ReferenceLabelKind.DocumentType, code, CultureInfo.InvariantCulture), (string?)type["label"]);
            Assert.Equal(2, type.AsObject().Count);
        }

        var markets = json["markets"]!.AsArray();
        Assert.Equal(["AU", "FR", "IE", "IN", "UK", "US"], markets.Select(m => (string)m!["code"]!).ToArray());
        foreach (var market in markets)
        {
            var code = (string)market!["code"]!;
            Assert.Equal(labels.Get(ReferenceLabelKind.MarketComplaintsBody, code, CultureInfo.InvariantCulture), (string?)market["complaintsBody"]);
            Assert.Equal(3, market.AsObject().Count);
        }

        Assert.Equal("GBP", (string?)markets.Single(m => (string?)m!["code"] == "UK")!["currency"]);
        Assert.Contains(json["currencies"]!.AsArray(), c => (string?)c!["code"] == "GBP" && (int?)c["minorUnits"] == 2);
    }

    [Fact]
    public async Task Reference_data_carries_the_limits_adjusters_and_content_types()
    {
        var json = await GetJsonAsync("/api/reference", null);

        Assert.Equal(10, (int?)json["reason"]!["min"]);
        Assert.Equal(1000, (int?)json["reason"]!["max"]);
        Assert.Equal(1, (int?)json["noteText"]!["min"]);
        Assert.Equal(4000, (int?)json["noteText"]!["max"]);
        Assert.Equal(1, (int?)json["messageText"]!["min"]);
        Assert.Equal(4000, (int?)json["messageText"]!["max"]);
        Assert.Equal(10485760L, (long?)json["maxDocumentBytes"]);
        Assert.Equal(3, (int?)json["maxDocumentsPerMessage"]);
        Assert.Equal(["application/pdf", "image/jpeg", "image/png"], json["allowedContentTypes"]!.AsArray().Select(t => (string)t!).ToArray());

        await using var connection = await database.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(
            "select id::text || '|' || display_name from identity.users where role = 'Adjuster' order by display_name, id", connection);
        var expected = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync(Cancellation))
        {
            while (await reader.ReadAsync(Cancellation))
            {
                expected.Add(reader.GetString(0));
            }
        }

        Assert.NotEmpty(expected);
        Assert.Equal(
            expected,
            json["adjusters"]!.AsArray().Select(a => $"{(string)a!["id"]!}|{(string)a["displayName"]!}").ToList());
    }

    [Theory]
    [InlineData("fr-FR")]
    [InlineData("de")]
    public async Task Another_requested_language_still_gives_English_labels(string language)
    {
        var english = await GetJsonAsync("/api/reference", "en");
        var other = await GetJsonAsync("/api/reference", language);

        Assert.Equal(english["declineReasons"]!.ToJsonString(), other["declineReasons"]!.ToJsonString());
        Assert.Equal(english["documentTypes"]!.ToJsonString(), other["documentTypes"]!.ToJsonString());
        Assert.Equal(english["markets"]!.ToJsonString(), other["markets"]!.ToJsonString());
    }

    [Fact]
    public async Task Business_today_is_the_UTC_date_of_the_clock()
    {
        // Sign-in tokens last hours, so the clock moves forward and the token is issued after the move.
        factory.Time.SetUtcNow(FakeNow);

        var json = await GetJsonAsync("/api/reference", null);

        // 23:59 at UTC-5 on 14 March is 04:59 UTC on 15 March.
        Assert.Equal("2099-03-15", (string?)json["businessToday"]);
    }

    [Theory]
    [InlineData("/api/reference")]
    [InlineData("/api/reference/repairers?market=UK")]
    [InlineData("/api/reference/vendors?market=UK")]
    public async Task Without_a_token_the_answer_is_401(string path)
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), Cancellation);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Repairers_are_filtered_by_market()
    {
        var uk = (await GetJsonAsync("/api/reference/repairers?market=UK", null)).AsArray();
        var fr = (await GetJsonAsync("/api/reference/repairers?market=FR", null)).AsArray();

        Assert.NotEmpty(uk);
        Assert.NotEmpty(fr);
        Assert.All(uk, r => Assert.Equal("UK", (string?)r!["market"]));
        Assert.All(fr, r => Assert.Equal("FR", (string?)r!["market"]));
        Assert.Empty(uk.Select(r => (string)r!["id"]!).Intersect(fr.Select(r => (string)r!["id"]!)));
        Assert.Equal(["MotorRepairer", "PropertyContractor"], uk.Select(r => (string)r!["type"]!).Order().ToArray());
        Assert.All(uk, r => Assert.Equal(4, r!.AsObject().Count));
    }

    [Fact]
    public async Task Vendors_are_filtered_by_market()
    {
        var uk = (await GetJsonAsync("/api/reference/vendors?market=UK", null)).AsArray();
        var us = (await GetJsonAsync("/api/reference/vendors?market=US", null)).AsArray();

        Assert.NotEmpty(uk);
        Assert.All(uk, v => Assert.Equal("UK", (string?)v!["market"]));
        Assert.All(us, v => Assert.Equal("US", (string?)v!["market"]));
        Assert.Empty(uk.Select(v => (string)v!["id"]!).Intersect(us.Select(v => (string)v!["id"]!)));
        Assert.All(uk, v => Assert.Contains((string)v!["type"]!, new[] { "Surveyor", "Assessor", "Legal" }));
    }

    [Theory]
    [InlineData("/api/reference/repairers", "A value is required.")]
    [InlineData("/api/reference/repairers?market=", "A value is required.")]
    [InlineData("/api/reference/repairers?market=ZZ", "This value isn't valid.")]
    [InlineData("/api/reference/vendors", "A value is required.")]
    [InlineData("/api/reference/vendors?market=ZZ", "This value isn't valid.")]
    public async Task A_missing_or_unknown_market_is_a_400(string path, string message)
    {
        using var client = await SignedInClientAsync();
        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), Cancellation);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync(Cancellation))!;
        Assert.Equal("VALIDATION_FAILED", (string?)body["code"]);
        var errors = body["errors"]!.AsObject();
        Assert.Contains("market", errors.Select(e => e.Key));
        Assert.Equal(message, (string?)errors["market"]![0]);
    }

    private async Task<HttpClient> SignedInClientAsync()
    {
        var client = factory.CreateClient();
        var token = await IdentityWorkbenchFactory.TokenAsync(client, "adjuster.a", factory.DemoPassword);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private async Task<JsonNode> GetJsonAsync(string path, string? language)
    {
        using var client = await SignedInClientAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        if (language is not null)
        {
            request.Headers.AcceptLanguage.ParseAdd(language);
        }

        using var response = await client.SendAsync(request, Cancellation);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonNode.Parse(await response.Content.ReadAsStringAsync(Cancellation))!;
    }
}
