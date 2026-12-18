using System.Net;
using System.Text.Json.Nodes;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Commands;

/// <summary>
/// Task T6.04, E32 set reserve (SQ-03; FR-49…FR-52; AC-32.x; CP-2…CP-8): 200 with the new <c>ETag</c> and one audit event,
/// the no-change outcome (unchanged version, no event, no idempotency record), replay, 400 for the key and body, 428, 412,
/// 403, 422. Each mutating test uses its own seeded claim, so the demo data is seeded once per class.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class ReserveSetTests(ReserveTests.Host host) : IClassFixture<ReserveTests.Host>
{
    private const string Reason = "Repairer's inspection raised the estimate for the rear damage.";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static string Json(string total, string? reason = Reason, string costType = "Indemnity") =>
        new JsonObject { ["costType"] = costType, ["newTotal"] = total, ["reason"] = reason }.ToJsonString();

    [Fact]
    public async Task A_new_total_gives_200_the_next_ETag_one_movement_and_one_audit_event()
    {
        const string claim = "UK-MOT-000124";
        var before = await host.StateAsync(claim);
        var audit = await host.AuditCountAsync(claim);

        using var response = await host.SetAsync(claim, host.AdjusterA, Json("3000.00"), "reserve-happy", before.Version);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal($"\"{before.Version + 1}\"", response.Headers.ETag?.Tag);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal((before.Version + 1, before.Movements + 1), await host.StateAsync(claim));
        Assert.Equal(audit + 1, await host.AuditCountAsync(claim));
    }

    [Fact]
    public async Task The_same_key_again_replays_the_status_and_adds_no_second_event()
    {
        const string claim = "UK-MOT-000123";
        var before = await host.StateAsync(claim);

        using var first = await host.SetAsync(claim, host.AdjusterA, Json("3100.00"), "reserve-replay", before.Version);
        var audit = await host.AuditCountAsync(claim);
        using var replay = await host.SetAsync(claim, host.AdjusterA, Json("3100.00"), "reserve-replay", before.Version);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(first.Headers.ETag?.Tag, replay.Headers.ETag?.Tag);
        Assert.Equal(audit, await host.AuditCountAsync(claim));
    }

    [Fact]
    public async Task The_same_key_with_another_body_gets_422_IDEMPOTENCY_KEY_REUSED()
    {
        const string claim = "UK-MOT-000131";
        var before = await host.StateAsync(claim);

        using var first = await host.SetAsync(claim, host.AdjusterA, Json("1300.00"), "reserve-reused", before.Version);
        using var other = await host.SetAsync(claim, host.AdjusterA, Json("1400.00"), "reserve-reused", before.Version);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, other.StatusCode);
        Assert.Equal("IDEMPOTENCY_KEY_REUSED", (string?)(await TestSupport.BodyAsync(other))["code"]);
    }

    [Fact]
    public async Task The_current_total_is_a_200_with_no_event_no_version_change_and_no_idempotency_record()
    {
        const string claim = "UK-MOT-000184";
        var before = await host.StateAsync(claim);
        var audit = await host.AuditCountAsync(claim);
        var records = (await host.CountsAsync()).Records;

        using var response = await host.SetAsync(claim, host.AdjusterA, Json("300.00", costType: "Expense"), "reserve-same", before.Version);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal($"\"{before.Version}\"", response.Headers.ETag?.Tag);
        Assert.Equal(before, await host.StateAsync(claim));
        Assert.Equal(audit, await host.AuditCountAsync(claim));
        Assert.Equal(records, (await host.CountsAsync()).Records);
    }

    [Fact]
    public async Task A_missing_key_gets_400_and_a_missing_If_Match_gets_428()
    {
        const string claim = "UK-MOT-000185";
        var version = (await host.StateAsync(claim)).Version;

        using var noKey = await host.SetAsync(claim, host.AdjusterA, Json("500.00"), null, version);
        using var noMatch = await host.SetAsync(claim, host.AdjusterA, Json("500.00"), "reserve-no-match", null);

        Assert.Equal(HttpStatusCode.BadRequest, noKey.StatusCode);
        Assert.Equal("IDEMPOTENCY_KEY_REQUIRED", (string?)(await TestSupport.BodyAsync(noKey))["code"]);
        Assert.Equal(HttpStatusCode.PreconditionRequired, noMatch.StatusCode);
        Assert.Equal("IF_MATCH_REQUIRED", (string?)(await TestSupport.BodyAsync(noMatch))["code"]);
    }

    [Fact]
    public async Task A_bad_body_with_no_key_gets_the_body_400_not_the_key_error()
    {
        using var response = await host.SetAsync("UK-MOT-000185", host.AdjusterA, """{"costType":"Cheque","newTotal":"1.00","reason":"x"}""", null, null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("VALIDATION_FAILED", (string?)(await TestSupport.BodyAsync(response))["code"]);
    }

    [Fact]
    public async Task A_stale_version_gets_412_STALE_VERSION()
    {
        const string claim = "UK-PRP-000186";
        var version = (await host.StateAsync(claim)).Version;

        using var response = await host.SetAsync(claim, host.AdjusterA, Json("9000.00"), "reserve-stale", version + 5);

        Assert.Equal(HttpStatusCode.PreconditionFailed, response.StatusCode);
        Assert.Equal("STALE_VERSION", (string?)(await TestSupport.BodyAsync(response))["code"]);
    }

    [Fact]
    public async Task A_manager_gets_403_and_a_non_assignee_gets_403_NOT_ASSIGNEE()
    {
        const string claim = "UK-MOT-000188";
        var version = (await host.StateAsync(claim)).Version;

        using var manager = await host.SetAsync(claim, host.Manager, Json("5000.00"), "reserve-mgr", version);
        using var other = await host.SetAsync(claim, host.AdjusterB, Json("5000.00"), "reserve-other", version);

        Assert.Equal(HttpStatusCode.Forbidden, manager.StatusCode);
        Assert.Equal("ROLE_NOT_PERMITTED", (string?)(await TestSupport.BodyAsync(manager))["code"]);
        Assert.Equal(HttpStatusCode.Forbidden, other.StatusCode);
        Assert.Equal("NOT_ASSIGNEE", (string?)(await TestSupport.BodyAsync(other))["code"]);
    }

    [Fact]
    public async Task No_token_gets_401()
    {
        using var response = await host.SetAsync("UK-MOT-000188", null, Json("5000.00"), "reserve-anon", 1);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_short_reason_gets_422_REASON_LENGTH_INVALID_and_a_total_below_the_floor_gets_422_with_the_floor()
    {
        const string claim = "UK-MOT-000182";
        var version = (await host.StateAsync(claim)).Version;

        using var shortReason = await host.SetAsync(claim, host.AdjusterA, Json("2300.00", reason: "x"), "reserve-reason", version);
        using var belowFloor = await host.SetAsync(claim, host.AdjusterA, Json("100.00"), "reserve-floor", version);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, shortReason.StatusCode);
        Assert.Equal("REASON_LENGTH_INVALID", (string?)(await TestSupport.BodyAsync(shortReason))["code"]);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, belowFloor.StatusCode);
        var body = await TestSupport.BodyAsync(belowFloor);
        Assert.Equal("RESERVE_BELOW_FLOOR", (string?)body["code"]);
        Assert.NotNull(body["floor"]);
        Assert.Equal(version, (await host.StateAsync(claim)).Version);
    }
}
