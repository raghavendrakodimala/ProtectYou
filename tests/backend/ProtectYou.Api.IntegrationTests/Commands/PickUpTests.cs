using System.Net;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Infrastructure.Seeding;
using static ProtectYou.Api.IntegrationTests.Commands.CommandTestHost;

namespace ProtectYou.Api.IntegrationTests.Commands;

/// <summary>
/// Task T6.01, E23 pick up (SQ-01; FR-24, AC-16.x): the happy path, the role and token refusals, the domain refusal and the
/// 404, through the app's own authentication, authorization, rate-limit and command pipeline.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class PickUpTests(TestDatabase database) : IAsyncLifetime
{
    private readonly WorkbenchFactory factory = new(database);

    public async ValueTask InitializeAsync() => await factory.ReseedAsync();

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public async Task An_adjuster_picks_up_a_lodged_claim_and_gets_the_summary_with_the_new_ETag_and_one_audit_event()
    {
        using var client = factory.CreateClient();
        var before = await LoadAsync(factory.Services, LodgedClaim);
        var eventsBefore = (await AuditEventsAsync(factory.Services, before.Id)).Count;
        var key = NewKey();

        using var request = PickUp(LodgedClaim, Token(factory.Services, SeedScenarioCatalogue.AdjusterA), key, Quote(before.Version));
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(Quote(before.Version + 1), Assert.Single(response.Headers.GetValues("ETag")));
        Assert.Equal("no-store", Assert.Single(response.Headers.GetValues("Cache-Control")));
        var body = await BodyAsync(response);
        Assert.Equal(LodgedClaim, (string?)body["claimNumber"]);
        Assert.Equal(before.Version + 1, (int?)body["version"]);
        Assert.Equal(nameof(ClaimStatus.InAssessment), (string?)body["status"]);

        var after = await LoadAsync(factory.Services, LodgedClaim);
        Assert.Equal(SeedScenarioCatalogue.AdjusterA.Id, after.AssigneeId);
        var events = await AuditEventsAsync(factory.Services, before.Id);
        Assert.Equal(eventsBefore + 1, events.Count);
        var picked = events[^1];
        Assert.Equal(AuditEventType.PickedUp, picked.Type);
        Assert.Equal(before.Version + 1, picked.ClaimVersion);
        Assert.Equal(SeedScenarioCatalogue.AdjusterA.Id, picked.ActorId);
        Assert.Equal(1, await RecordCountAsync(factory.Services, key));
    }

    [Fact]
    public async Task A_request_without_a_token_is_401()
    {
        using var client = factory.CreateClient();
        using var request = PickUp(LodgedClaim, bearer: null, NewKey(), Quote(1));
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("UNAUTHENTICATED", (string?)(await BodyAsync(response))["code"]);
    }

    [Fact]
    public async Task A_manager_is_403_and_nothing_is_written()
    {
        using var client = factory.CreateClient();
        var before = await LoadAsync(factory.Services, LodgedClaim);
        var key = NewKey();

        using var request = PickUp(LodgedClaim, Token(factory.Services, SeedScenarioCatalogue.Manager), key, Quote(before.Version));
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("ROLE_NOT_PERMITTED", (string?)(await BodyAsync(response))["code"]);
        Assert.Equal(0, await RecordCountAsync(factory.Services, key));
        Assert.Equal(before.Version, (await LoadAsync(factory.Services, LodgedClaim)).Version);
    }

    [Fact]
    public async Task An_unknown_claim_is_404_CLAIM_NOT_FOUND_and_leaves_no_record()
    {
        using var client = factory.CreateClient();
        var key = NewKey();

        using var request = PickUp("UK-MOT-999999", Token(factory.Services, SeedScenarioCatalogue.AdjusterA), key, Quote(1));
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("CLAIM_NOT_FOUND", (string?)(await BodyAsync(response))["code"]);
        Assert.Equal(0, await RecordCountAsync(factory.Services, key));
    }

    [Fact]
    public async Task A_claim_that_is_already_picked_up_is_409_INVALID_TRANSITION_with_no_audit_event_and_no_record()
    {
        using var client = factory.CreateClient();
        var claim = await LoadAsync(factory.Services, "UK-MOT-000124"); // InAssessment, assigned to adjuster.a
        var eventsBefore = (await AuditEventsAsync(factory.Services, claim.Id)).Count;
        var key = NewKey();

        using var request = PickUp(claim.Number.Value, Token(factory.Services, SeedScenarioCatalogue.AdjusterB), key, Quote(claim.Version));
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("INVALID_TRANSITION", (string?)(await BodyAsync(response))["code"]);
        Assert.Equal(eventsBefore, (await AuditEventsAsync(factory.Services, claim.Id)).Count);
        Assert.Equal(0, await RecordCountAsync(factory.Services, key));
    }
}
