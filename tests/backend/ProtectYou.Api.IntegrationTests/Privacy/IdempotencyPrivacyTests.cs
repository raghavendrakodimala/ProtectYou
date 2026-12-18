using System.Net;
using ProtectYou.Api.IntegrationTests.Identity;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Privacy;

/// <summary>
/// AUTH-PRIVACY (Task T8.06; design.md "Required authorization tests", Migration plan privacy test, SA-Q1, DOM-45):
/// after the walkthrough commands, the appends and their replays, no seeded personal value, no free text, no file name
/// and no token appears in any row of <c>platform.idempotency_records</c>, which holds outcome references only.
/// Waits for the command endpoints E21 to E40 (start-ahead rule, SOFT predecessors).
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class IdempotencyPrivacyTests(TestDatabase database) : IAsyncLifetime
{
    private readonly IdentityWorkbenchFactory factory = new(database);

    public async ValueTask InitializeAsync() => await factory.ReseedAsync();

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public async Task AUTH_PRIVACY_no_personal_or_free_text_value_is_stored_in_idempotency_records_after_commands_appends_and_replays()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = factory.CreateClient();
        await WorkbenchApiSession.SignInAsync(client, "adjuster.a", factory.DemoPassword, ct);
        var token = client.DefaultRequestHeaders.Authorization!.Parameter!;
        var personal = await PrivacyScan.SeededPersonalValuesAsync(database);
        var walkthrough = await CommandWalkthrough.StartAsync(client, ct);

        await walkthrough.RunAsync();
        foreach (var (step, status) in await walkthrough.ReplayAsync())
        {
            Assert.True(status == step.Status, $"Replay of '{step.Name}' answered {(int)status}, expected the stored {(int)step.Status}.");
        }

        var rows = new List<string>();
        await using (var connection = await database.OpenConnectionAsync())
        await using (var command = new Npgsql.NpgsqlCommand("SELECT r::text FROM platform.idempotency_records r", connection))
        await using (var reader = await command.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                rows.Add(reader.GetString(0));
            }
        }

        // Every committed command wrote a record, so the scan below is not vacuous (replays added none).
        Assert.True(rows.Count >= 10, "Expected one idempotency record per committed command of the walkthrough.");
        var forbidden = personal.Concat(walkthrough.SentText).Append(token).Append(factory.DemoPassword);
        foreach (var row in rows)
        {
            foreach (var value in forbidden)
            {
                Assert.False(row.Contains(value, StringComparison.Ordinal), $"An idempotency record holds a forbidden value (length {value.Length}).");
            }
        }

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(new Uri("/api/me", UriKind.Relative), ct)).StatusCode);
    }
}
