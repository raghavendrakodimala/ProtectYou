using System.Net;
using System.Text.Json.Nodes;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Api.IntegrationTests.Persistence;
using ProtectYou.Domain.Audit;

namespace ProtectYou.Api.IntegrationTests.Commands;

/// <summary>Task T6.07, LD-16: a linked event of one command gets a higher <c>sequence</c> than its primary event.</summary>
[Collection(TestDatabase.Collection)]
public sealed class AuditOrderTests(TestDatabase database) : IAsyncLifetime
{
    private CloseHarness harness = null!;

    public async ValueTask InitializeAsync() => harness = await CloseHarness.StartAsync(database);

    public async ValueTask DisposeAsync() => await harness.DisposeAsync();

    [Fact]
    public async Task DuplicateRecorded_has_a_higher_sequence_than_the_Closed_event_it_relates_to()
    {
        var original = await harness.Scenario.LodgeAsync(ClaimStage.PickedUp);
        var duplicate = await harness.Scenario.LodgeAsync(ClaimStage.PickedUp);
        using var client = harness.CreateClient();

        using var response = await CloseHarness.CloseAsync(
            client,
            duplicate.Value,
            new JsonObject { ["outcome"] = "Duplicate", ["text"] = "Reported twice by the claimant.", ["originalClaimNumber"] = original.Value },
            harness.AdjusterToken(),
            CloseHarness.NewKey(),
            await harness.VersionAsync(duplicate));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var closed = Assert.Single(await harness.EventsAsync(duplicate), e => e.Event.Type == AuditEventType.Closed);
        var recorded = Assert.Single(await harness.EventsAsync(original), e => e.Event.Type == AuditEventType.DuplicateRecorded);
        Assert.Equal(closed.Event.Id, recorded.Event.RelatedEventId);
        Assert.True(recorded.Sequence > closed.Sequence);
    }
}
