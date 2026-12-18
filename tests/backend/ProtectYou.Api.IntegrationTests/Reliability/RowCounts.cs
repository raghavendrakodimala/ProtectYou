using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Reliability;

/// <summary>Row counts of the tables a command may write (T8.07), read straight from <c>protectyou_test</c>.</summary>
internal static class RowCounts
{
    private static readonly string[] Tables =
    [
        "audit.audit_events", "communications.letters", "documents.documents", "claims.file_notes", "communications.messages",
        "claims.payments", "claims.reserve_movements", "platform.idempotency_records",
    ];

    /// <summary>Counts the rows of every command-written table.</summary>
    /// <param name="database">The test database.</param>
    /// <returns>Table name to row count.</returns>
    public static async Task<IReadOnlyDictionary<string, long>> ReadAsync(TestDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);

        var counts = new Dictionary<string, long>(StringComparer.Ordinal);
        await using var connection = await database.OpenConnectionAsync();
        foreach (var table in Tables)
        {
            // The table names are constants of this class, never input.
            await using var command = new Npgsql.NpgsqlCommand("SELECT count(*) FROM " + table, connection);
            counts[table] = (long)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
        }

        return counts;
    }
}
