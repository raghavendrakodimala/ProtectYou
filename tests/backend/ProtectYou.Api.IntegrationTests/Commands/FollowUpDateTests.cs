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
/// Task T6.02, E31 (design.md API contracts; INV-20; SQ-12; FR-38; AC-26.x): the follow-up date is set in an open
/// status without changing it; refusals 400 (missing date), 422 (past date), 403 (non-assignee), 409 (closed), 401 and
/// Manager 403.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class FollowUpDateTests(TestDatabase database) : IAsyncLifetime
{
    private const string Route = "follow-up-date";

    private readonly IdentityWorkbenchFactory factory = new(database);
    private InformationCommandHarness harness = null!;

    public async ValueTask InitializeAsync() => harness = await CreateAsync(factory);

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    private static JsonObject Body(DateOnly date) =>
        new() { ["followUpDate"] = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) };

    private static async Task<string?> CodeAsync(HttpResponseMessage response) => (string?)(await BodyAsync(response))["code"];

    [Fact]
    public async Task Setting_the_follow_up_date_keeps_the_status_and_adds_one_versioned_audit_event()
    {
        var number = await harness.InAssessmentAsync();
        var before = await harness.LoadAsync(number);

        using var response = await harness.PostAsync(number, Route, harness.AssigneeToken(), Body(Future), NewKey(), before.Version);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal($"\"{before.Version + 1}\"", response.Headers.ETag?.Tag);
        Assert.Equal(before.Version + 1, (int?)(await BodyAsync(response))["version"]);
        var after = await harness.LoadAsync(number);
        Assert.Equal(ClaimStatus.InAssessment, after.Status);
        Assert.Equal(Future, after.FollowUpDate);
        var set = Assert.Single(await harness.AuditEventsAsync(after.Id), e => e.Type == AuditEventType.FollowUpDateSet);
        Assert.Equal(after.Version, set.ClaimVersion);
    }

    [Fact]
    public async Task Setting_the_follow_up_date_while_awaiting_information_keeps_AwaitingInformation()
    {
        var number = await harness.AwaitingInformationAsync();
        var before = await harness.LoadAsync(number);
        var later = Future.AddDays(5);

        using var response = await harness.PostAsync(number, Route, harness.AssigneeToken(), Body(later), NewKey(), before.Version);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var after = await harness.LoadAsync(number);
        Assert.Equal(ClaimStatus.AwaitingInformation, after.Status);
        Assert.Equal(later, after.FollowUpDate);
    }

    [Fact]
    public async Task Replay_with_the_same_key_adds_no_second_event_and_another_body_is_422_IDEMPOTENCY_KEY_REUSED()
    {
        var number = await harness.InAssessmentAsync();
        var before = await harness.LoadAsync(number);
        var key = NewKey();
        using var first = await harness.PostAsync(number, Route, harness.AssigneeToken(), Body(Future), key, before.Version);

        using var replay = await harness.PostAsync(number, Route, harness.AssigneeToken(), Body(Future), key, before.Version);
        using var reused = await harness.PostAsync(number, Route, harness.AssigneeToken(), Body(Future.AddDays(1)), key, before.Version);

        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(first.Headers.ETag?.Tag, replay.Headers.ETag?.Tag);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, reused.StatusCode);
        Assert.Equal("IDEMPOTENCY_KEY_REUSED", await CodeAsync(reused));
        var after = await harness.LoadAsync(number);
        Assert.Single(await harness.AuditEventsAsync(after.Id), e => e.Type == AuditEventType.FollowUpDateSet);
    }

    [Fact]
    public async Task Missing_follow_up_date_is_400_naming_the_followUpDate_field()
    {
        var number = await harness.InAssessmentAsync();
        var before = await harness.LoadAsync(number);

        using var response = await harness.PostAsync(number, Route, harness.AssigneeToken(), new JsonObject(), NewKey(), before.Version);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await BodyAsync(response);
        Assert.Equal("VALIDATION_FAILED", (string?)body["code"]);
        Assert.NotNull(body["errors"]!["followUpDate"]);
    }

    [Fact]
    public async Task A_past_follow_up_date_is_422_FOLLOW_UP_DATE_IN_PAST_and_stores_nothing()
    {
        var number = await harness.InAssessmentAsync();
        var before = await harness.LoadAsync(number);

        using var response = await harness.PostAsync(number, Route, harness.AssigneeToken(), Body(Past), NewKey(), before.Version);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("FOLLOW_UP_DATE_IN_PAST", await CodeAsync(response));
        Assert.Equal(before.Version, (await harness.LoadAsync(number)).Version);
    }

    [Fact]
    public async Task A_non_assignee_is_403_NOT_ASSIGNEE_and_a_closed_claim_is_409_CLAIM_CLOSED()
    {
        var open = await harness.InAssessmentAsync();
        var openVersion = (await harness.LoadAsync(open)).Version;
        var closed = await harness.ClosedAsync();
        var closedVersion = (await harness.LoadAsync(closed)).Version;

        using var other = await harness.PostAsync(
            open, Route, await harness.OtherAdjusterTokenAsync(), Body(Future), NewKey(), openVersion);
        using var onClosed = await harness.PostAsync(closed, Route, harness.AssigneeToken(), Body(Future), NewKey(), closedVersion);

        Assert.Equal(HttpStatusCode.Forbidden, other.StatusCode);
        Assert.Equal("NOT_ASSIGNEE", await CodeAsync(other));
        Assert.Equal(HttpStatusCode.Conflict, onClosed.StatusCode);
        Assert.Equal("CLAIM_CLOSED", await CodeAsync(onClosed));
    }

    [Fact]
    public async Task Header_refusals_401_and_Manager_403()
    {
        var number = await harness.InAssessmentAsync();
        var version = (await harness.LoadAsync(number)).Version;
        var body = Body(Future);

        using var noKey = await harness.PostAsync(number, Route, harness.AssigneeToken(), body, null, version);
        using var noMatch = await harness.PostAsync(number, Route, harness.AssigneeToken(), body, NewKey(), null);
        using var stale = await harness.PostAsync(number, Route, harness.AssigneeToken(), body, NewKey(), version - 1);
        using var anonymous = await harness.PostAsync(number, Route, null, body, NewKey(), version);
        using var manager = await harness.PostAsync(number, Route, await harness.ManagerTokenAsync(), body, NewKey(), version);

        Assert.Equal(HttpStatusCode.BadRequest, noKey.StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionRequired, noMatch.StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, manager.StatusCode);
        Assert.Equal("ROLE_NOT_PERMITTED", await CodeAsync(manager));
    }
}
