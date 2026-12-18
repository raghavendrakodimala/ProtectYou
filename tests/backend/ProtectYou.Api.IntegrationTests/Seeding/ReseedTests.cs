using System.Globalization;
using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Seeding;

/// <summary>
/// Task T8.05: the demo reset (FR-131, NFR-19, VN-05; design.md Security step 4 "reseed and the table list"). After
/// commands have changed the data, <c>reseed</c> restores the start state: the same claims in the same states with the
/// same figures and audit counts, and an empty idempotency table. The state is compared by natural keys (claim numbers,
/// user names), because generated ids and instants differ between runs.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class ReseedTests(TestDatabase database) : IAsyncLifetime
{
    private readonly WorkbenchFactory factory = new(database);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await factory.ReseedAsync();

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public async Task Reseed_twice_gives_the_same_state()
    {
        var first = await SnapshotAsync();

        await factory.ReseedAsync();

        Assert.Equal(first, await SnapshotAsync());
    }

    [Fact]
    public async Task Reseed_after_commands_restores_the_start_state_and_empties_the_idempotency_records()
    {
        var start = await SnapshotAsync();

        var password = factory.Services.GetRequiredService<IConfiguration>()["Demo:Password"]!;
        var api = await WorkbenchApiSession.SignInAsync(factory.CreateClient(), "adjuster.a", password, Cancellation);

        // E23 pick up the unassigned Lodged claim, then E32 change its reserve and E31 set a follow-up date.
        var summary = await api.GetAsync("/api/claims/UK-MOT-000150", Cancellation);
        var pickUp = await api.PostAsync("/api/claims/UK-MOT-000150/pick-up", null, summary.Version, Cancellation);
        Assert.Equal(HttpStatusCode.OK, pickUp.Status);
        var reserve = await api.PostAsync(
            "/api/claims/UK-MOT-000150/reserves",
            new { costType = "Indemnity", newTotal = "2000.00", reason = "Initial estimate from the repairer's quote." },
            pickUp.Version,
            Cancellation);
        Assert.Equal(HttpStatusCode.OK, reserve.Status);

        await using (var connection = await database.OpenConnectionAsync())
        {
            Assert.True(Convert.ToInt64(await TestDatabase.ScalarAsync(connection, null, "select count(*) from platform.idempotency_records"), CultureInfo.InvariantCulture) >= 2);
        }

        Assert.NotEqual(start, await SnapshotAsync());

        await factory.ReseedAsync();

        Assert.Equal(start, await SnapshotAsync());
        await using var after = await database.OpenConnectionAsync();
        Assert.Equal(0L, await TestDatabase.ScalarAsync(after, null, "select count(*) from platform.idempotency_records"));
    }

    private async Task<List<string>> SnapshotAsync()
    {
        await using var connection = await database.OpenConnectionAsync();
        var rows = new List<string>();

        rows.AddRange(await ListAsync(connection,
            "select 'user|' || username || '|' || role from identity.users order by 1"));
        rows.AddRange(await ListAsync(connection,
            "select 'claim|' || c.claim_number || '|' || c.status || '|' || coalesce(c.closure_outcome, '') || '|' || coalesce(u.username, '') || '|' || c.version || '|' || c.reopen_count "
            + "|| '|' || (select count(*) from audit.audit_events a where a.claim_id = c.id) "
            + "|| '|' || (select count(*) from claims.payments p where p.claim_id = c.id) "
            + "|| '|' || (select count(*) from claims.reserve_movements r where r.claim_id = c.id) "
            + "|| '|' || coalesce((select sum(delta_amount)::text from claims.reserve_movements r where r.claim_id = c.id), '0') "
            + "|| '|' || (select count(*) from communications.letters l where l.claim_id = c.id) "
            + "|| '|' || (select count(*) from claims.file_notes n where n.claim_id = c.id) "
            + "|| '|' || (select count(*) from communications.messages m where m.claim_id = c.id) "
            + "from claims.claims c left join identity.users u on u.id = c.assignee_id order by 1"));
        rows.AddRange(await ListAsync(connection,
            "select 'payment|' || c.claim_number || '|' || p.payment_number || '|' || p.status || '|' || p.gross_amount || '|' || p.excess_applied || '|' || p.net_amount "
            + "from claims.payments p join claims.claims c on c.id = p.claim_id order by 1"));
        foreach (var table in new[] { "policy.policies", "policy.policyholders", "repairer_network.repairers", "repairer_network.vendors", "documents.documents", "platform.idempotency_records" })
        {
            rows.Add($"count|{table}|" + Convert.ToInt64(await TestDatabase.ScalarAsync(connection, null, $"select count(*) from {table}"), CultureInfo.InvariantCulture));
        }

        return rows;
    }

    private static async Task<List<string>> ListAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        var values = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(Cancellation);
        while (await reader.ReadAsync(Cancellation))
        {
            values.Add(reader.GetString(0));
        }

        return values;
    }
}
