using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProtectYou.Api.Common;
using ProtectYou.Api.IntegrationTests.Errors;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Logging;

/// <summary>
/// LOG-3 and the request line it correlates (Task T3.03; Security "Logging", SEC-12; HLD-6.16 item 3; LLD-H54 H54-5,
/// H54-7). Every log line of a request carries, in its scope, the <c>TraceId</c> that the request's
/// <c>ProblemDetails</c> returns (the <c>/api</c> fallback's 404 and the throwing probe's 500); the
/// <c>RequestCompleted</c> line (1000) has method, route template, status, duration and user id only, at
/// <c>Information</c>, <c>Debug</c> for a 429, and 499 for a client abort. Needs no database.
/// </summary>
public sealed class TraceCorrelationTests
{
    private static readonly string[] RequestLineFields = ["Method", "RouteTemplate", "Status", "DurationMs", "UserId", "{OriginalFormat}"];

    [Theory]
    [InlineData("/api/does-not-exist", 404, null)]
    [InlineData("/probe/throw", 500, 1001)]
    public async Task LOG_3_every_line_of_a_request_carries_the_ProblemDetails_trace_id(string path, int status, int? alsoLogged)
    {
        await using var probe = new ProbeWorkbenchFactory();
        var scopes = new ScopeCapturingLoggerProvider();
        await using var factory = probe.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<ILoggerProvider>(scopes)));
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonObject>(TestContext.Current.CancellationToken);
        await FaultInjectionTests.WaitForCompletion(probe, path);

        Assert.Equal(status, (int)response.StatusCode);
        var traceId = (string?)body!["traceId"];
        Assert.Matches("^[0-9a-f]{32}$", traceId);
        var lines = scopes.Entries.Where(e => Equals(e.Scope.GetValueOrDefault("RequestPath"), path)).ToList();
        Assert.Contains(lines, e => e.EventId == 1000);
        if (alsoLogged is { } id)
        {
            Assert.Contains(lines, e => e.EventId == id);
        }

        Assert.All(lines, e => Assert.Equal(traceId, e.Scope.GetValueOrDefault("TraceId")?.ToString()));
    }

    [Fact]
    public async Task The_request_line_has_method_route_template_status_duration_and_user_id_only()
    {
        await using var factory = new ProbeWorkbenchFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/api/does-not-exist?q=secret", UriKind.Relative), TestContext.Current.CancellationToken);
        await FaultInjectionTests.WaitForCompletion(factory, "/api/does-not-exist");

        var line = Assert.Single(factory.Logs.Entries, e => e.EventId.Id == 1000);
        Assert.Equal(LogLevel.Information, line.Level);
        Assert.Equal(typeof(RequestLogMiddleware).FullName, line.Category);
        Assert.Equal(RequestLineFields, line.State.Select(kv => kv.Key).ToArray());
        var state = line.State.ToDictionary(kv => kv.Key, kv => kv.Value);
        Assert.Equal("GET", state["Method"]);
        Assert.Equal(ApiFallback.Pattern, state["RouteTemplate"]);
        Assert.Equal(404, state["Status"]);
        Assert.IsType<long>(state["DurationMs"]);
        Assert.True((long)state["DurationMs"]! >= 0);
        Assert.Equal(RequestLogMiddleware.Anonymous, state["UserId"]);
        Assert.DoesNotContain("does-not-exist", line.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", line.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_client_abort_before_the_response_is_logged_as_499()
    {
        await using var factory = new ProbeWorkbenchFactory();
        using var client = factory.CreateClient();
        using var abort = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        abort.CancelAfter(TimeSpan.FromMilliseconds(300));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            client.GetAsync(new Uri("/probe/slow", UriKind.Relative), abort.Token));
        await FaultInjectionTests.WaitForCompletion(factory, "/probe/slow");

        var line = Assert.Single(factory.Logs.Entries, e => e.EventId.Id == 1000);
        Assert.Equal(RequestLogMiddleware.ClientClosedRequest, line.State.Single(kv => kv.Key == "Status").Value);
        Assert.Equal(LogLevel.Information, line.Level);
    }

    [Theory]
    [InlineData(429, LogLevel.Debug)]
    [InlineData(200, LogLevel.Information)]
    [InlineData(404, LogLevel.Information)]
    [InlineData(499, LogLevel.Information)]
    [InlineData(500, LogLevel.Information)]
    [InlineData(504, LogLevel.Information)]
    public void The_request_line_level_is_Debug_for_429_and_Information_otherwise(int status, LogLevel level)
    {
        Assert.Equal(level, RequestLogMiddleware.LevelFor(status));
    }

    [Theory]
    [InlineData("GET", "GET")]
    [InlineData("post", "POST")]
    [InlineData("DELETE", "DELETE")]
    [InlineData("FOO\r\nBAR", RequestLogMiddleware.OtherMethod)]
    [InlineData("PROPFIND", RequestLogMiddleware.OtherMethod)]
    public void The_logged_method_comes_from_a_closed_set(string method, string logged)
    {
        Assert.Equal(logged, RequestLogMiddleware.MethodOf(method));
    }

    /// <summary>A logger provider that records each entry's event id and its scope values (activity and hosting scopes).</summary>
    private sealed class ScopeCapturingLoggerProvider : ILoggerProvider, ISupportExternalScope
    {
        private IExternalScopeProvider? scopeProvider;

        public ConcurrentQueue<ScopedEntry> Entries { get; } = new();

        public ILogger CreateLogger(string categoryName) => new ScopedLogger(this);

        public void SetScopeProvider(IExternalScopeProvider scopeProvider) => this.scopeProvider = scopeProvider;

        public void Dispose()
        {
        }

        private sealed class ScopedLogger(ScopeCapturingLoggerProvider provider) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => provider.scopeProvider?.Push(state);

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                var scope = new Dictionary<string, object?>(StringComparer.Ordinal);
                provider.scopeProvider?.ForEachScope(
                    static (value, values) =>
                    {
                        if (value is IEnumerable<KeyValuePair<string, object?>> pairs)
                        {
                            foreach (var (key, item) in pairs)
                            {
                                values[key] = item;
                            }
                        }
                    },
                    scope);
                provider.Entries.Enqueue(new ScopedEntry(eventId.Id, scope));
            }
        }
    }

    private sealed record ScopedEntry(int EventId, Dictionary<string, object?> Scope);
}
