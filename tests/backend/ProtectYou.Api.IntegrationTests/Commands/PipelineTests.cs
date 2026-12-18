using System.Net;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Domain.Audit;
using ProtectYou.Infrastructure.Seeding;
using static ProtectYou.Api.IntegrationTests.Commands.CommandTestHost;

namespace ProtectYou.Api.IntegrationTests.Commands;

/// <summary>
/// Task T6.01, the command pipeline end to end through E23 (CP-1…CP-9; SQ-08; FR-61, FR-62, FR-113): replay, key reuse, the
/// header refusals and their precedence, stale versions and a parallel twin.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class PipelineTests(TestDatabase database) : IAsyncLifetime
{
    private readonly WorkbenchFactory factory = new(database);

    public async ValueTask InitializeAsync() => await factory.ReseedAsync();

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    private string AdjusterA => Token(factory.Services, SeedScenarioCatalogue.AdjusterA);

    [Fact]
    public async Task Replaying_the_same_key_gives_the_same_status_the_current_body_and_no_second_event()
    {
        using var client = factory.CreateClient();
        var claim = await LoadAsync(factory.Services, LodgedClaim);
        var key = NewKey();

        using var first = await client.SendAsync(PickUp(LodgedClaim, AdjusterA, key, Quote(claim.Version)), TestContext.Current.CancellationToken);
        var eventsAfterFirst = (await AuditEventsAsync(factory.Services, claim.Id)).Count;
        using var replay = await client.SendAsync(PickUp(LodgedClaim, AdjusterA, key, Quote(claim.Version)), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(first.StatusCode, replay.StatusCode);
        Assert.Equal(Quote(claim.Version + 1), Assert.Single(replay.Headers.GetValues("ETag")));
        Assert.Equal((await BodyAsync(first)).ToJsonString(), (await BodyAsync(replay)).ToJsonString());
        Assert.Equal(eventsAfterFirst, (await AuditEventsAsync(factory.Services, claim.Id)).Count);
        Assert.Equal(1, await RecordCountAsync(factory.Services, key));
    }

    [Fact]
    public async Task The_same_key_for_a_different_request_is_422_IDEMPOTENCY_KEY_REUSED_and_nothing_changes()
    {
        using var client = factory.CreateClient();
        var claim = await LoadAsync(factory.Services, LodgedClaim);
        var other = await LoadAsync(factory.Services, "UK-MOT-000124");
        var key = NewKey();
        using var first = await client.SendAsync(PickUp(LodgedClaim, AdjusterA, key, Quote(claim.Version)), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var eventsBefore = (await AuditEventsAsync(factory.Services, other.Id)).Count;

        using var reused = await client.SendAsync(PickUp(other.Number.Value, AdjusterA, key, Quote(other.Version)), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, reused.StatusCode);
        Assert.Equal("IDEMPOTENCY_KEY_REUSED", (string?)(await BodyAsync(reused))["code"]);
        Assert.Equal(eventsBefore, (await AuditEventsAsync(factory.Services, other.Id)).Count);
        Assert.Equal(1, await RecordCountAsync(factory.Services, key));
    }

    [Fact]
    public async Task A_missing_key_is_400_IDEMPOTENCY_KEY_REQUIRED()
    {
        using var client = factory.CreateClient();

        using var response = await client.SendAsync(PickUp(LodgedClaim, AdjusterA, key: null, Quote(1)), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("IDEMPOTENCY_KEY_REQUIRED", (string?)(await BodyAsync(response))["code"]);
    }

    [Fact]
    public async Task A_missing_If_Match_is_428_IF_MATCH_REQUIRED_and_leaves_no_record()
    {
        using var client = factory.CreateClient();
        var key = NewKey();

        using var response = await client.SendAsync(PickUp(LodgedClaim, AdjusterA, key, ifMatch: null), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.PreconditionRequired, response.StatusCode);
        Assert.Equal("IF_MATCH_REQUIRED", (string?)(await BodyAsync(response))["code"]);
        Assert.Equal(0, await RecordCountAsync(factory.Services, key));
    }

    [Fact]
    public async Task The_key_is_checked_before_If_Match_and_a_malformed_If_Match_is_400_VALIDATION_FAILED()
    {
        using var client = factory.CreateClient();

        using var noKeyBadMatch = await client.SendAsync(PickUp(LodgedClaim, AdjusterA, key: null, ifMatch: "7"), TestContext.Current.CancellationToken);
        using var badMatch = await client.SendAsync(PickUp(LodgedClaim, AdjusterA, NewKey(), ifMatch: "7"), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, noKeyBadMatch.StatusCode);
        Assert.Equal("IDEMPOTENCY_KEY_REQUIRED", (string?)(await BodyAsync(noKeyBadMatch))["code"]);
        Assert.Equal(HttpStatusCode.BadRequest, badMatch.StatusCode);
        Assert.Equal("VALIDATION_FAILED", (string?)(await BodyAsync(badMatch))["code"]);
    }

    [Fact]
    public async Task A_stale_version_is_412_naming_who_and_when_and_leaves_no_record_and_no_event()
    {
        using var client = factory.CreateClient();
        var claim = await LoadAsync(factory.Services, LodgedClaim);
        using var firstPick = await client.SendAsync(PickUp(LodgedClaim, AdjusterA, NewKey(), Quote(claim.Version)), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, firstPick.StatusCode);
        var eventsBefore = (await AuditEventsAsync(factory.Services, claim.Id)).Count;
        var staleKey = NewKey();

        using var stale = await client.SendAsync(
            PickUp(LodgedClaim, Token(factory.Services, SeedScenarioCatalogue.AdjusterB), staleKey, Quote(claim.Version)),
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        var body = await BodyAsync(stale);
        Assert.Equal("STALE_VERSION", (string?)body["code"]);
        Assert.Contains(SeedScenarioCatalogue.AdjusterA.DisplayName, (string?)body["detail"], StringComparison.Ordinal);
        Assert.Equal(claim.Version + 1, (int?)body["currentVersion"]);
        Assert.Equal(0, await RecordCountAsync(factory.Services, staleKey));
        Assert.Equal(eventsBefore, (await AuditEventsAsync(factory.Services, claim.Id)).Count);
    }

    [Fact]
    public async Task Two_parallel_requests_with_the_same_key_give_one_event_and_the_same_answer()
    {
        using var client = factory.CreateClient();
        var claim = await LoadAsync(factory.Services, LodgedClaim);
        var eventsBefore = (await AuditEventsAsync(factory.Services, claim.Id)).Count;
        var key = NewKey();
        var token = AdjusterA;

        var sends = await Task.WhenAll(Enumerable.Range(0, 2).Select(async _ =>
        {
            using var response = await client.SendAsync(PickUp(LodgedClaim, token, key, Quote(claim.Version)), TestContext.Current.CancellationToken);
            return (response.StatusCode, Body: (await BodyAsync(response)).ToJsonString());
        }));

        Assert.All(sends, s => Assert.Equal(HttpStatusCode.OK, s.StatusCode));
        Assert.Equal(sends[0].Body, sends[1].Body);
        var events = await AuditEventsAsync(factory.Services, claim.Id);
        Assert.Equal(eventsBefore + 1, events.Count);
        Assert.Single(events, e => e.Type == AuditEventType.PickedUp && e.ClaimVersion == claim.Version + 1);
        Assert.Equal(1, await RecordCountAsync(factory.Services, key));
    }

    [Fact]
    public async Task Two_parallel_requests_with_different_keys_give_one_200_and_one_412_never_a_500()
    {
        using var client = factory.CreateClient();
        var claim = await LoadAsync(factory.Services, LodgedClaim);
        var token = AdjusterA;

        var statuses = await Task.WhenAll(Enumerable.Range(0, 2).Select(async _ =>
        {
            using var response = await client.SendAsync(PickUp(LodgedClaim, token, NewKey(), Quote(claim.Version)), TestContext.Current.CancellationToken);
            return response.StatusCode;
        }));

        Assert.Equal(1, statuses.Count(s => s == HttpStatusCode.OK));
        Assert.Equal(1, statuses.Count(s => s == HttpStatusCode.PreconditionFailed));
        Assert.Equal(claim.Version + 1, (await LoadAsync(factory.Services, LodgedClaim)).Version);
    }
}
