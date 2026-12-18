using ProtectYou.Api.IntegrationTests.Identity;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Reliability;

/// <summary>
/// One event per command (Task T8.07; HLD-7 NFR-09, HLD-6.4, ADR-0004; AC-56.5): every command of the walkthrough writes
/// exactly one primary audit event (a payment or a closing also writes a letter, which is not an event), a preview and a
/// refused command write none, and a replay writes nothing. The only allowed linked extras (<c>NotificationFailed</c>
/// and the Duplicate entry on the original claim) do not occur on this path (a successful close as Settled). Waits for
/// the command endpoints E21 to E40 (start-ahead rule).
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class OneEventPerCommandTests(TestDatabase database) : IAsyncLifetime
{
    private readonly IdentityWorkbenchFactory factory = new(database);

    public async ValueTask InitializeAsync() => await factory.ReseedAsync();

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public async Task Every_command_of_the_walkthrough_writes_exactly_one_audit_event_and_previews_refusals_and_replays_write_none()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = factory.CreateClient();
        await WorkbenchApiSession.SignInAsync(client, "adjuster.a", factory.DemoPassword, ct);
        var walkthrough = await CommandWalkthrough.StartAsync(client, ct);
        var previous = await EventsAsync();

        await walkthrough.RunAsync(async step =>
        {
            var now = await EventsAsync();
            Assert.True(
                now - previous == step.ExpectedPrimaryEvents,
                $"Step '{step.Name}' wrote {now - previous} audit events, expected {step.ExpectedPrimaryEvents}.");
            previous = now;
        });

        await walkthrough.ReplayAsync();
        Assert.Equal(previous, await EventsAsync());
    }

    private async Task<long> EventsAsync()
    {
        await using var connection = await database.OpenConnectionAsync();
        await using var command = new Npgsql.NpgsqlCommand("SELECT count(*) FROM audit.audit_events", connection);
        return (long)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }
}
