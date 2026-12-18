using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Identity;
using ProtectYou.Domain.Identity;
using ProtectYou.Infrastructure.Seeding;

namespace ProtectYou.Api.IntegrationTests.Communications;

/// <summary>
/// Task TS3.01 (S3, E45, design.md "Endpoint catalogue", migration 0005; US-68; FR-142, FR-143; DOM-79): <c>POST
/// /api/claims/{claimNumber}/claimant-emails</c>. Any adjuster, assignee or not, on an open or a closed claim gets 201 with
/// the message and the current flags; the claim version never changes; the email is stored as an outbound claimant message
/// with a subject and no repairer, and a <c>ClaimantEmailSent</c> event linked to it; it never creates a reply owed and
/// never appears in a repairer thread; a replay answers the stored 201; a missing or over-long subject or text is 422
/// <c>TEXT_LENGTH_INVALID</c> naming the field; a Manager is 403; no token is 401. Reads demo data, so it reseeds first.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class ClaimantEmailTests(TestDatabase database) : IAsyncLifetime
{
    private const string OpenClaim = "UK-MOT-000124";
    private const string ClosedClaim = "UK-MOT-000101";
    private const string ClosedClaimOwingReply = "UK-PRP-000144";
    private const string IdempotencyHeader = "Idempotency-Key";
    private const string Subject = "Your complaint";
    private const string Text = "We have reviewed your complaint and will call you tomorrow.";

    private readonly WorkbenchFactory factory = new(database);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await factory.ReseedAsync();

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public async Task The_assignee_emails_the_claimant_and_the_version_is_unchanged()
    {
        var versionBefore = await VersionAsync(OpenClaim);
        var auditBefore = await AuditCountAsync(OpenClaim);

        using var response = await PostAsync(OpenClaim, Body(Subject, Text), Token(SeedScenarioCatalogue.AdjusterA), TestSupport.NewKey());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await ReadAsync(response);
        var item = body["item"]!.AsObject();
        Assert.Equal("Outbound", (string?)item["direction"]);
        Assert.Equal(Text, (string?)item["text"]);
        Assert.Equal(SeedScenarioCatalogue.AdjusterA.Id, (Guid?)item["recordedBy"]!["id"]);
        Assert.Empty(item["attachments"]!.AsArray());
        Assert.NotNull(body["flags"]);
        Assert.Equal($"/api/claims/{OpenClaim}/claimant-emails/{(string?)item["id"]}", response.Headers.Location?.OriginalString);
        Assert.Equal($"\"{versionBefore}\"", response.Headers.ETag?.Tag);
        Assert.Equal(versionBefore, await VersionAsync(OpenClaim));
        Assert.Equal(auditBefore + 1, await AuditCountAsync(OpenClaim));

        var row = await StoredEmailAsync(OpenClaim, Text);
        Assert.Equal("Claimant", row.RecipientType);
        Assert.Null(row.RepairerId);
        Assert.Equal(Subject, row.Subject);
        Assert.Equal("Outbound", row.Direction);
    }

    [Fact]
    public async Task An_adjuster_who_is_not_the_assignee_may_email_the_claimant()
    {
        using var response = await PostAsync(OpenClaim, Body(Subject, Text), Token(SeedScenarioCatalogue.AdjusterB), TestSupport.NewKey());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(SeedScenarioCatalogue.AdjusterB.Id, (Guid?)(await ReadAsync(response))["item"]!["recordedBy"]!["id"]);
    }

    [Fact]
    public async Task An_email_is_accepted_on_a_closed_claim_without_changing_its_version()
    {
        var versionBefore = await VersionAsync(ClosedClaim);

        using var response = await PostAsync(ClosedClaim, Body(Subject, Text), Token(SeedScenarioCatalogue.AdjusterA), TestSupport.NewKey());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal($"\"{versionBefore}\"", response.Headers.ETag?.Tag);
        Assert.Equal(versionBefore, await VersionAsync(ClosedClaim));
    }

    [Fact]
    public async Task The_email_never_creates_a_reply_owed_and_never_clears_one()
    {
        var before = await FlagsAsync(OpenClaim);

        using var open = await PostAsync(OpenClaim, Body(Subject, Text), Token(SeedScenarioCatalogue.AdjusterA), TestSupport.NewKey());
        Assert.Equal(HttpStatusCode.Created, open.StatusCode);
        Assert.Equal(before, await FlagsAsync(OpenClaim));

        // A closed claim whose latest repairer message is inbound still owes the reply after the email.
        Assert.Contains("ReplyOwed", await FlagsAsync(ClosedClaimOwingReply));
        using var closed = await PostAsync(ClosedClaimOwingReply, Body(Subject, Text), Token(SeedScenarioCatalogue.AdjusterA), TestSupport.NewKey());
        Assert.Equal(HttpStatusCode.Created, closed.StatusCode);
        Assert.Contains("ReplyOwed", await FlagsAsync(ClosedClaimOwingReply));
        Assert.Contains("ReplyOwed", (await ReadAsync(closed))["flags"]!.AsArray().Select(f => (string?)f));
    }

    [Fact]
    public async Task The_email_is_in_history_and_in_the_one_claimant_thread_and_counts_as_a_message()
    {
        var countBefore = await MessageCountAsync(OpenClaim);
        using var response = await PostAsync(OpenClaim, Body(Subject, Text), Token(SeedScenarioCatalogue.AdjusterA), TestSupport.NewKey());
        var id = (string?)(await ReadAsync(response))["item"]!["id"];
        Assert.Equal(Subject, (string?)(await ReadAsync(response))["item"]!["subject"]);
        Assert.Equal(countBefore + 1, await MessageCountAsync(OpenClaim));

        using var threads = await GetAsync($"/api/claims/{OpenClaim}/messages", Token(SeedScenarioCatalogue.AdjusterA));
        Assert.Equal(HttpStatusCode.OK, threads.StatusCode);
        var all = JsonNode.Parse(await threads.Content.ReadAsStringAsync(Cancellation))!.AsArray();
        var claimantThread = Assert.Single(all, t => (string?)t!["recipientType"] == "Claimant")!;
        Assert.Null(claimantThread["repairer"]);
        Assert.False(claimantThread["awaitingReply"]!.GetValue<bool>());
        Assert.Contains(id, claimantThread["messages"]!.AsArray().Select(m => (string?)m!["id"]));
        Assert.DoesNotContain(
            id, all.Where(t => (string?)t!["recipientType"] == "Repairer").SelectMany(t => t!["messages"]!.AsArray().Select(m => (string?)m!["id"])));

        using var history = await GetAsync($"/api/claims/{OpenClaim}/history", Token(SeedScenarioCatalogue.AdjusterA));
        Assert.Equal(HttpStatusCode.OK, history.StatusCode);
        var items = JsonNode.Parse(await history.Content.ReadAsStringAsync(Cancellation))!["items"]!.AsArray();
        var sent = items.Single(i => (string?)i!["eventType"] == "ClaimantEmailSent")!;
        Assert.Equal("Message", (string?)sent["link"]!["entityType"]);
        Assert.Equal(id, (string?)sent["link"]!["entityRef"]);
    }

    [Fact]
    public async Task A_replay_returns_the_stored_201_for_the_same_item_and_stores_nothing_twice()
    {
        var key = TestSupport.NewKey();
        var payload = Body(Subject, Text);
        using var first = await PostAsync(OpenClaim, payload, Token(SeedScenarioCatalogue.AdjusterA), key);
        var auditAfterFirst = await AuditCountAsync(OpenClaim);

        using var second = await PostAsync(OpenClaim, payload, Token(SeedScenarioCatalogue.AdjusterA), key);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.Equal((string?)(await ReadAsync(first))["item"]!["id"], (string?)(await ReadAsync(second))["item"]!["id"]);
        Assert.Equal(1, await EmailCountAsync(OpenClaim, Text));
        Assert.Equal(auditAfterFirst, await AuditCountAsync(OpenClaim));
    }

    [Fact]
    public async Task The_same_key_with_another_body_is_422_IDEMPOTENCY_KEY_REUSED()
    {
        var key = TestSupport.NewKey();
        using var first = await PostAsync(OpenClaim, Body(Subject, Text), Token(SeedScenarioCatalogue.AdjusterA), key);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        using var second = await PostAsync(OpenClaim, Body(Subject, "Another text."), Token(SeedScenarioCatalogue.AdjusterA), key);

        await AssertProblemAsync(second, HttpStatusCode.UnprocessableEntity, "IDEMPOTENCY_KEY_REUSED");
        Assert.Equal(0, await EmailCountAsync(OpenClaim, "Another text."));
    }

    [Theory]
    [InlineData(null, Text, "subject")]
    [InlineData("", Text, "subject")]
    [InlineData(Subject, null, "text")]
    [InlineData(Subject, "", "text")]
    public async Task A_missing_or_empty_subject_or_text_is_422_TEXT_LENGTH_INVALID_naming_the_field(string? subject, string? text, string field)
    {
        var auditBefore = await AuditCountAsync(OpenClaim);
        var key = TestSupport.NewKey();

        using var response = await PostAsync(OpenClaim, Body(subject, text), Token(SeedScenarioCatalogue.AdjusterA), key);

        var problem = await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "TEXT_LENGTH_INVALID");
        Assert.Equal(field, (string?)problem["field"]);
        Assert.Equal(auditBefore, await AuditCountAsync(OpenClaim));
        Assert.Equal(0, await IdempotencyCountAsync(key));
    }

    [Fact]
    public async Task A_text_over_the_limit_is_422_and_a_corrected_retry_with_the_same_key_succeeds()
    {
        var key = TestSupport.NewKey();
        using var tooLong = await PostAsync(OpenClaim, Body(Subject, new string('n', 4001)), Token(SeedScenarioCatalogue.AdjusterA), key);
        await AssertProblemAsync(tooLong, HttpStatusCode.UnprocessableEntity, "TEXT_LENGTH_INVALID");

        using var corrected = await PostAsync(OpenClaim, Body(Subject, new string('n', 4000)), Token(SeedScenarioCatalogue.AdjusterA), key);

        Assert.Equal(HttpStatusCode.Created, corrected.StatusCode);
    }

    [Fact]
    public async Task A_missing_Idempotency_Key_is_400_IDEMPOTENCY_KEY_REQUIRED()
    {
        using var response = await PostAsync(OpenClaim, Body(Subject, Text), Token(SeedScenarioCatalogue.AdjusterA), key: null);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "IDEMPOTENCY_KEY_REQUIRED");
    }

    [Fact]
    public async Task An_unknown_claim_is_404_CLAIM_NOT_FOUND()
    {
        using var response = await PostAsync("UK-MOT-999999", Body(Subject, Text), Token(SeedScenarioCatalogue.AdjusterA), TestSupport.NewKey());

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "CLAIM_NOT_FOUND");
    }

    [Fact]
    public async Task A_manager_is_403_ROLE_NOT_PERMITTED_and_nothing_is_stored()
    {
        var auditBefore = await AuditCountAsync(OpenClaim);

        using var response = await PostAsync(OpenClaim, Body(Subject, Text), Token(SeedScenarioCatalogue.Manager), TestSupport.NewKey());

        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "ROLE_NOT_PERMITTED");
        Assert.Equal(auditBefore, await AuditCountAsync(OpenClaim));
    }

    [Fact]
    public async Task No_token_is_401_UNAUTHENTICATED()
    {
        using var response = await PostAsync(OpenClaim, Body(Subject, Text), bearer: null, TestSupport.NewKey());

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
    }

    private static JsonObject Body(string? subject, string? text) => new() { ["subject"] = subject, ["text"] = text };

    private string Token(SeedUser user) =>
        factory.Services.GetRequiredService<ITokenIssuer>()
            .Issue(User.Create(user.Id, user.Username, user.DisplayName, user.Role, _ => "not-a-hash")).AccessToken;

    private async Task<HttpResponseMessage> PostAsync(string claimNumber, JsonObject body, string? bearer, string? key)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"/api/claims/{claimNumber}/claimant-emails", UriKind.Relative))
        {
            Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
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

    private async Task<HttpResponseMessage> GetAsync(string path, string bearer)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        return await client.SendAsync(request, Cancellation);
    }

    private async Task<string[]> FlagsAsync(string claimNumber)
    {
        using var response = await GetAsync($"/api/claims/{claimNumber}", Token(SeedScenarioCatalogue.AdjusterA));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return [.. (await ReadAsync(response))["flags"]!.AsArray().Select(f => (string)f!)];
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

    private async Task<int> MessageCountAsync(string claimNumber)
    {
        using var response = await GetAsync($"/api/claims/{claimNumber}", Token(SeedScenarioCatalogue.AdjusterA));
        return (int)(await ReadAsync(response))["sectionCounts"]!["messages"]!;
    }

    private async Task<long> AuditCountAsync(string claimNumber) =>
        await ScalarAsync<long>(
            "SELECT count(*) FROM audit.audit_events e JOIN claims.claims c ON c.id = e.claim_id WHERE c.claim_number = @n AND e.event_type = 'ClaimantEmailSent'",
            ("n", claimNumber));

    private async Task<long> EmailCountAsync(string claimNumber, string text) =>
        await ScalarAsync<long>(
            "SELECT count(*) FROM communications.messages m JOIN claims.claims c ON c.id = m.claim_id WHERE c.claim_number = @n AND m.recipient_type = 'Claimant' AND m.text = @t",
            ("n", claimNumber),
            ("t", text));

    private async Task<long> IdempotencyCountAsync(string key) =>
        await ScalarAsync<long>("SELECT count(*) FROM platform.idempotency_records WHERE idempotency_key = @k", ("k", key));

    private async Task<(string RecipientType, Guid? RepairerId, string? Subject, string Direction)> StoredEmailAsync(string claimNumber, string text)
    {
        await using var connection = await database.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(
            "SELECT m.recipient_type, m.repairer_id, m.subject, m.direction FROM communications.messages m "
            + "JOIN claims.claims c ON c.id = m.claim_id WHERE c.claim_number = @n AND m.text = @t",
            connection);
        command.Parameters.AddWithValue("n", claimNumber);
        command.Parameters.AddWithValue("t", text);
        await using var reader = await command.ExecuteReaderAsync(Cancellation);
        Assert.True(await reader.ReadAsync(Cancellation));
        return (
            reader.GetString(0),
            reader.IsDBNull(1) ? null : reader.GetGuid(1),
            reader.IsDBNull(2) ? null : reader.GetString(2),
            reader.GetString(3));
    }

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
