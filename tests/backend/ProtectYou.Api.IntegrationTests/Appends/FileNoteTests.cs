using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Identity;
using ProtectYou.Domain.Claims.Flags;
using ProtectYou.Domain.Identity;
using ProtectYou.Infrastructure.Seeding;

namespace ProtectYou.Api.IntegrationTests.Appends;

/// <summary>
/// Task T7.01 (E37, design.md "Pipeline signatures (G-1)", API contracts "Conventions"; FR-84, FR-85, FR-114; DOM-51,
/// DOM-53; AC-48.x): <c>POST /api/claims/{claimNumber}/notes</c>. Any adjuster, assignee or not, on an open or a closed
/// claim, gets 201 with the item and the current flags; the claim version never changes and the response carries its
/// <c>ETag</c> and the item's <c>Location</c>; a replay answers the stored 201 from the current state; a text outside the
/// configured length is 422; a Manager is 403; no token is 401. Reads demo data, so it reseeds first.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class FileNoteTests(TestDatabase database) : IAsyncLifetime
{
    private const string OpenClaim = "UK-MOT-000124";
    private const string ClosedClaim = "UK-MOT-000101";
    private const string IdempotencyHeader = "Idempotency-Key";

    private readonly WorkbenchFactory factory = new(database);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await factory.ReseedAsync();

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public async Task The_assignee_adds_a_note_to_an_open_claim_and_the_version_is_unchanged()
    {
        var versionBefore = await VersionAsync(OpenClaim);
        var auditBefore = await AuditCountAsync(OpenClaim);
        var key = TestSupport.NewKey();

        using var response = await PostAsync(OpenClaim, new JsonObject { ["text"] = "Called the repairer; estimate due Friday." }, Adjuster(SeedScenarioCatalogue.AdjusterA), key);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await ReadAsync(response);
        var item = body["item"]!.AsObject();
        Assert.Equal("Called the repairer; estimate due Friday.", (string?)item["text"]);
        Assert.Equal(SeedScenarioCatalogue.AdjusterA.Id, (Guid?)item["author"]!["id"]);
        Assert.Equal(SeedScenarioCatalogue.AdjusterA.DisplayName, (string?)item["author"]!["displayName"]);
        Assert.NotNull((DateTimeOffset?)item["createdAt"]);
        var flags = body["flags"]!.AsArray().Select(f => (string?)f).ToList();
        Assert.All(flags, flag => Assert.True(Enum.IsDefined(typeof(NeedsAttentionFlag), flag!)));
        Assert.Equal(
            $"/api/claims/{OpenClaim}/notes/{(string?)item["id"]}",
            response.Headers.Location?.OriginalString);
        Assert.Equal($"\"{versionBefore}\"", response.Headers.ETag?.Tag);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());

        Assert.Equal(versionBefore, await VersionAsync(OpenClaim));
        Assert.Equal(1, await NoteCountAsync(OpenClaim, "Called the repairer; estimate due Friday."));
        Assert.Equal(auditBefore + 1, await AuditCountAsync(OpenClaim));
    }

    [Fact]
    public async Task An_adjuster_who_is_not_the_assignee_may_add_a_note()
    {
        using var response = await PostAsync(OpenClaim, new JsonObject { ["text"] = "Second pair of eyes on the photos." }, Adjuster(SeedScenarioCatalogue.AdjusterB), TestSupport.NewKey());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await ReadAsync(response);
        Assert.Equal(SeedScenarioCatalogue.AdjusterB.Id, (Guid?)body["item"]!["author"]!["id"]);
    }

    [Fact]
    public async Task A_note_is_accepted_on_a_closed_claim_without_changing_its_version()
    {
        var versionBefore = await VersionAsync(ClosedClaim);

        using var response = await PostAsync(ClosedClaim, new JsonObject { ["text"] = "Late invoice received; no action." }, Adjuster(SeedScenarioCatalogue.AdjusterA), TestSupport.NewKey());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal($"\"{versionBefore}\"", response.Headers.ETag?.Tag);
        Assert.Equal(versionBefore, await VersionAsync(ClosedClaim));
    }

    [Fact]
    public async Task The_claim_number_is_normalized_and_an_If_Match_header_is_not_needed()
    {
        using var response = await PostAsync(OpenClaim.ToLowerInvariant(), new JsonObject { ["text"] = "Lower-case route value." }, Adjuster(SeedScenarioCatalogue.AdjusterA), TestSupport.NewKey());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.StartsWith($"/api/claims/{OpenClaim}/notes/", response.Headers.Location?.OriginalString, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_replay_returns_the_stored_201_for_the_same_item_and_stores_nothing_twice()
    {
        var key = TestSupport.NewKey();
        var payload = new JsonObject { ["text"] = "Replay me once." };
        using var first = await PostAsync(OpenClaim, payload, Adjuster(SeedScenarioCatalogue.AdjusterA), key);
        var auditAfterFirst = await AuditCountAsync(OpenClaim);

        using var second = await PostAsync(OpenClaim, payload, Adjuster(SeedScenarioCatalogue.AdjusterA), key);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        var firstItem = (await ReadAsync(first))["item"]!;
        var secondItem = (await ReadAsync(second))["item"]!;
        Assert.Equal((string?)firstItem["id"], (string?)secondItem["id"]);
        Assert.Equal((string?)firstItem["createdAt"], (string?)secondItem["createdAt"]);
        Assert.Equal(first.Headers.Location, second.Headers.Location);
        Assert.Equal(first.Headers.ETag?.Tag, second.Headers.ETag?.Tag);
        Assert.Equal(1, await NoteCountAsync(OpenClaim, "Replay me once."));
        Assert.Equal(auditAfterFirst, await AuditCountAsync(OpenClaim));
    }

    [Fact]
    public async Task The_same_key_with_another_body_is_422_IDEMPOTENCY_KEY_REUSED()
    {
        var key = TestSupport.NewKey();
        using var first = await PostAsync(OpenClaim, new JsonObject { ["text"] = "The first text." }, Adjuster(SeedScenarioCatalogue.AdjusterA), key);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        using var second = await PostAsync(OpenClaim, new JsonObject { ["text"] = "Another text." }, Adjuster(SeedScenarioCatalogue.AdjusterA), key);

        await AssertProblemAsync(second, HttpStatusCode.UnprocessableEntity, "IDEMPOTENCY_KEY_REUSED");
        Assert.Equal(0, await NoteCountAsync(OpenClaim, "Another text."));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task A_missing_or_empty_text_is_422_TEXT_LENGTH_INVALID_and_nothing_is_stored(string? text)
    {
        var auditBefore = await AuditCountAsync(OpenClaim);
        var key = TestSupport.NewKey();

        using var response = await PostAsync(OpenClaim, new JsonObject { ["text"] = text }, Adjuster(SeedScenarioCatalogue.AdjusterA), key);

        var problem = await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "TEXT_LENGTH_INVALID");
        Assert.Equal("text", (string?)problem["field"]);
        Assert.Equal(auditBefore, await AuditCountAsync(OpenClaim));
        Assert.Equal(0, await IdempotencyCountAsync(key));
    }

    [Fact]
    public async Task A_text_over_the_limit_is_422_and_a_corrected_retry_with_the_same_key_succeeds()
    {
        var key = TestSupport.NewKey();
        using var tooLong = await PostAsync(OpenClaim, new JsonObject { ["text"] = new string('n', 4001) }, Adjuster(SeedScenarioCatalogue.AdjusterA), key);
        await AssertProblemAsync(tooLong, HttpStatusCode.UnprocessableEntity, "TEXT_LENGTH_INVALID");

        using var corrected = await PostAsync(OpenClaim, new JsonObject { ["text"] = new string('n', 4000) }, Adjuster(SeedScenarioCatalogue.AdjusterA), key);

        Assert.Equal(HttpStatusCode.Created, corrected.StatusCode);
    }

    [Fact]
    public async Task A_missing_Idempotency_Key_is_400_IDEMPOTENCY_KEY_REQUIRED()
    {
        using var response = await PostAsync(OpenClaim, new JsonObject { ["text"] = "No key." }, Adjuster(SeedScenarioCatalogue.AdjusterA), key: null);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "IDEMPOTENCY_KEY_REQUIRED");
    }

    [Fact]
    public async Task A_body_that_does_not_bind_is_400_VALIDATION_FAILED()
    {
        using var response = await SendAsync(OpenClaim, new StringContent("{\"text\":", Encoding.UTF8, "application/json"), Adjuster(SeedScenarioCatalogue.AdjusterA), TestSupport.NewKey());

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
    }

    [Fact]
    public async Task An_unknown_claim_is_404_CLAIM_NOT_FOUND()
    {
        using var response = await PostAsync("UK-MOT-999999", new JsonObject { ["text"] = "Nobody home." }, Adjuster(SeedScenarioCatalogue.AdjusterA), TestSupport.NewKey());

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "CLAIM_NOT_FOUND");
    }

    [Fact]
    public async Task A_manager_is_403_ROLE_NOT_PERMITTED_and_nothing_is_stored()
    {
        var auditBefore = await AuditCountAsync(OpenClaim);

        using var response = await PostAsync(OpenClaim, new JsonObject { ["text"] = "Managers only read." }, Token(SeedScenarioCatalogue.Manager), TestSupport.NewKey());

        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "ROLE_NOT_PERMITTED");
        Assert.Equal(auditBefore, await AuditCountAsync(OpenClaim));
    }

    [Fact]
    public async Task No_token_is_401_UNAUTHENTICATED()
    {
        using var response = await PostAsync(OpenClaim, new JsonObject { ["text"] = "Who am I." }, bearer: null, TestSupport.NewKey());

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
    }

    private string Adjuster(SeedUser user) => Token(user);

    private string Token(SeedUser user) =>
        factory.Services.GetRequiredService<ITokenIssuer>()
            .Issue(User.Create(user.Id, user.Username, user.DisplayName, user.Role, _ => "not-a-hash")).AccessToken;

    private Task<HttpResponseMessage> PostAsync(string claimNumber, JsonObject body, string? bearer, string? key) =>
        SendAsync(claimNumber, new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"), bearer, key);

    private async Task<HttpResponseMessage> SendAsync(string claimNumber, HttpContent content, string? bearer, string? key)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"/api/claims/{claimNumber}/notes", UriKind.Relative))
        {
            Content = content,
        };
        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        if (key is not null)
        {
            request.Headers.Add(IdempotencyHeader, key);
        }

        return await client.SendAsync(request, Cancellation);
    }

    private static async Task<JsonObject> ReadAsync(HttpResponseMessage response) =>
        JsonNode.Parse(await response.Content.ReadAsStringAsync(Cancellation))!.AsObject();

    private static async Task<JsonObject> AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await ReadAsync(response);
        Assert.Equal(code, (string?)body["code"]);
        return body;
    }

    private async Task<int> VersionAsync(string claimNumber) =>
        await ScalarAsync<int>("SELECT version FROM claims.claims WHERE claim_number = @n", ("n", claimNumber));

    private async Task<long> AuditCountAsync(string claimNumber) =>
        await ScalarAsync<long>(
            "SELECT count(*) FROM audit.audit_events e JOIN claims.claims c ON c.id = e.claim_id WHERE c.claim_number = @n AND e.event_type = 'FileNoteAdded'",
            ("n", claimNumber));

    private async Task<long> NoteCountAsync(string claimNumber, string text) =>
        await ScalarAsync<long>(
            "SELECT count(*) FROM claims.file_notes f JOIN claims.claims c ON c.id = f.claim_id WHERE c.claim_number = @n AND f.text = @t",
            ("n", claimNumber),
            ("t", text));

    private async Task<long> IdempotencyCountAsync(string key) =>
        await ScalarAsync<long>("SELECT count(*) FROM platform.idempotency_records WHERE idempotency_key = @k", ("k", key));

    private async Task<T> ScalarAsync<T>(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await database.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        var result = await command.ExecuteScalarAsync(Cancellation);
        return (T)Convert.ChangeType(result!, typeof(T), CultureInfo.InvariantCulture);
    }
}
