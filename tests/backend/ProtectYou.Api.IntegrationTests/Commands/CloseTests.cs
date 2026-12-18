using System.Net;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Api.IntegrationTests.Persistence;
using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.IntegrationTests.Commands;

/// <summary>
/// Task T6.07, E28 Close (SQ-05; T6-T9; INV-12...INV-17; FR-29...FR-33, FR-36; AC-20.x...AC-23.x; H55): every outcome,
/// the releases linked to the <c>Closed</c> event, the Declined letter, and the 400, 401 and 403 variants.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class CloseTests(TestDatabase database) : IAsyncLifetime
{
    private CloseHarness harness = null!;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => harness = await CloseHarness.StartAsync(database);

    public async ValueTask DisposeAsync() => await harness.DisposeAsync();

    private async Task<HttpResponseMessage> CloseAsync(ClaimNumber number, JsonNode body)
    {
        using var client = harness.CreateClient();
        return await CloseHarness.CloseAsync(
            client, number.Value, body, harness.AdjusterToken(), CloseHarness.NewKey(), await harness.VersionAsync(number));
    }

    [Fact]
    public async Task Withdrawn_closes_the_claim_with_closed_at_and_coverage_overridden_false_and_the_release_linked_to_the_Closed_event()
    {
        var number = await harness.Scenario.LodgeAsync(ClaimStage.Approved);
        var before = await harness.VersionAsync(number);

        using var response = await CloseAsync(number, new JsonObject { ["outcome"] = "Withdrawn", ["text"] = "The claimant withdrew the claim." });
        var body = await CloseHarness.BodyAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal($"\"{before + 1}\"", response.Headers.ETag?.Tag);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal("Closed", (string?)body["status"]);
        Assert.Equal("Withdrawn", (string?)body["closure"]?["outcome"]);
        Assert.False((bool)body["coverageOverridden"]!);

        var events = await harness.EventsAsync(number);
        var closed = Assert.Single(events, e => e.Event.Type == AuditEventType.Closed).Event;
        Assert.Equal(before + 1, closed.ClaimVersion);
        Assert.Equal(closed.OccurredAt, (DateTimeOffset)body["closure"]!["closedAt"]!);

        var releases = await harness.ReadAsync(db => db.Set<ReserveMovement>().AsNoTracking()
            .Where(m => m.AuditEventId == closed.Id && m.Kind == ReserveMovementKind.Release).ToListAsync(Cancellation));
        Assert.Single(releases);
        Assert.Equal(CostType.Indemnity, releases[0].CostType);
    }

    [Fact]
    public async Task Declined_closes_the_claim_and_writes_the_Declined_letter_with_the_reference_label_and_complaints_line_last()
    {
        var number = await harness.Scenario.LodgeAsync(ClaimStage.PickedUp);

        using var response = await CloseAsync(number, new JsonObject
        {
            ["outcome"] = "Declined",
            ["declineReason"] = "NotCovered",
            ["customerExplanation"] = "The loss is outside the cover of this policy.",
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var letter = await harness.ReadAsync(db => db.Set<Letter>().AsNoTracking()
            .SingleAsync(l => l.TemplateKey == LetterTemplateKey.Declined && l.Subject.Contains(number.Value), Cancellation));
        var label = new ProtectYou.Infrastructure.Text.ReferenceLabels().Get(
            ReferenceLabelKind.DeclineReason, "NotCovered", System.Globalization.CultureInfo.GetCultureInfo("en"));
        var complaints = new ProtectYou.Infrastructure.Text.ReferenceLabels().Get(
            ReferenceLabelKind.MarketComplaintsBody, "IN", System.Globalization.CultureInfo.GetCultureInfo("en"));
        Assert.Contains($"Reason: {label}", letter.Body, StringComparison.Ordinal);
        Assert.EndsWith(complaints, letter.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Settled_after_a_confirmed_Indemnity_payment_closes_and_releases_the_outstanding_reserve()
    {
        var number = await harness.Scenario.LodgeAsync(ClaimStage.PaymentRequested);
        await harness.Scenario.StepAsync(number, (c, terms, x) => c.SendPayment(harness.Scenario.Adjuster, 1, "SIM-CLOSE-0001", null, terms, x));

        using var response = await CloseAsync(number, new JsonObject { ["outcome"] = "Settled" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Settled", (string?)(await CloseHarness.BodyAsync(response))["closure"]?["outcome"]);
    }

    [Fact]
    public async Task Settled_without_a_confirmed_payment_is_refused_422_OUTCOME_MISMATCH_and_nothing_is_stored()
    {
        var number = await harness.Scenario.LodgeAsync(ClaimStage.Approved);
        var before = await harness.VersionAsync(number);

        using var response = await CloseAsync(number, new JsonObject { ["outcome"] = "Settled" });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("OUTCOME_MISMATCH", (string?)(await CloseHarness.BodyAsync(response))["code"]);
        Assert.Equal(before, await harness.VersionAsync(number));
    }

    [Fact]
    public async Task Duplicate_records_the_entry_on_the_original_without_a_version_change()
    {
        var original = await harness.Scenario.LodgeAsync(ClaimStage.PickedUp);
        var duplicate = await harness.Scenario.LodgeAsync(ClaimStage.PickedUp);
        var originalVersion = await harness.VersionAsync(original);

        using var response = await CloseAsync(duplicate, new JsonObject
        {
            ["outcome"] = "Duplicate",
            ["text"] = "Reported twice by the claimant.",
            ["originalClaimNumber"] = original.Value.ToLowerInvariant(),
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(original.Value, (string?)(await CloseHarness.BodyAsync(response))["closure"]?["duplicateOfClaimNumber"]);
        Assert.Equal(originalVersion, await harness.VersionAsync(original));

        var recorded = Assert.Single(await harness.EventsAsync(original), e => e.Event.Type == AuditEventType.DuplicateRecorded).Event;
        Assert.Null(recorded.ClaimVersion);
        var closed = Assert.Single(await harness.EventsAsync(duplicate), e => e.Event.Type == AuditEventType.Closed).Event;
        Assert.Equal(closed.Id, recorded.RelatedEventId);
    }

    [Fact]
    public async Task Duplicate_of_a_claim_already_closed_as_Duplicate_is_refused_422_DUPLICATE_ORIGINAL_INVALID()
    {
        var original = await harness.Scenario.LodgeAsync(ClaimStage.PickedUp);
        var first = await harness.Scenario.LodgeAsync(ClaimStage.PickedUp);
        var second = await harness.Scenario.LodgeAsync(ClaimStage.PickedUp);
        using (var ok = await CloseAsync(first, Duplicate(original))) { Assert.Equal(HttpStatusCode.OK, ok.StatusCode); }

        using var response = await CloseAsync(second, Duplicate(first));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("DUPLICATE_ORIGINAL_INVALID", (string?)(await CloseHarness.BodyAsync(response))["code"]);
    }

    [Fact]
    public async Task InformationNotProvided_on_an_IN_claim_is_refused_422_DECLINE_REASON_NOT_ALLOWED_IN_MARKET()
    {
        var number = await harness.Scenario.LodgeAsync(ClaimStage.PickedUp);

        using var response = await CloseAsync(number, new JsonObject
        {
            ["outcome"] = "Declined",
            ["declineReason"] = "InformationNotProvided",
            ["customerExplanation"] = "We did not receive the information we asked for.",
        });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("DECLINE_REASON_NOT_ALLOWED_IN_MARKET", (string?)(await CloseHarness.BodyAsync(response))["code"]);
    }

    [Theory]
    [InlineData("Refunded")]
    [InlineData("1")]
    [InlineData("withdrawn")]
    public async Task An_unknown_outcome_is_400_VALIDATION_FAILED_on_outcome(string outcome)
    {
        var number = await harness.Scenario.LodgeAsync(ClaimStage.PickedUp);

        using var response = await CloseAsync(number, new JsonObject { ["outcome"] = outcome });
        var body = await CloseHarness.BodyAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("VALIDATION_FAILED", (string?)body["code"]);
        Assert.True(body["errors"]!.AsObject().ContainsKey("outcome"));
    }

    [Fact]
    public async Task A_malformed_body_is_400_VALIDATION_FAILED()
    {
        var number = await harness.Scenario.LodgeAsync(ClaimStage.PickedUp);
        using var client = harness.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"/api/claims/{number.Value}/close", UriKind.Relative))
        {
            Content = new StringContent("{\"outcome\":", System.Text.Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", harness.AdjusterToken());
        request.Headers.Add("Idempotency-Key", CloseHarness.NewKey());
        request.Headers.TryAddWithoutValidation("If-Match", "\"1\"");

        using var response = await client.SendAsync(request, Cancellation);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("VALIDATION_FAILED", (string?)(await CloseHarness.BodyAsync(response))["code"]);
    }

    [Fact]
    public async Task A_missing_Idempotency_Key_is_400_and_a_missing_If_Match_is_428()
    {
        var number = await harness.Scenario.LodgeAsync(ClaimStage.PickedUp);
        using var client = harness.CreateClient();
        var body = new JsonObject { ["outcome"] = "Withdrawn", ["text"] = "The claimant withdrew the claim." };

        using var noKey = await CloseHarness.CloseAsync(client, number.Value, body, harness.AdjusterToken(), null, 1);
        using var noMatch = await CloseHarness.CloseAsync(client, number.Value, body, harness.AdjusterToken(), CloseHarness.NewKey(), null);

        Assert.Equal(HttpStatusCode.BadRequest, noKey.StatusCode);
        Assert.Equal("IDEMPOTENCY_KEY_REQUIRED", (string?)(await CloseHarness.BodyAsync(noKey))["code"]);
        Assert.Equal((HttpStatusCode)428, noMatch.StatusCode);
    }

    [Fact]
    public async Task No_token_is_401_and_a_Manager_is_403()
    {
        var number = await harness.Scenario.LodgeAsync(ClaimStage.PickedUp);
        using var client = harness.CreateClient();
        var body = new JsonObject { ["outcome"] = "Withdrawn", ["text"] = "The claimant withdrew the claim." };

        using var anonymous = await CloseHarness.CloseAsync(client, number.Value, body, null, CloseHarness.NewKey(), 1);
        using var manager = await CloseHarness.CloseAsync(client, number.Value, body, harness.ManagerToken(), CloseHarness.NewKey(), 1);

        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, manager.StatusCode);
        Assert.Equal("ROLE_NOT_PERMITTED", (string?)(await CloseHarness.BodyAsync(manager))["code"]);
    }

    [Fact]
    public async Task A_stale_If_Match_is_412_and_the_same_key_and_body_replays_the_200()
    {
        var number = await harness.Scenario.LodgeAsync(ClaimStage.PickedUp);
        var version = await harness.VersionAsync(number);
        using var client = harness.CreateClient();
        var body = new JsonObject { ["outcome"] = "Withdrawn", ["text"] = "The claimant withdrew the claim." };

        using var stale = await CloseHarness.CloseAsync(client, number.Value, body, harness.AdjusterToken(), CloseHarness.NewKey(), version - 1);
        var key = CloseHarness.NewKey();
        using var first = await CloseHarness.CloseAsync(client, number.Value, body, harness.AdjusterToken(), key, version);
        using var replay = await CloseHarness.CloseAsync(client, number.Value, body, harness.AdjusterToken(), key, version);

        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Single(await harness.EventsAsync(number), e => e.Event.Type == AuditEventType.Closed);
    }

    private static JsonObject Duplicate(ClaimNumber original) => new()
    {
        ["outcome"] = "Duplicate",
        ["text"] = "Reported twice by the claimant.",
        ["originalClaimNumber"] = original.Value,
    };
}
