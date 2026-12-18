using System.Net;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Commands;

/// <summary>
/// Task T6.03, E27 back to assessment (SQ-12, T5; FR-28; AC-19.x) through the real pipeline against
/// <c>protectyou_test</c>: the move, the waiting Indemnity payment, the reason rule and the endpoint refusals.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class BackToAssessmentTests : IAsyncLifetime
{
    private const string Approved = "UK-MOT-000123";
    private const string WithAlert = "UK-MOT-000188";
    private const string WithWaitingPayment = "UK-MOT-000182";
    private const string Reason = "{\"reason\":\"The repair estimate needs another look.\"}";

    private readonly WorkbenchFactory factory;
    private readonly ClaimCommandHost host;

    public BackToAssessmentTests(TestDatabase database)
    {
        factory = new WorkbenchFactory(database);
        host = new ClaimCommandHost(factory, database);
    }

    public async ValueTask InitializeAsync() => await factory.ReseedAsync();

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public async Task Back_to_assessment_returns_200_InAssessment_with_one_event_and_no_letter()
    {
        var version = await host.VersionAsync(Approved);
        var lettersBefore = await host.CountAsync("select count(*) from communications.letters");

        using var response = await host.PostAsync(Approved, ClaimCommandHost.BackAction, Reason, host.AdjusterA, ClaimCommandHost.NewKey(), version);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal($"\"{version + 1}\"", response.Headers.ETag?.Tag);
        var body = await ClaimCommandHost.BodyAsync(response);
        Assert.Equal("InAssessment", (string?)body["status"]);
        Assert.False((bool?)body["coverageOverridden"]);
        Assert.Equal(1L, await host.CountAsync(
            "select count(*) from audit.audit_events a join claims.claims c on c.id = a.claim_id "
            + "where c.claim_number = @n and a.event_type = 'BackToAssessment' and a.claim_version = @v and a.reason = 'The repair estimate needs another look.'",
            ("n", Approved), ("v", version + 1)));
        Assert.Equal(lettersBefore, await host.CountAsync("select count(*) from communications.letters"));
    }

    [Fact]
    public async Task After_an_override_approval_coverageOverridden_is_false_once_moved_back()
    {
        using var response = await host.PostAsync(WithAlert, ClaimCommandHost.BackAction, Reason, host.AdjusterA, ClaimCommandHost.NewKey(), await host.VersionAsync(WithAlert));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False((bool?)(await ClaimCommandHost.BodyAsync(response))["coverageOverridden"]);
    }

    [Fact]
    public async Task A_waiting_Indemnity_payment_refuses_409_PAYMENT_PENDING()
    {
        var version = await host.VersionAsync(WithWaitingPayment);

        using var response = await host.PostAsync(WithWaitingPayment, ClaimCommandHost.BackAction, Reason, host.AdjusterA, ClaimCommandHost.NewKey(), version);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("PAYMENT_PENDING", (string?)(await ClaimCommandHost.BodyAsync(response))["code"]);
        Assert.Equal(version, await host.VersionAsync(WithWaitingPayment));
    }

    [Theory]
    [InlineData("{\"reason\":\"short\"}")]
    [InlineData("{}")]
    public async Task A_missing_or_short_reason_is_refused_422_REASON_LENGTH_INVALID(string json)
    {
        using var response = await host.PostAsync(Approved, ClaimCommandHost.BackAction, json, host.AdjusterA, ClaimCommandHost.NewKey(), await host.VersionAsync(Approved));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("REASON_LENGTH_INVALID", (string?)(await ClaimCommandHost.BodyAsync(response))["code"]);
    }

    [Fact]
    public async Task Replay_with_the_same_key_writes_no_second_event()
    {
        var version = await host.VersionAsync(Approved);
        var key = ClaimCommandHost.NewKey();
        using var first = await host.PostAsync(Approved, ClaimCommandHost.BackAction, Reason, host.AdjusterA, key, version);

        using var replay = await host.PostAsync(Approved, ClaimCommandHost.BackAction, Reason, host.AdjusterA, key, version);

        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal($"\"{version + 1}\"", replay.Headers.ETag?.Tag);
        Assert.Equal(1L, await host.CountAsync(
            "select count(*) from audit.audit_events a join claims.claims c on c.id = a.claim_id where c.claim_number = @n and a.event_type = 'BackToAssessment'",
            ("n", Approved)));
    }

    [Fact]
    public async Task A_malformed_body_is_refused_400_VALIDATION_FAILED()
    {
        using var response = await host.PostAsync(Approved, ClaimCommandHost.BackAction, "{", host.AdjusterA, ClaimCommandHost.NewKey(), await host.VersionAsync(Approved));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("VALIDATION_FAILED", (string?)(await ClaimCommandHost.BodyAsync(response))["code"]);
    }

    [Fact]
    public async Task A_missing_Idempotency_Key_is_refused_400_and_a_missing_If_Match_428()
    {
        using var noKey = await host.PostAsync(Approved, ClaimCommandHost.BackAction, Reason, host.AdjusterA, key: null, await host.VersionAsync(Approved));
        using var noVersion = await host.PostAsync(Approved, ClaimCommandHost.BackAction, Reason, host.AdjusterA, ClaimCommandHost.NewKey(), version: null);

        Assert.Equal(HttpStatusCode.BadRequest, noKey.StatusCode);
        Assert.Equal("IDEMPOTENCY_KEY_REQUIRED", (string?)(await ClaimCommandHost.BodyAsync(noKey))["code"]);
        Assert.Equal((HttpStatusCode)428, noVersion.StatusCode);
    }

    [Fact]
    public async Task A_stale_version_is_refused_412()
    {
        using var response = await host.PostAsync(Approved, ClaimCommandHost.BackAction, Reason, host.AdjusterA, ClaimCommandHost.NewKey(), await host.VersionAsync(Approved) + 3);

        Assert.Equal(HttpStatusCode.PreconditionFailed, response.StatusCode);
        Assert.Equal("STALE_VERSION", (string?)(await ClaimCommandHost.BodyAsync(response))["code"]);
    }

    [Fact]
    public async Task No_token_is_refused_401_and_a_Manager_403()
    {
        var version = await host.VersionAsync(Approved);

        using var anonymous = await host.PostAsync(Approved, ClaimCommandHost.BackAction, Reason, bearer: null, ClaimCommandHost.NewKey(), version);
        using var manager = await host.PostAsync(Approved, ClaimCommandHost.BackAction, Reason, host.Manager, ClaimCommandHost.NewKey(), version);

        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, manager.StatusCode);
        Assert.Equal("ROLE_NOT_PERMITTED", (string?)(await ClaimCommandHost.BodyAsync(manager))["code"]);
    }
}
