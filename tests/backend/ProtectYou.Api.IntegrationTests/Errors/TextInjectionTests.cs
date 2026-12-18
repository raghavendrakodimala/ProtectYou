using System.Net;
using System.Text.Json.Nodes;
using ProtectYou.Api.IntegrationTests.Commands;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Api.IntegrationTests.Persistence;
using ProtectYou.Domain.Audit;

namespace ProtectYou.Api.IntegrationTests.Errors;

/// <summary>
/// Task T6.07, T-INJ integration part (H52, LLD-2.11): braces in a closure text and in a duplicate original number are data,
/// never a template. The text is stored literally; the refusal for the original number does not format it.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class TextInjectionTests(TestDatabase database) : IAsyncLifetime
{
    private CloseHarness harness = null!;

    public async ValueTask InitializeAsync() => harness = await CloseHarness.StartAsync(database);

    public async ValueTask DisposeAsync() => await harness.DisposeAsync();

    [Fact]
    public async Task A_reason_with_braces_is_stored_literally_on_the_Closed_event()
    {
        var number = await harness.Scenario.LodgeAsync(ClaimStage.PickedUp);
        const string Text = "Withdrawn by {assignee} and {0} {claimNumber}.";
        using var client = harness.CreateClient();

        using var response = await CloseHarness.CloseAsync(
            client,
            number.Value,
            new JsonObject { ["outcome"] = "Withdrawn", ["text"] = Text },
            harness.AdjusterToken(),
            CloseHarness.NewKey(),
            await harness.VersionAsync(number));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(Text, (string?)(await CloseHarness.BodyAsync(response))["closure"]?["text"]);
        Assert.Equal(Text, Assert.Single(await harness.EventsAsync(number), e => e.Event.Type == AuditEventType.Closed).Event.Reason);
    }

    [Fact]
    public async Task A_duplicate_original_number_with_braces_is_refused_once_and_the_text_does_not_echo_or_format_it()
    {
        var number = await harness.Scenario.LodgeAsync(ClaimStage.PickedUp);
        const string Original = "{assignee}-{0}";
        using var client = harness.CreateClient();

        using var response = await CloseHarness.CloseAsync(
            client,
            number.Value,
            new JsonObject { ["outcome"] = "Duplicate", ["text"] = "Reported twice {assignee}.", ["originalClaimNumber"] = Original },
            harness.AdjusterToken(),
            CloseHarness.NewKey(),
            await harness.VersionAsync(number));
        var raw = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("DUPLICATE_ORIGINAL_INVALID", (string?)JsonNode.Parse(raw)!["code"]);
        Assert.DoesNotContain("{assignee}", raw, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, raw.Split("DUPLICATE_ORIGINAL_INVALID").Length - 1);
    }
}
