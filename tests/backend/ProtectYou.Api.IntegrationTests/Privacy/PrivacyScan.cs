using ProtectYou.Api.IntegrationTests.Infrastructure;
using static ProtectYou.Api.IntegrationTests.Infrastructure.CapturingLoggerProvider;

namespace ProtectYou.Api.IntegrationTests.Privacy;

/// <summary>Helpers of the T8.06 tests: the seeded personal values and the text of a captured log line.</summary>
internal static class PrivacyScan
{
    private const int MinimumLength = 6;

    /// <summary>Reads every seeded personal value (policyholder names; claimant names, phones, e-mails, addresses).</summary>
    /// <param name="database">The test database.</param>
    /// <returns>The distinct values.</returns>
    public static async Task<IReadOnlyList<string>> SeededPersonalValuesAsync(TestDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);

        var values = new HashSet<string>(StringComparer.Ordinal);
        await using var connection = await database.OpenConnectionAsync();
        await using var command = new Npgsql.NpgsqlCommand(
            "SELECT name FROM policy.policyholders UNION SELECT name FROM claims.claimants UNION SELECT phone FROM claims.claimants "
            + "UNION SELECT email FROM claims.claimants UNION SELECT address FROM claims.claimants",
            connection);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            if (reader.GetString(0) is { Length: >= MinimumLength } value)
            {
                values.Add(value);
            }
        }

        Assert.NotEmpty(values);
        return [.. values];
    }

    /// <summary>
    /// The text a log line shows: the formatted message, every structured value, and the exception's type and stack (the
    /// exception message is the throwing code's own text and is not part of the rule).
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The text.</returns>
    public static string Text(LogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var parts = new List<string> { entry.Message };
        parts.AddRange(entry.State.Select(kv => kv.Value?.ToString() ?? string.Empty));
        if (entry.Exception is { } exception)
        {
            parts.Add(exception.GetType().FullName ?? string.Empty);
            parts.Add(exception.StackTrace ?? string.Empty);
        }

        return string.Join('\n', parts);
    }

    /// <summary>Fails when any entry's text contains any forbidden value.</summary>
    /// <param name="entries">The captured entries.</param>
    /// <param name="forbidden">The values that must never appear.</param>
    public static void AssertNone(IEnumerable<LogEntry> entries, IEnumerable<string> forbidden)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(forbidden);

        var needles = forbidden.Where(v => !string.IsNullOrEmpty(v)).Distinct(StringComparer.Ordinal).ToList();
        foreach (var entry in entries)
        {
            var text = Text(entry);
            foreach (var needle in needles)
            {
                Assert.False(
                    text.Contains(needle, StringComparison.Ordinal),
                    $"A log line (event {entry.EventId.Id}, {entry.Category}) contains a value that must never be logged (length {needle.Length}).");
            }
        }
    }

    /// <summary>Fails when an entry has a line break in its text or contains the forged marker.</summary>
    /// <param name="entries">The entries.</param>
    /// <param name="marker">A word that only the injected text contains.</param>
    public static void AssertNoForgedLine(IEnumerable<LogEntry> entries, string marker)
    {
        ArgumentNullException.ThrowIfNull(entries);

        foreach (var entry in entries)
        {
            // EF Core's own command text (Information, when a test turns it on) is multi-line SQL with no request value in it
            // (parameters are not logged), so it cannot carry a forged line; the marker check below still covers it.
            if (entry.Category == "Microsoft.EntityFrameworkCore.Database.Command")
            {
                Assert.DoesNotContain(marker, Text(entry), StringComparison.Ordinal);
                continue;
            }

            var line = string.Join(' ', new[] { entry.Message }.Concat(entry.State.Select(kv => kv.Value?.ToString() ?? string.Empty)));
            Assert.DoesNotContain('\r', line);
            Assert.DoesNotContain('\n', line);
            Assert.DoesNotContain(marker, Text(entry), StringComparison.Ordinal);
        }
    }
}
