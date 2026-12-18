using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using ProtectYou.Api.IntegrationTests.Identity;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using static ProtectYou.Api.IntegrationTests.Commands.InformationCommandHarness;

namespace ProtectYou.Api.IntegrationTests.Commands;

/// <summary>
/// Task T6.02, E24 and E25 (design.md API contracts; LLD-3.1 T2 and T3; SQ-12; FR-25, FR-26; AC-17.x): happy paths, the
/// refusals of the Acceptance line (400 missing follow-up date, 422 past date and reason length, 403 non-assignee, 409
/// closed and wrong status, 401, Manager 403) and the header rules of the versioned command pipeline.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class InformationTests(TestDatabase database) : IAsyncLifetime
{
    private const string AskRoute = "ask-for-information";
    private const string ReceivedRoute = "information-received";

    private readonly IdentityWorkbenchFactory factory = new(database);
    private InformationCommandHarness harness = null!;

    public async ValueTask InitializeAsync() => harness = await CreateAsync(factory);

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    private static JsonObject AskBody(DateOnly? followUp, string? reason = Reason)
    {
        var body = new JsonObject { ["reason"] = reason };
        if (followUp is { } date)
        {
            body["followUpDate"] = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        return body;
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response) => (string?)(await BodyAsync(response))["code"];

    [Fact]
    public async Task Ask_for_information_moves_the_claim_to_AwaitingInformation_with_one_versioned_audit_event()
    {
        var number = await harness.InAssessmentAsync();
        var before = await harness.LoadAsync(number);

        using var response = await harness.PostAsync(number, AskRoute, harness.AssigneeToken(), AskBody(Future), NewKey(), before.Version);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal($"\"{before.Version + 1}\"", response.Headers.ETag?.Tag);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal(before.Version + 1, (int?)(await BodyAsync(response))["version"]);
        var after = await harness.LoadAsync(number);
        Assert.Equal(ClaimStatus.AwaitingInformation, after.Status);
        Assert.Equal(Future, after.FollowUpDate);
        var asked = Assert.Single(await harness.AuditEventsAsync(after.Id), e => e.Type == AuditEventType.InformationRequested);
        Assert.Equal(after.Version, asked.ClaimVersion);
    }

    [Fact]
    public async Task Ask_for_information_replay_with_the_same_key_returns_the_current_body_and_adds_no_second_event()
    {
        var number = await harness.InAssessmentAsync();
        var before = await harness.LoadAsync(number);
        var key = NewKey();
        var body = AskBody(Future);
        using var first = await harness.PostAsync(number, AskRoute, harness.AssigneeToken(), body, key, before.Version);

        using var replay = await harness.PostAsync(number, AskRoute, harness.AssigneeToken(), body, key, before.Version);

        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(first.Headers.ETag?.Tag, replay.Headers.ETag?.Tag);
        var after = await harness.LoadAsync(number);
        Assert.Equal(before.Version + 1, after.Version);
        Assert.Single(await harness.AuditEventsAsync(after.Id), e => e.Type == AuditEventType.InformationRequested);
    }

    [Fact]
    public async Task Ask_for_information_with_the_same_key_and_another_body_is_422_IDEMPOTENCY_KEY_REUSED()
    {
        var number = await harness.InAssessmentAsync();
        var before = await harness.LoadAsync(number);
        var key = NewKey();
        using var first = await harness.PostAsync(number, AskRoute, harness.AssigneeToken(), AskBody(Future), key, before.Version);

        using var reused = await harness.PostAsync(
            number, AskRoute, harness.AssigneeToken(), AskBody(Future.AddDays(1)), key, before.Version);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, reused.StatusCode);
        Assert.Equal("IDEMPOTENCY_KEY_REUSED", await CodeAsync(reused));
    }

    [Fact]
    public async Task Ask_for_information_without_a_follow_up_date_is_400_naming_the_followUpDate_field()
    {
        var number = await harness.InAssessmentAsync();
        var before = await harness.LoadAsync(number);

        using var response = await harness.PostAsync(number, AskRoute, harness.AssigneeToken(), AskBody(null), NewKey(), before.Version);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await BodyAsync(response);
        Assert.Equal("VALIDATION_FAILED", (string?)body["code"]);
        Assert.NotNull(body["errors"]!["followUpDate"]);
        Assert.Equal(ClaimStatus.InAssessment, (await harness.LoadAsync(number)).Status);
    }

    [Fact]
    public async Task Ask_for_information_with_a_malformed_body_is_400_VALIDATION_FAILED()
    {
        var number = await harness.InAssessmentAsync();
        var before = await harness.LoadAsync(number);
        var body = new JsonObject { ["reason"] = Reason, ["followUpDate"] = "not-a-date" };

        using var response = await harness.PostAsync(number, AskRoute, harness.AssigneeToken(), body, NewKey(), before.Version);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("VALIDATION_FAILED", await CodeAsync(response));
    }

    [Fact]
    public async Task Ask_for_information_with_a_past_follow_up_date_is_422_FOLLOW_UP_DATE_IN_PAST_and_stores_nothing()
    {
        var number = await harness.InAssessmentAsync();
        var before = await harness.LoadAsync(number);

        using var response = await harness.PostAsync(number, AskRoute, harness.AssigneeToken(), AskBody(Past), NewKey(), before.Version);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("FOLLOW_UP_DATE_IN_PAST", await CodeAsync(response));
        var after = await harness.LoadAsync(number);
        Assert.Equal(before.Version, after.Version);
        Assert.Equal(ClaimStatus.InAssessment, after.Status);
    }

    [Fact]
    public async Task Ask_for_information_with_a_too_short_reason_is_422_REASON_LENGTH_INVALID()
    {
        var number = await harness.InAssessmentAsync();
        var before = await harness.LoadAsync(number);

        using var response = await harness.PostAsync(
            number, AskRoute, harness.AssigneeToken(), AskBody(Future, "short"), NewKey(), before.Version);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("REASON_LENGTH_INVALID", await CodeAsync(response));
    }

    [Fact]
    public async Task Ask_for_information_by_a_non_assignee_is_403_NOT_ASSIGNEE()
    {
        var number = await harness.InAssessmentAsync();
        var before = await harness.LoadAsync(number);

        using var response = await harness.PostAsync(
            number, AskRoute, await harness.OtherAdjusterTokenAsync(), AskBody(Future), NewKey(), before.Version);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("NOT_ASSIGNEE", await CodeAsync(response));
    }

    [Fact]
    public async Task Ask_for_information_on_a_closed_claim_is_409_CLAIM_CLOSED()
    {
        var number = await harness.ClosedAsync();
        var before = await harness.LoadAsync(number);

        using var response = await harness.PostAsync(number, AskRoute, harness.AssigneeToken(), AskBody(Future), NewKey(), before.Version);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("CLAIM_CLOSED", await CodeAsync(response));
    }

    [Fact]
    public async Task Ask_for_information_while_already_awaiting_is_409_INVALID_TRANSITION()
    {
        var number = await harness.AwaitingInformationAsync();
        var before = await harness.LoadAsync(number);

        using var response = await harness.PostAsync(number, AskRoute, harness.AssigneeToken(), AskBody(Future), NewKey(), before.Version);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("INVALID_TRANSITION", await CodeAsync(response));
    }

    [Fact]
    public async Task Ask_for_information_without_If_Match_is_428_and_with_a_stale_version_is_412_STALE_VERSION()
    {
        var number = await harness.InAssessmentAsync();
        var before = await harness.LoadAsync(number);

        using var missing = await harness.PostAsync(number, AskRoute, harness.AssigneeToken(), AskBody(Future), NewKey(), null);
        using var stale = await harness.PostAsync(number, AskRoute, harness.AssigneeToken(), AskBody(Future), NewKey(), before.Version - 1);

        Assert.Equal(HttpStatusCode.PreconditionRequired, missing.StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        Assert.Equal("STALE_VERSION", await CodeAsync(stale));
    }

    [Fact]
    public async Task Ask_for_information_without_an_Idempotency_Key_is_400_IDEMPOTENCY_KEY_REQUIRED()
    {
        var number = await harness.InAssessmentAsync();
        var before = await harness.LoadAsync(number);

        using var response = await harness.PostAsync(number, AskRoute, harness.AssigneeToken(), AskBody(Future), null, before.Version);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("IDEMPOTENCY_KEY_REQUIRED", await CodeAsync(response));
    }

    [Fact]
    public async Task Ask_for_information_without_a_token_is_401_and_by_a_manager_is_403_ROLE_NOT_PERMITTED()
    {
        var number = await harness.InAssessmentAsync();
        var before = await harness.LoadAsync(number);

        using var anonymous = await harness.PostAsync(number, AskRoute, null, AskBody(Future), NewKey(), before.Version);
        using var manager = await harness.PostAsync(
            number, AskRoute, await harness.ManagerTokenAsync(), AskBody(Future), NewKey(), before.Version);

        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, manager.StatusCode);
        Assert.Equal("ROLE_NOT_PERMITTED", await CodeAsync(manager));
    }

    [Fact]
    public async Task Information_received_returns_the_claim_to_InAssessment_and_keeps_the_follow_up_date()
    {
        var number = await harness.AwaitingInformationAsync();
        var before = await harness.LoadAsync(number);

        using var response = await harness.PostAsync(number, ReceivedRoute, harness.AssigneeToken(), null, NewKey(), before.Version);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal($"\"{before.Version + 1}\"", response.Headers.ETag?.Tag);
        var after = await harness.LoadAsync(number);
        Assert.Equal(ClaimStatus.InAssessment, after.Status);
        Assert.Equal(Future, after.FollowUpDate);
        var received = Assert.Single(await harness.AuditEventsAsync(after.Id), e => e.Type == AuditEventType.InformationReceived);
        Assert.Equal(after.Version, received.ClaimVersion);
    }

    [Fact]
    public async Task Information_received_replay_with_the_same_key_adds_no_second_event()
    {
        var number = await harness.AwaitingInformationAsync();
        var before = await harness.LoadAsync(number);
        var key = NewKey();
        using var first = await harness.PostAsync(number, ReceivedRoute, harness.AssigneeToken(), null, key, before.Version);

        using var replay = await harness.PostAsync(number, ReceivedRoute, harness.AssigneeToken(), null, key, before.Version);

        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(first.Headers.ETag?.Tag, replay.Headers.ETag?.Tag);
        var after = await harness.LoadAsync(number);
        Assert.Single(await harness.AuditEventsAsync(after.Id), e => e.Type == AuditEventType.InformationReceived);
    }

    [Fact]
    public async Task Information_received_on_an_InAssessment_claim_is_409_INVALID_TRANSITION()
    {
        var number = await harness.InAssessmentAsync();
        var before = await harness.LoadAsync(number);

        using var response = await harness.PostAsync(number, ReceivedRoute, harness.AssigneeToken(), null, NewKey(), before.Version);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("INVALID_TRANSITION", await CodeAsync(response));
    }

    [Fact]
    public async Task Information_received_by_a_non_assignee_is_403_NOT_ASSIGNEE_and_on_a_closed_claim_409_CLAIM_CLOSED()
    {
        var awaiting = await harness.AwaitingInformationAsync();
        var awaitingVersion = (await harness.LoadAsync(awaiting)).Version;
        var closed = await harness.ClosedAsync();
        var closedVersion = (await harness.LoadAsync(closed)).Version;

        using var other = await harness.PostAsync(
            awaiting, ReceivedRoute, await harness.OtherAdjusterTokenAsync(), null, NewKey(), awaitingVersion);
        using var onClosed = await harness.PostAsync(closed, ReceivedRoute, harness.AssigneeToken(), null, NewKey(), closedVersion);

        Assert.Equal(HttpStatusCode.Forbidden, other.StatusCode);
        Assert.Equal("NOT_ASSIGNEE", await CodeAsync(other));
        Assert.Equal(HttpStatusCode.Conflict, onClosed.StatusCode);
        Assert.Equal("CLAIM_CLOSED", await CodeAsync(onClosed));
    }

    [Fact]
    public async Task Information_received_header_refusals_401_and_Manager_403()
    {
        var number = await harness.AwaitingInformationAsync();
        var version = (await harness.LoadAsync(number)).Version;

        using var noKey = await harness.PostAsync(number, ReceivedRoute, harness.AssigneeToken(), null, null, version);
        using var noMatch = await harness.PostAsync(number, ReceivedRoute, harness.AssigneeToken(), null, NewKey(), null);
        using var anonymous = await harness.PostAsync(number, ReceivedRoute, null, null, NewKey(), version);
        using var manager = await harness.PostAsync(number, ReceivedRoute, await harness.ManagerTokenAsync(), null, NewKey(), version);

        Assert.Equal(HttpStatusCode.BadRequest, noKey.StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionRequired, noMatch.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, manager.StatusCode);
    }
}
