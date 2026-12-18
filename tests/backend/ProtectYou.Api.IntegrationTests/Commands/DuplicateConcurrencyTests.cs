using System.Net;
using System.Text.Json.Nodes;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Api.IntegrationTests.Persistence;
using ProtectYou.Domain.Audit;

namespace ProtectYou.Api.IntegrationTests.Commands;

/// <summary>
/// Task T6.07, INV-16 and SAR-1-11: two claims closed as duplicates of each other at the same moment, so exactly one
/// succeeds. The loser is a 422 <c>DUPLICATE_ORIGINAL_INVALID</c> from the locked re-check, or the accepted 500 from the
/// <c>40P01</c> deadlock of crossed duplicates (design.md "Crossed duplicates", R1-8); never a second success.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class DuplicateConcurrencyTests(TestDatabase database) : IAsyncLifetime
{
    private CloseHarness harness = null!;

    public async ValueTask InitializeAsync() => harness = await CloseHarness.StartAsync(database);

    public async ValueTask DisposeAsync() => await harness.DisposeAsync();

    [Fact]
    public async Task Two_claims_closed_as_duplicates_of_each_other_in_parallel_give_exactly_one_success()
    {
        for (var round = 0; round < 3; round++)
        {
            var a = await harness.Scenario.LodgeAsync(ClaimStage.PickedUp);
            var b = await harness.Scenario.LodgeAsync(ClaimStage.PickedUp);
            var versionA = await harness.VersionAsync(a);
            var versionB = await harness.VersionAsync(b);
            using var client = harness.CreateClient();
            var token = harness.AdjusterToken();

            var closeA = CloseHarness.CloseAsync(client, a.Value, Body(b.Value), token, CloseHarness.NewKey(), versionA);
            var closeB = CloseHarness.CloseAsync(client, b.Value, Body(a.Value), token, CloseHarness.NewKey(), versionB);
            using var responseA = await closeA;
            using var responseB = await closeB;

            var statuses = new[] { responseA.StatusCode, responseB.StatusCode };
            Assert.Single(statuses, s => s == HttpStatusCode.OK);
            Assert.All(statuses.Where(s => s != HttpStatusCode.OK), s =>
                Assert.True(s is HttpStatusCode.UnprocessableEntity or HttpStatusCode.InternalServerError, $"Unexpected status {s}."));

            var closedA = (await harness.EventsAsync(a)).Count(e => e.Event.Type == AuditEventType.Closed);
            var closedB = (await harness.EventsAsync(b)).Count(e => e.Event.Type == AuditEventType.Closed);
            Assert.Equal(1, closedA + closedB);
        }
    }

    private static JsonObject Body(string original) => new()
    {
        ["outcome"] = "Duplicate",
        ["text"] = "Reported twice by the claimant.",
        ["originalClaimNumber"] = original,
    };
}
