using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Identity;
using ProtectYou.Domain.Identity;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.IntegrationTests.Errors;

/// <summary>
/// Fault injection, EXC-1 and EXC-2 (Task T3.02; Security "Error bodies", SEC-11; HLD-6.16 item 2; LLD-H54 H54-5, H54-7;
/// TB-05). Runs in <c>Development</c>, where <c>WebApplication.CreateBuilder</c> enables the developer exception page by
/// itself: the throwing probe's 500 must still be the app's own <c>GlobalExceptionHandler</c> body. Needs no database.
/// </summary>
public sealed class FaultInjectionTests
{
    private static readonly string[] Leaks =
    [
        "InvalidOperationException", "System.", "Exception", " at ", ".cs:line", "SELECT", "platform.", "pk_users",
        "password_hash", ProbeWorkbenchFactory.ThrowMessage,
    ];

    [Fact]
    public async Task The_throwing_probe_gets_the_fixed_500_from_the_apps_exception_handler()
    {
        await using var factory = new ProbeWorkbenchFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/probe/throw", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var raw = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var body = JsonNode.Parse(raw)!.AsObject();
        Assert.Equal(
            ["type", "title", "status", "detail", "code", "traceId"],
            body.Select(p => p.Key).ToArray());
        Assert.Equal("https://protectyou.local/problems/internal-error", (string?)body["type"]);
        Assert.Equal("Unexpected error", (string?)body["title"]);
        Assert.Equal(500, (int?)body["status"]);
        Assert.Equal("Something went wrong. Try again.", (string?)body["detail"]);
        Assert.Equal("INTERNAL_ERROR", (string?)body["code"]);
        Assert.Matches("^[0-9a-f]{32}$", (string?)body["traceId"]);
        foreach (var leak in Leaks)
        {
            Assert.DoesNotContain(leak, raw, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task EXC_1_the_throwing_probe_gives_exactly_one_Error_entry_carrying_the_body_trace_id()
    {
        await using var factory = new ProbeWorkbenchFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/probe/throw", UriKind.Relative), TestContext.Current.CancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonObject>(TestContext.Current.CancellationToken);
        await WaitForCompletion(factory, "/probe/throw");

        var traceId = (string?)body!["traceId"];
        var error = Assert.Single(factory.Logs.Entries, e => e.Level >= LogLevel.Error);
        Assert.Equal(1001, error.EventId.Id);
        Assert.Equal(LogLevel.Error, error.Level);
        Assert.Equal(traceId, error.State.Single(kv => kv.Key == "TraceId").Value);
        Assert.Equal("/probe/throw", error.State.Single(kv => kv.Key == "RouteTemplate").Value);
        Assert.IsType<InvalidOperationException>(error.Exception);
        Assert.DoesNotContain("InvalidOperationException", body.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task EXC_2_a_client_that_aborts_the_slow_probe_produces_no_Error_entry_and_no_500()
    {
        await using var factory = new ProbeWorkbenchFactory();
        using var client = factory.CreateClient();
        using var abort = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        abort.CancelAfter(TimeSpan.FromMilliseconds(300));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            client.GetAsync(new Uri("/probe/slow", UriKind.Relative), abort.Token));
        var completed = await WaitForCompletion(factory, "/probe/slow");

        Assert.NotEqual(Microsoft.AspNetCore.Http.StatusCodes.Status500InternalServerError, completed.Status);
        Assert.DoesNotContain(factory.Logs.Entries, e => e.Level >= LogLevel.Error);
        Assert.DoesNotContain(factory.Logs.Entries, e => e.EventId.Id == 1001);
    }

    /// <summary>
    /// EXC-1 addition (T3.05 blocker ruling 3 F6, 7 g): a database failure inside the SEC-10 check is never anonymous and
    /// never accepted; it reaches <c>GlobalExceptionHandler</c> as the fixed 500.
    /// </summary>
    [Fact]
    public async Task EXC_1_a_throwing_FindActorAsync_gives_500_INTERNAL_ERROR_not_401_and_not_200()
    {
        await using var probe = new ProbeWorkbenchFactory();
        await using var factory = probe.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            services.AddScoped<IUserDirectory>(_ => new FailingDirectory(wait: false))));
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/api/me", UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ValidToken(factory.Services));

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        var raw = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        await WaitForCompletion(probe, "/api/me");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("INTERNAL_ERROR", (string?)JsonNode.Parse(raw)!["code"]);
        Assert.DoesNotContain(FailingDirectory.Message, raw, StringComparison.Ordinal);
        var error = Assert.Single(probe.Logs.Entries, e => e.Level >= LogLevel.Error);
        Assert.Equal(1001, error.EventId.Id);
    }

    /// <summary>EXC-1 addition (ruling 7 g): a client abort during the SEC-10 lookup follows the client-abort path (499).</summary>
    [Fact]
    public async Task EXC_1_a_client_abort_during_the_SEC_10_lookup_follows_the_client_abort_path()
    {
        await using var probe = new ProbeWorkbenchFactory();
        await using var factory = probe.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            services.AddScoped<IUserDirectory>(_ => new FailingDirectory(wait: true))));
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/api/me", UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ValidToken(factory.Services));
        using var abort = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        abort.CancelAfter(TimeSpan.FromMilliseconds(300));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.SendAsync(request, abort.Token));
        var completed = await WaitForCompletion(probe, "/api/me");

        Assert.NotEqual(Microsoft.AspNetCore.Http.StatusCodes.Status500InternalServerError, completed.Status);
        Assert.DoesNotContain(probe.Logs.Entries, e => e.Level >= LogLevel.Error);
        var line = Assert.Single(probe.Logs.Entries, e => e.EventId.Id == 1000);
        Assert.Equal(499, line.State.Single(kv => kv.Key == "Status").Value);
    }

    [Fact]
    public void UseExceptionHandler_is_the_first_middleware_Program_adds()
    {
        var program = File.ReadAllText(Path.Combine(TestSupport.RepositoryRoot(), "src", "backend", "ProtectYou.Api", "Program.cs"));
        var afterBuild = program[program.IndexOf("builder.Build();", StringComparison.Ordinal)..];

        var firstUse = afterBuild.IndexOf("app.Use", StringComparison.Ordinal);
        Assert.Equal(afterBuild.IndexOf("app.UseExceptionHandler();", StringComparison.Ordinal), firstUse);
        Assert.True(
            afterBuild.IndexOf("app.UseRequestLocalization();", StringComparison.Ordinal)
                == afterBuild.IndexOf("app.Use", firstUse + 1, StringComparison.Ordinal),
            "UseRequestLocalization must come right after UseExceptionHandler (Security step 6).");
        Assert.DoesNotContain("UseHostFiltering", program, StringComparison.Ordinal);
        Assert.Contains("await app.RunAsync();", program, StringComparison.Ordinal);
    }

    internal static async Task<ProbeWorkbenchFactory.CompletedRequest> WaitForCompletion(ProbeWorkbenchFactory factory, string path)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        while (true)
        {
            if (factory.Completed.FirstOrDefault(c => c.Path == path) is { } done)
            {
                return done;
            }

            await factory.RequestFinished.WaitAsync(timeout.Token);
        }
    }

    private static string ValidToken(IServiceProvider services)
    {
        var user = User.Create(Guid.NewGuid(), "probe.user", "Probe User", Role.Adjuster, _ => "not-a-hash");
        return services.GetRequiredService<ITokenIssuer>().Issue(user).AccessToken;
    }

    /// <summary>A directory whose SEC-10 lookup fails, or waits on the request's abort token.</summary>
    private sealed class FailingDirectory(bool wait) : IUserDirectory
    {
        public const string Message = "Probe failure: connection to identity.users refused";

        public Task<User?> FindByUsernameAsync(string username, CancellationToken ct) => throw new NotSupportedException();

        public Task<CurrentUser?> FindUserAsync(Guid userId, CancellationToken ct) => throw new NotSupportedException();

        public async Task<Actor?> FindActorAsync(Guid userId, CancellationToken ct)
        {
            if (wait)
            {
                await Task.Delay(Timeout.Infinite, ct);
            }

            throw new InvalidOperationException(Message);
        }
    }
}
