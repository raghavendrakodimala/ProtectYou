using System.Net;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Commands;

/// <summary>
/// Task T6.03, E26 approve (SQ-02, T4; FR-27, FR-86, FR-88; AC-18.x, AC-51.1) through the real pipeline against
/// <c>protectyou_test</c>: the approval and its letter in one transaction, replay, the coverage override, the H50
/// re-approval, and the endpoint refusals (400, 428, 401, 403, 412, 422).
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class ApproveTests : IAsyncLifetime
{
    private const string InAssessment = "UK-MOT-000124";
    private const string Reopened = "UK-MOT-000180";
    private const string WithAlert = "UK-MOT-000188";
    private const string NoBody = "{}";

    private readonly WorkbenchFactory factory;
    private readonly ClaimCommandHost host;

    public ApproveTests(TestDatabase database)
    {
        factory = new WorkbenchFactory(database);
        host = new ClaimCommandHost(factory, database);
    }

    public async ValueTask InitializeAsync() => await factory.ReseedAsync();

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public async Task Approve_returns_200_with_the_new_version_the_letter_and_one_linked_event()
    {
        var version = await host.VersionAsync(InAssessment);

        using var response = await host.PostAsync(InAssessment, ClaimCommandHost.ApproveAction, NoBody, host.AdjusterA, ClaimCommandHost.NewKey(), version);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal($"\"{version + 1}\"", response.Headers.ETag?.Tag);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var body = await ClaimCommandHost.BodyAsync(response);
        Assert.Equal("Approved", (string?)body["status"]);
        Assert.Equal(version + 1, (int?)body["version"]);
        Assert.False((bool?)body["coverageOverridden"]);

        // The letter is linked to the Approved audit event and carries the policy excess as an Amount (AC-51.1).
        Assert.Equal(1L, await host.CountAsync(
            "select count(*) from communications.letters l join audit.audit_events a on a.id = l.trigger_audit_event_id "
            + "join claims.claims c on c.id = l.claim_id where c.claim_number = @n and a.event_type = 'Approved' "
            + "and a.claim_version = @v and l.template_key = 'Approved' and l.subject = 'Your claim ' || c.claim_number || ' has been approved' "
            + "and position('GBP 500.00' in l.body) > 0 and position('{' in l.body) = 0",
            ("n", InAssessment), ("v", version + 1)));
    }

    [Fact]
    public async Task Replay_with_the_same_key_gives_the_same_answer_and_writes_no_second_letter_or_event()
    {
        var version = await host.VersionAsync(InAssessment);
        var key = ClaimCommandHost.NewKey();
        using var first = await host.PostAsync(InAssessment, ClaimCommandHost.ApproveAction, NoBody, host.AdjusterA, key, version);

        using var replay = await host.PostAsync(InAssessment, ClaimCommandHost.ApproveAction, NoBody, host.AdjusterA, key, version);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal($"\"{version + 1}\"", replay.Headers.ETag?.Tag);
        Assert.Equal(1L, await host.CountAsync(
            "select count(*) from communications.letters l join claims.claims c on c.id = l.claim_id where c.claim_number = @n and l.template_key = 'Approved'",
            ("n", InAssessment)));
        Assert.Equal(1L, await host.CountAsync(
            "select count(*) from audit.audit_events a join claims.claims c on c.id = a.claim_id where c.claim_number = @n and a.event_type = 'Approved'",
            ("n", InAssessment)));
    }

    [Fact]
    public async Task The_same_key_with_another_body_is_refused_422_IDEMPOTENCY_KEY_REUSED()
    {
        var version = await host.VersionAsync(InAssessment);
        var key = ClaimCommandHost.NewKey();
        using var first = await host.PostAsync(InAssessment, ClaimCommandHost.ApproveAction, NoBody, host.AdjusterA, key, version);

        using var reused = await host.PostAsync(InAssessment, ClaimCommandHost.ApproveAction, "{\"coverageOverrideReason\":\"A reason that is long enough.\"}", host.AdjusterA, key, version);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, reused.StatusCode);
        Assert.Equal("IDEMPOTENCY_KEY_REUSED", (string?)(await ClaimCommandHost.BodyAsync(reused))["code"]);
    }

    [Fact]
    public async Task An_active_coverage_alert_needs_a_reason_of_the_configured_length_and_the_response_says_overridden()
    {
        await BackToAssessmentAsync(WithAlert);

        var missing = await host.PostAsync(WithAlert, ClaimCommandHost.ApproveAction, NoBody, host.AdjusterA, ClaimCommandHost.NewKey(), await host.VersionAsync(WithAlert));
        var tooShort = await host.PostAsync(WithAlert, ClaimCommandHost.ApproveAction, "{\"coverageOverrideReason\":\"x\"}", host.AdjusterA, ClaimCommandHost.NewKey(), await host.VersionAsync(WithAlert));
        var accepted = await host.PostAsync(
            WithAlert,
            ClaimCommandHost.ApproveAction,
            "{\"coverageOverrideReason\":\"The broker confirmed cover was in force on the date of loss.\"}",
            host.AdjusterA,
            ClaimCommandHost.NewKey(),
            await host.VersionAsync(WithAlert));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, missing.StatusCode);
        Assert.Equal("COVERAGE_OVERRIDE_REQUIRED", (string?)(await ClaimCommandHost.BodyAsync(missing))["code"]);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, tooShort.StatusCode);
        Assert.Equal("REASON_LENGTH_INVALID", (string?)(await ClaimCommandHost.BodyAsync(tooShort))["code"]);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.True((bool?)(await ClaimCommandHost.BodyAsync(accepted))["coverageOverridden"]);
        missing.Dispose();
        tooShort.Dispose();
        accepted.Dispose();
    }

    [Fact]
    public async Task A_reopened_claim_with_indemnity_paid_is_approved_again_without_outstanding_indemnity_H50()
    {
        var version = await host.VersionAsync(Reopened);

        using var response = await host.PostAsync(Reopened, ClaimCommandHost.ApproveAction, NoBody, host.AdjusterA, ClaimCommandHost.NewKey(), version);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Approved", (string?)(await ClaimCommandHost.BodyAsync(response))["status"]);
    }

    [Fact]
    public async Task Another_adjuster_is_refused_403_NOT_ASSIGNEE()
    {
        var version = await host.VersionAsync(InAssessment);

        using var response = await host.PostAsync(InAssessment, ClaimCommandHost.ApproveAction, NoBody, host.AdjusterB, ClaimCommandHost.NewKey(), version);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("NOT_ASSIGNEE", (string?)(await ClaimCommandHost.BodyAsync(response))["code"]);
    }

    [Fact]
    public async Task A_stale_version_is_refused_412_STALE_VERSION_and_nothing_is_written()
    {
        var version = await host.VersionAsync(InAssessment);

        using var response = await host.PostAsync(InAssessment, ClaimCommandHost.ApproveAction, NoBody, host.AdjusterA, ClaimCommandHost.NewKey(), version + 3);

        Assert.Equal(HttpStatusCode.PreconditionFailed, response.StatusCode);
        Assert.Equal("STALE_VERSION", (string?)(await ClaimCommandHost.BodyAsync(response))["code"]);
        Assert.Equal(version, await host.VersionAsync(InAssessment));
    }

    [Fact]
    public async Task A_malformed_body_is_refused_400_VALIDATION_FAILED()
    {
        var version = await host.VersionAsync(InAssessment);

        using var response = await host.PostAsync(InAssessment, ClaimCommandHost.ApproveAction, "{", host.AdjusterA, ClaimCommandHost.NewKey(), version);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("VALIDATION_FAILED", (string?)(await ClaimCommandHost.BodyAsync(response))["code"]);
    }

    [Fact]
    public async Task A_missing_Idempotency_Key_is_refused_400_IDEMPOTENCY_KEY_REQUIRED()
    {
        var version = await host.VersionAsync(InAssessment);

        using var response = await host.PostAsync(InAssessment, ClaimCommandHost.ApproveAction, NoBody, host.AdjusterA, key: null, version);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("IDEMPOTENCY_KEY_REQUIRED", (string?)(await ClaimCommandHost.BodyAsync(response))["code"]);
    }

    [Fact]
    public async Task A_missing_If_Match_is_refused_428_IF_MATCH_REQUIRED()
    {
        using var response = await host.PostAsync(InAssessment, ClaimCommandHost.ApproveAction, NoBody, host.AdjusterA, ClaimCommandHost.NewKey(), version: null);

        Assert.Equal((HttpStatusCode)428, response.StatusCode);
        Assert.Equal("IF_MATCH_REQUIRED", (string?)(await ClaimCommandHost.BodyAsync(response))["code"]);
    }

    [Fact]
    public async Task No_token_is_refused_401_and_a_Manager_403_ROLE_NOT_PERMITTED()
    {
        var version = await host.VersionAsync(InAssessment);

        using var anonymous = await host.PostAsync(InAssessment, ClaimCommandHost.ApproveAction, NoBody, bearer: null, ClaimCommandHost.NewKey(), version);
        using var manager = await host.PostAsync(InAssessment, ClaimCommandHost.ApproveAction, NoBody, host.Manager, ClaimCommandHost.NewKey(), version);

        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, manager.StatusCode);
        Assert.Equal("ROLE_NOT_PERMITTED", (string?)(await ClaimCommandHost.BodyAsync(manager))["code"]);
        Assert.Equal(version, await host.VersionAsync(InAssessment));
    }

    private async Task BackToAssessmentAsync(string claimNumber)
    {
        using var response = await host.PostAsync(
            claimNumber,
            ClaimCommandHost.BackAction,
            "{\"reason\":\"Back for the coverage override reason.\"}",
            host.AdjusterA,
            ClaimCommandHost.NewKey(),
            await host.VersionAsync(claimNumber));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
