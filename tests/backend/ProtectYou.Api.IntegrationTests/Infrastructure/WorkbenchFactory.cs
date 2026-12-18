using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ProtectYou.Infrastructure.Seeding;

namespace ProtectYou.Api.IntegrationTests.Infrastructure;

/// <summary>
/// The application under test, hosted in memory as <c>Development</c> (HLD-4 "Environments, binding and secrets":
/// integration tests run as Development). Tests derive variations with <c>WithWebHostBuilder</c>.
/// </summary>
/// <remarks>
/// Each factory points <c>Documents:RootPath</c> at its own folder under the temporary folder
/// (<c>protectyou-tests/&lt;guid&gt;</c>) and deletes that folder when it is disposed, so no test host creates the
/// committed default root in the user's profile (design.md LLD-4, code audit T3.01 (5); HLD-8.3). The setting is
/// added before any derived configuration, so tests that pass their own root (the <c>DocumentRootValidator</c> tests)
/// still win. Factories derived with <c>WithWebHostBuilder</c> share the folder; because a test usually disposes only
/// the derived factory, the folder is also deleted when a host built through this factory stops or fails to start.
/// <para>
/// A factory built with a <see cref="TestDatabase"/> (Task T1.08; Security "Environments" step 4, Q-01) hands its
/// checked <c>protectyou_test</c> connection to the host through its in-memory app configuration, and refuses the host
/// if the connection it resolved is not that database on a loopback host (the resolved-connection guard; the message
/// names the rule, never the value). Without one, tests supply their own unreachable dummy values and no database is
/// contacted.
/// </para>
/// </remarks>
public class WorkbenchFactory : WebApplicationFactory<Program>
{
    private readonly Lock documentsRootLock = new();
    private readonly TestDatabase? database;

    /// <summary>A factory whose tests supply their own connection values (no database).</summary>
    public WorkbenchFactory()
    {
    }

    /// <summary>A factory whose host uses the integration-test database.</summary>
    /// <param name="database">The collection's <see cref="TestDatabase"/>.</param>
    public WorkbenchFactory(TestDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        this.database = database;
    }

    /// <summary>
    /// Extra configuration applied to the host after the factory's own settings (set before the first client is created).
    /// The rate-limit and timeout tests lower the limits here, by configuration only (T3.02a).
    /// </summary>
    public Dictionary<string, string?> Settings { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// True for the tests that lower the <c>RateLimiting</c> values on purpose and so may see a 429. Every other test's
    /// client fails the test on a 429 (RATE-HEADROOM, T3.02a): the fix for a trip is a higher configured value, never
    /// removing the limiter.
    /// </summary>
    public bool LowersRateLimits { get; init; }

    /// <summary>The per-factory document root; created by the host's root validator, deleted on dispose.</summary>
    public string DocumentsRoot { get; } =
        Path.Combine(Path.GetTempPath(), "protectyou-tests", Guid.NewGuid().ToString("N"));

    /// <inheritdoc />
    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        DeleteDocumentsRoot();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// A client for the host. Unless <see cref="LowersRateLimits"/>, it carries the RATE-HEADROOM handler (T3.02a), which
    /// fails the test on a 429. Hides the framework's non-virtual method, so call it on a <c>WorkbenchFactory</c>-typed
    /// variable (every test does).
    /// </summary>
    /// <returns>The client.</returns>
    public new HttpClient CreateClient() =>
        LowersRateLimits ? base.CreateClient() : CreateDefaultClient(new RateHeadroomHandler());

    /// <inheritdoc />
    protected override IHost CreateHost(IHostBuilder builder)
    {
        IHost host;
        try
        {
            host = base.CreateHost(builder);
        }
        catch
        {
            // A refused start (another option failed after the root validator created the folder) leaves no host to stop.
            DeleteDocumentsRoot();
            throw;
        }

        host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopped.Register(DeleteDocumentsRoot);

        if (database is not null)
        {
            // The host must resolve the test database whatever else is configured on the machine (user-secrets name
            // the demo database); compared without printing the value.
            var resolved = host.Services.GetRequiredService<IConfiguration>().GetConnectionString("Workbench");
            try
            {
                TestDatabase.EnsureTestTarget(resolved ?? string.Empty);
            }
            catch
            {
                host.Dispose();
                throw;
            }
        }

        return host;
    }

    /// <summary>
    /// Empties <c>protectyou_test</c> and seeds the demo data (design.md Security step 4 "Demo data in integration
    /// tests"): the app's own <see cref="ReseedCommand"/> with its real registrations and the test <c>Demo:Password</c>.
    /// Allowed only on a factory built with a <see cref="TestDatabase"/>; the resolved-connection guard runs first. A
    /// class whose tests read demo data calls it from <c>IAsyncLifetime.InitializeAsync</c>.
    /// </summary>
    /// <returns>A task that completes when the seed is committed.</returns>
    /// <exception cref="InvalidOperationException">The factory has no <see cref="TestDatabase"/>, or the guard refuses.</exception>
    public async Task ReseedAsync()
    {
        if (database is null)
        {
            throw new InvalidOperationException("ReseedAsync needs a factory built with the TestDatabase fixture.");
        }

        // Services builds the host, whose CreateHost applies the resolved-connection guard; checked again here, without
        // printing the value.
        var services = Services;
        TestDatabase.EnsureTestTarget(services.GetRequiredService<IConfiguration>().GetConnectionString("Workbench") ?? string.Empty);

        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ReseedCommand>().RunAsync(TestContext.Current.CancellationToken);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.UseEnvironment("Development");

        // App configuration added here is applied after Program's own sources (user-secrets, environment variables),
        // so the test connection wins (Security "Environments" step 4, Q-01, T1.08 B1; not UseSetting).
        // Seed-if-empty is off in every test host and every derived factory (Security step 4b, R1-1): tests get demo data
        // only by asking for it (ReseedAsync).
        var settings = new Dictionary<string, string?>
        {
            ["Documents:RootPath"] = DocumentsRoot,
            [Program.SeedOnStartKey] = "false",
        };
        if (database is not null)
        {
            settings["ConnectionStrings:Workbench"] = database.ConnectionString;
        }

        foreach (var (key, value) in Settings)
        {
            settings[key] = value;
        }

        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(settings));
    }

    private void DeleteDocumentsRoot()
    {
        // The host-stopped callback and DisposeAsync both delete the folder; the lock keeps them from overlapping, so
        // the second call finds nothing to do (design.md "Test-folder clean-up race, ruled", T3.01g).
        lock (documentsRootLock)
        {
            TestFolders.DeleteTolerantly(DocumentsRoot);
        }
    }
}

/// <summary>
/// RATE-HEADROOM (T3.02a): fails the test on any 429 while the default <c>RateLimiting</c> values are in force, so a rate
/// limit never makes another suite flaky. The fix for a trip is a higher configured value, never removing the limiter.
/// </summary>
internal sealed class RateHeadroomHandler : DelegatingHandler
{
    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var response = await base.SendAsync(request, cancellationToken);
        if (response.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
        {
            response.Dispose();
            throw new InvalidOperationException(
                $"RATE-HEADROOM: {request.Method} {request.RequestUri?.AbsolutePath} was refused with 429 under the default RateLimiting values; raise the configured value for this test host.");
        }

        return response;
    }
}
