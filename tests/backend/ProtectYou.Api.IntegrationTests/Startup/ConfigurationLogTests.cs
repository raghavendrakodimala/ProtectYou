using System.Collections.Concurrent;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Common;
using ProtectYou.Infrastructure.Configuration;

namespace ProtectYou.Api.IntegrationTests.Startup;

/// <summary>
/// <c>ConfigurationLog.BusinessDefaultsLoaded</c> (event 8000; Task T3.01f part C; HLD-6.16 item 3, LLD-H54 H54-5,
/// QH54-03; RT-5): the snapshot load is logged exactly once per host, at <c>Information</c>, with counts only and never a
/// configured code, path or configuration value. Needs no database and binds no port; the host is the in-memory test
/// server with the factory's temp document root.
/// </summary>
public sealed class ConfigurationLogTests
{
    private const int BusinessDefaultsLoaded = 8000;
    private const string Secret = "not-a-real-secret";

    [Fact]
    public async Task Business_defaults_loaded_is_logged_exactly_once_with_counts_only()
    {
        var logs = new CapturingLoggerProvider();
        await using var root = new WorkbenchFactory();
        await using var factory = root.WithWebHostBuilder(b =>
        {
            b.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Workbench"] = "Host=127.0.0.1;Port=1;Database=protectyou_test;Username=protectyou;Password=" + Secret,
                ["Demo:Password"] = Secret,
            }));
            b.ConfigureTestServices(services => services.AddLogging(logging => logging.AddProvider(logs)));
        });
        using var client = factory.CreateClient();

        // The provider is a singleton: resolving it again, and serving a request, never loads (or logs) a second snapshot.
        var snapshot = factory.Services.GetRequiredService<IBusinessDefaults>().Current;
        Assert.Same(snapshot, factory.Services.GetRequiredService<IBusinessDefaults>().Current);
        using var response = await client.GetAsync(new Uri("/", UriKind.Relative), TestContext.Current.CancellationToken);

        var entry = Assert.Single(logs.Entries, e => e.EventId.Id == BusinessDefaultsLoaded);
        Assert.Equal("BusinessDefaultsLoaded", entry.EventId.Name);
        Assert.Equal(typeof(BusinessDefaultsProvider).FullName, entry.Category);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Null(entry.Exception);

        // Counts only: every structured value is an integer count matching the snapshot.
        var values = entry.State.Where(p => p.Key != "{OriginalFormat}").ToDictionary(p => p.Key, p => p.Value);
        Assert.Equal(
            new Dictionary<string, object?>
            {
                ["CurrencyCount"] = 5,
                ["MarketCount"] = snapshot.Markets.Count,
                ["DeclineReasonCount"] = snapshot.DeclineReasons.Count,
                ["DocumentTypeCount"] = snapshot.DocumentTypes.Count,
                ["FileKindCount"] = snapshot.AllowedFileKinds.Count,
                ["NotificationTriggerCount"] = snapshot.NotificationTriggers.Count,
            },
            values);
        Assert.All(values.Values, v => Assert.IsType<int>(v));
        Assert.Equal(
            $"Business defaults loaded: 5 currencies, {snapshot.Markets.Count} markets, {snapshot.DeclineReasons.Count} decline reasons, "
                + $"{snapshot.DocumentTypes.Count} document types, {snapshot.AllowedFileKinds.Count} file kinds, "
                + $"{snapshot.NotificationTriggers.Count} notification triggers",
            entry.Message);

        // No configured code, path or configuration value in the text.
        string[] configured =
        [
            "GBP", "EUR", "INR", "AUD", "USD",
            .. snapshot.Markets.Keys.Select(k => k.Value),
            .. snapshot.DeclineReasons.Select(r => r.Code),
            .. snapshot.DocumentTypes,
            .. snapshot.AllowedFileKinds,
            .. snapshot.NotificationTriggers,
            root.DocumentsRoot,
            Secret,
        ];
        Assert.All(configured, value => Assert.DoesNotContain(value, entry.Message, StringComparison.Ordinal));
    }

    /// <summary>Records every log entry of the host (a fake provider; no console output is parsed).</summary>
    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        private readonly ConcurrentQueue<LogEntry> entries = new();

        public IReadOnlyList<LogEntry> Entries => [.. entries];

        public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, entries);

        public void Dispose()
        {
        }

        private sealed class CapturingLogger(string category, ConcurrentQueue<LogEntry> entries) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                ArgumentNullException.ThrowIfNull(formatter);
                var values = state as IReadOnlyList<KeyValuePair<string, object?>> ?? [];
                entries.Enqueue(new LogEntry(category, logLevel, eventId, formatter(state, exception), [.. values], exception));
            }
        }
    }

    private sealed record LogEntry(
        string Category,
        LogLevel Level,
        EventId EventId,
        string Message,
        IReadOnlyList<KeyValuePair<string, object?>> State,
        Exception? Exception);
}
