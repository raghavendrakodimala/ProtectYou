using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProtectYou.Api.IntegrationTests.Identity;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Identity;
using ProtectYou.Domain.Identity;
using ProtectYou.Domain.SharedKernel;
using static ProtectYou.Api.IntegrationTests.Infrastructure.CapturingLoggerProvider;

namespace ProtectYou.Api.IntegrationTests.Privacy;

/// <summary>
/// The log-capture test (Task T8.06; design.md Security "Logging", HLD-6.11, SEC-12; LOG-2 of HLD-6.16 item 3, S54-02,
/// S54-03, S54-04, S54-10; T3.05 rulings 7 g and R2-1). The first group runs the walkthrough with EF command logging
/// raised to <c>Information</c> and needs the command endpoints E21 to E40 (start-ahead rule). The probe groups need no
/// database.
/// </summary>
public sealed class LogCaptureTests
{
    private const string EfCommandCategory = "Microsoft.EntityFrameworkCore.Database.Command";
    private const string Forged = "InjectedForgedLine";

    private static readonly string[] LineBreakVariants = ["%0D%0A", "%0A", "%0D"];

    /// <summary>The walkthrough under capture (database, command endpoints).</summary>
    [Collection(TestDatabase.Collection)]
    public sealed class Walkthrough(TestDatabase database) : IAsyncLifetime
    {
        private readonly IdentityWorkbenchFactory factory = CreateFactory(database);

        private static IdentityWorkbenchFactory CreateFactory(TestDatabase database)
        {
            var created = new IdentityWorkbenchFactory(database);
            created.Settings["Logging:LogLevel:" + EfCommandCategory] = "Information";
            return created;
        }

        public async ValueTask InitializeAsync() => await factory.ReseedAsync();

        public async ValueTask DisposeAsync() => await factory.DisposeAsync();

        [Fact]
        public async Task The_walkthrough_logs_no_personal_value_token_demo_bearer_file_name_or_free_text_with_EF_command_logging_on()
        {
            var ct = TestContext.Current.CancellationToken;
            using var client = factory.CreateClient();
            await WorkbenchApiSession.SignInAsync(client, "adjuster.a", factory.DemoPassword, ct);
            var token = client.DefaultRequestHeaders.Authorization!.Parameter!;
            var personal = await PrivacyScan.SeededPersonalValuesAsync(database);
            var walkthrough = await CommandWalkthrough.StartAsync(client, ct);

            await walkthrough.RunAsync();
            await walkthrough.ReplayAsync();
            await WaitForRequestLinesAsync(factory.Logs, minimum: 20);

            var entries = factory.Logs.Entries.ToArray();
            Assert.Contains(entries, e => e.Category == EfCommandCategory && e.Level == LogLevel.Information);
            Assert.Contains(entries, e => e.EventId.Id == 1000);
            var forbidden = personal.Concat(walkthrough.SentText).Concat([token, factory.DemoPassword, "Bearer "]);
            PrivacyScan.AssertNone(entries, forbidden);
        }

        [Fact]
        public async Task Two_failed_sign_ins_log_neither_the_submitted_user_name_nor_a_forged_line()
        {
            var ct = TestContext.Current.CancellationToken;
            using var client = factory.CreateClient();
            var demoAsName = factory.DemoPassword;
            var forgedName = "mallory\r\n" + Forged + " Information: fake entry";

            using var first = await IdentityWorkbenchFactory.SignInAsync(client, demoAsName, "wrong-" + Guid.NewGuid().ToString("N"));
            using var second = await IdentityWorkbenchFactory.SignInAsync(client, forgedName, "wrong-" + Guid.NewGuid().ToString("N"));
            await WaitForRequestLinesAsync(factory.Logs, minimum: 2);

            Assert.Equal(HttpStatusCode.Unauthorized, first.StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, second.StatusCode);
            var entries = factory.Logs.Entries.ToArray();
            Assert.Equal(2, entries.Count(e => e.EventId.Id == 7001));
            PrivacyScan.AssertNone(entries, [demoAsName, "mallory", "Bearer "]);
            PrivacyScan.AssertNoForgedLine(entries, Forged);
            _ = ct;
        }

        [Fact]
        public async Task The_stored_staff_user_name_appears_only_in_event_7000()
        {
            var ct = TestContext.Current.CancellationToken;
            var (user, password) = await factory.CreateUserAsync();
            using var client = factory.CreateClient();
            await WorkbenchApiSession.SignInAsync(client, user.Username, password, ct);
            using var me = await client.GetAsync(new Uri("/api/me", UriKind.Relative), ct);
            Assert.Equal(HttpStatusCode.OK, me.StatusCode);
            await WaitForRequestLinesAsync(factory.Logs, minimum: 2);

            var withName = factory.Logs.Entries.Where(e => PrivacyScan.Text(e).Contains(user.Username, StringComparison.Ordinal)).ToArray();
            Assert.NotEmpty(withName);
            Assert.All(withName, e => Assert.Equal(7000, e.EventId.Id));
        }
    }

    /// <summary>The probe-based LOG-2 paths: no database.</summary>
    public sealed class Probes
    {
        private static readonly Uri Slow = new("/probe/slow", UriKind.Relative);

        [Fact]
        public async Task The_429_path_logs_no_sensitive_value()
        {
            await using var factory = new ProbeWorkbenchFactory { LowersRateLimits = true, SlowProbeDelay = TimeSpan.Zero };
            factory.Settings["RateLimiting:Reads:TokenLimit"] = "1";
            factory.Settings["RateLimiting:Reads:TokensPerPeriod"] = "1";
            factory.Settings["RateLimiting:Reads:ReplenishmentPeriodSeconds"] = "3600";
            using var client = factory.CreateClient();
            var secrets = Secrets();
            var user = Guid.NewGuid();

            var first = await Send(factory, client, Slow, secrets, user);
            var second = await Send(factory, client, Slow, secrets, user);

            Assert.Equal(HttpStatusCode.OK, first.Status);
            Assert.Equal(HttpStatusCode.TooManyRequests, second.Status);
            Assert.Contains(factory.Logs.Entries, e => e.EventId.Id is 1002 or 1005);
            PrivacyScan.AssertNone(factory.Logs.Entries, secrets.Forbidden);
        }

        [Fact]
        public async Task The_timeout_path_logs_no_sensitive_value()
        {
            await using var factory = new ProbeWorkbenchFactory { LowersRateLimits = true };
            factory.Settings["RequestTimeouts:DefaultSeconds"] = "1";
            using var client = factory.CreateClient();
            var secrets = Secrets();

            var answer = await Send(factory, client, Slow, secrets, null);

            Assert.Equal(HttpStatusCode.GatewayTimeout, answer.Status);
            Assert.Contains(factory.Logs.Entries, e => e.EventId.Id == 1003);
            PrivacyScan.AssertNone(factory.Logs.Entries, secrets.Forbidden);
        }

        [Fact]
        public async Task The_500_path_logs_no_sensitive_value()
        {
            await using var factory = new ProbeWorkbenchFactory();
            using var client = factory.CreateClient();
            var secrets = Secrets();

            var answer = await Send(factory, client, new Uri("/probe/throw", UriKind.Relative), secrets, null);

            Assert.Equal(HttpStatusCode.InternalServerError, answer.Status);
            Assert.Contains(factory.Logs.Entries, e => e.EventId.Id == 1001);
            PrivacyScan.AssertNone(factory.Logs.Entries, secrets.Forbidden);
        }

        [Fact]
        public async Task The_client_abort_path_logs_no_sensitive_value()
        {
            await using var factory = new ProbeWorkbenchFactory();
            using var client = factory.CreateClient();
            var secrets = Secrets();
            using var request = secrets.Request(Slow, null);
            using var abort = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            abort.CancelAfter(TimeSpan.FromMilliseconds(300));

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.SendAsync(request, abort.Token));
            await WaitForCompleted(factory);

            PrivacyScan.AssertNone(factory.Logs.Entries, secrets.Forbidden);
        }

        [Fact]
        public async Task A_throwing_FindActorAsync_logs_no_personal_value_or_token()
        {
            await using var probe = new ProbeWorkbenchFactory();
            await using var factory = probe.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
                services.AddScoped<IUserDirectory>(_ => new ThrowingDirectory())));
            using var client = factory.CreateClient();
            var user = User.Create(Guid.NewGuid(), "probe.person", "Probe Person", Role.Adjuster, _ => "not-a-hash");
            var token = factory.Services.GetRequiredService<ITokenIssuer>().Issue(user).AccessToken;
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/api/me", UriKind.Relative));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

            using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
            await WaitForCompleted(probe);

            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
            PrivacyScan.AssertNone(probe.Logs.Entries, [token, "Bearer ", "Probe Person", "demo"]);
        }

        /// <summary>S54-03, S54-04, S54-10: a CR/LF in a path segment, a query value or a header adds no log line (three variants each).</summary>
        [Fact]
        public async Task CR_LF_probes_in_path_query_and_header_add_no_log_line_in_all_three_variants()
        {
            await using var factory = new ProbeWorkbenchFactory();
            using var client = factory.CreateClient();
            var ct = TestContext.Current.CancellationToken;

            var pathControl = await Lines(factory, client, new Uri("/api/zz-control", UriKind.Relative), null);
            var queryControl = await Lines(factory, client, new Uri("/probe/record?q=control", UriKind.Relative), null);
            var headerControl = await Lines(factory, client, new Uri("/probe/record", UriKind.Relative), "control");
            foreach (var variant in LineBreakVariants)
            {
                var path = await Lines(factory, client, new Uri($"/api/zz{variant}{Forged}", UriKind.Relative), null);
                Assert.Equal(pathControl.Count, path.Count);
                PrivacyScan.AssertNoForgedLine(path, Forged);

                var query = await Lines(factory, client, new Uri($"/probe/record?q=a{variant}{Forged}", UriKind.Relative), null);
                Assert.Equal(queryControl.Count, query.Count);
                PrivacyScan.AssertNoForgedLine(query, Forged);

                // The header probe sends whatever the client and server accept (S54-10).
                var raw = Uri.UnescapeDataString(variant);
                try
                {
                    var header = await Lines(factory, client, new Uri("/probe/record", UriKind.Relative), "a" + raw + Forged);
                    Assert.Equal(headerControl.Count, header.Count);
                    PrivacyScan.AssertNoForgedLine(header, Forged);
                }
                catch (Exception ex) when (ex is FormatException or HttpRequestException)
                {
                    // Refused before it reached the application: nothing was logged by it either.
                }
            }

            _ = ct;
        }

        private static ProbeSecrets Secrets() => new();

        private static async Task<(HttpStatusCode Status, IReadOnlyList<LogEntry> New)> Send(
            ProbeWorkbenchFactory factory, HttpClient client, Uri uri, ProbeSecrets secrets, Guid? user)
        {
            var before = factory.Logs.Entries.Count;
            using var request = secrets.Request(uri, user);
            using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
            await factory.RequestFinished.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            return (response.StatusCode, [.. factory.Logs.Entries.Skip(before)]);
        }

        private static async Task<IReadOnlyList<LogEntry>> Lines(ProbeWorkbenchFactory factory, HttpClient client, Uri uri, string? headerValue)
        {
            var before = factory.Logs.Entries.Count;
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            if (headerValue is not null)
            {
                request.Headers.TryAddWithoutValidation("X-Probe-Value", headerValue);
            }

            using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
            await factory.RequestFinished.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            return [.. factory.Logs.Entries.Skip(before)];
        }

        private static async Task WaitForCompleted(ProbeWorkbenchFactory factory) =>
            await factory.RequestFinished.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        /// <summary>Marker values sent with every probe request; none may reach a log line.</summary>
        private sealed class ProbeSecrets
        {
            private readonly string token = "tok-" + Guid.NewGuid().ToString("N");
            private readonly string personal = "Jane-Personal-" + Guid.NewGuid().ToString("N");

            public IReadOnlyList<string> Forbidden => [token, personal, "Bearer ", "demo"];

            public HttpRequestMessage Request(Uri uri, Guid? user)
            {
                var request = new HttpRequestMessage(HttpMethod.Get, new Uri(uri + (uri.OriginalString.Contains('?', StringComparison.Ordinal) ? "&" : "?") + "claimant=" + personal, UriKind.Relative));
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                request.Headers.TryAddWithoutValidation("Idempotency-Key", personal);
                if (user is { } id)
                {
                    request.Headers.Add(ProbeWorkbenchFactory.ProbeUserHeader, id.ToString("D"));
                }

                return request;
            }
        }

        private sealed class ThrowingDirectory : IUserDirectory
        {
            public Task<User?> FindByUsernameAsync(string username, CancellationToken ct) => throw new NotSupportedException();

            public Task<CurrentUser?> FindUserAsync(Guid userId, CancellationToken ct) => throw new NotSupportedException();

            public Task<Actor?> FindActorAsync(Guid userId, CancellationToken ct) =>
                throw new InvalidOperationException("Probe failure: identity lookup refused");
        }
    }

    private static async Task WaitForRequestLinesAsync(CapturingLoggerProvider logs, int minimum)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (logs.Entries.Count(e => e.EventId.Id == 1000) < minimum && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
    }
}
