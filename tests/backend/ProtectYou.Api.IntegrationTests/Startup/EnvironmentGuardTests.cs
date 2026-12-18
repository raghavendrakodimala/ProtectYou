using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.EnvironmentVariables;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using ProtectYou.Api.Common;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Startup;

/// <summary>
/// Host skeleton start-up checks (Task T0.05; Security "Environments, binding and start-up checks" steps 1-3,
/// HLD-4, SEC-02, SEC-22; Other controls "Transport and headers", SAR-1-04). Needs no database: the required
/// configuration is supplied (or blanked) in memory, above user-secrets and environment variables, for hosts that
/// start, and as environment variables of a real process (<see cref="ApiProcessRunner"/>, T3.01f) for every start
/// that is refused.
/// </summary>
public sealed class EnvironmentGuardTests
{
    private const string ValidConnection = ApiProcessRunner.DummyConnection;

    // ---- Step 1: the allow-list itself -------------------------------------------------------------------

    [Theory]
    [InlineData("Development")]
    [InlineData("Demo")]
    public void Guard_allows_Development_and_Demo(string name)
    {
        var allowed = EnvironmentGuard.IsAllowed(new StubEnvironment(name), out var refusal);

        Assert.True(allowed);
        Assert.Null(refusal);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    [InlineData("Test")]
    [InlineData("DemoX")]
    public void Guard_refuses_any_other_name_with_a_clear_message(string name)
    {
        var allowed = EnvironmentGuard.IsAllowed(new StubEnvironment(name), out var refusal);

        Assert.False(allowed);
        Assert.NotNull(refusal);
        Assert.Contains($"'{name}' is not allowed", refusal, StringComparison.Ordinal);
        Assert.Contains("Development or Demo", refusal, StringComparison.Ordinal);
    }

    // ---- Step 1: the real process exits with code 1, whichever source sets the name ------------------------

    public static TheoryData<string, string?, string?, string?> RefusedProcessCases => new()
    {
        // name expected in the message, ASPNETCORE_ENVIRONMENT, DOTNET_ENVIRONMENT, --environment argument
        { "Production", "Production", null, null },
        { "Staging", null, "Staging", null },
        { "Qa", null, null, "Qa" },
        { "Production", null, null, null },
    };

    [Theory]
    [MemberData(nameof(RefusedProcessCases))]
    public async Task Process_start_is_refused_with_exit_code_1(string expectedName, string? aspnetcoreEnvironment, string? dotnetEnvironment, string? argument)
    {
        var result = await ApiProcessRunner.RunToExitAsync(new ApiProcessOptions
        {
            AspNetCoreEnvironment = aspnetcoreEnvironment,
            DotnetEnvironment = dotnetEnvironment,
            Arguments = argument is null ? [] : ["--environment", argument],
        });

        Assert.Equal(EnvironmentGuard.RefusedExitCode, result.ExitCode);
        Assert.Contains($"Start-up refused: the environment '{expectedName}' is not allowed", result.StandardError, StringComparison.Ordinal);
    }

    // ---- Step 1: WebApplicationFactory as a source ---------------------------------------------------------

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void Factory_host_is_refused_for_a_disallowed_environment(string name)
    {
        using var factory = Configured(new WorkbenchFactory(), ValidConnection, "demo").WithWebHostBuilder(b => b.UseEnvironment(name));

        // The entry point returns exit code 1 before it builds a host, so no host ever exists.
        Assert.Throws<InvalidOperationException>(() => factory.CreateClient());
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Demo")]
    public async Task Factory_host_starts_for_an_allowed_environment(string name)
    {
        using var factory = Configured(new WorkbenchFactory(), ValidConnection, "demo").WithWebHostBuilder(b => b.UseEnvironment(name));
        using var client = factory.CreateClient();

        var environment = factory.Services.GetRequiredService<IHostEnvironment>();
        Assert.Equal(name, environment.EnvironmentName);

        // The anonymous /api fallback answers 404 (since T3.05 an unmatched path is under the fallback policy, 401).
        using var response = await client.GetAsync(new Uri("/api/does-not-exist", UriKind.Relative), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // ---- Step 2: user-secrets in both environments, then environment variables ----------------------------

    [Theory]
    [InlineData("Development")]
    [InlineData("Demo")]
    public void User_secrets_are_loaded_in_both_environments_before_environment_variables(string name)
    {
        using var factory = Configured(new WorkbenchFactory(), ValidConnection, "demo").WithWebHostBuilder(b => b.UseEnvironment(name));
        _ = factory.Server;

        var providers = ((IConfigurationRoot)factory.Services.GetRequiredService<IConfiguration>()).Providers.ToList();
        var lastUserSecrets = providers.FindLastIndex(IsUserSecrets);
        var lastEnvironmentVariables = providers.FindLastIndex(p => p is EnvironmentVariablesConfigurationProvider);

        Assert.True(lastUserSecrets >= 0, $"No user-secrets configuration source in {name}.");
        Assert.True(lastEnvironmentVariables > lastUserSecrets, $"Environment variables must come after user-secrets in {name}.");
    }

    // ---- Step 3: fail fast, no built-in default -----------------------------------------------------------
    // Refused starts run the built Api as a process (T3.01f, F-1). A null or blank value is passed as an empty
    // environment variable, which comes after user-secrets, so a value stored on the machine cannot fill it.

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Missing_connection_string_stops_the_host(string? connection)
    {
        var result = await Run(connection, "demo");

        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains("ConnectionStrings:Workbench is not set", result.StandardError, StringComparison.Ordinal);
        Assert.DoesNotContain("Demo:Password", result.StandardError, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task Missing_demo_password_stops_the_host(string? password)
    {
        var result = await Run(ValidConnection, password);

        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains("Demo:Password is not set", result.StandardError, StringComparison.Ordinal);
        Assert.DoesNotContain("ConnectionStrings:Workbench", result.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Missing_connection_string_and_demo_password_are_both_reported()
    {
        var result = await Run(null, null);

        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains("ConnectionStrings:Workbench is not set", result.StandardError, StringComparison.Ordinal);
        Assert.Contains("Demo:Password is not set", result.StandardError, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ValidConnection + ";Include Error Detail=true")]
    [InlineData(ValidConnection + ";IncludeErrorDetail=true")]
    [InlineData(ValidConnection + ";include error detail=false")]
    public async Task Connection_string_with_Include_Error_Detail_stops_the_host_without_echoing_it(string connection)
    {
        var result = await Run(connection, "demo");

        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains("must be a valid connection string that does not set Include Error Detail", result.StandardError, StringComparison.Ordinal);
        Assert.DoesNotContain("not-a-real-secret", result.StandardOutput, StringComparison.Ordinal);
        Assert.DoesNotContain("not-a-real-secret", result.StandardError, StringComparison.Ordinal);
    }

    // ---- Transport: no HTTPS redirection, no HSTS (SAR-1-04) ----------------------------------------------

    [Fact]
    public async Task Plain_http_is_not_redirected_even_when_an_https_port_is_known()
    {
        using var factory = Configured(new WorkbenchFactory(), ValidConnection, "demo").WithWebHostBuilder(b => b.UseSetting("https_port", "5443"));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using var response = await client.GetAsync(new Uri("/api/does-not-exist", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Null(response.Headers.Location);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Demo")]
    public async Task Https_responses_carry_no_HSTS_header(string name)
    {
        using var factory = Configured(new WorkbenchFactory(), ValidConnection, "demo").WithWebHostBuilder(b => b.UseEnvironment(name));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://claims.example.test/") });

        using var response = await client.GetAsync(new Uri("/", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.False(response.Headers.Contains("Strict-Transport-Security"));
    }

    // ---- Helpers ------------------------------------------------------------------------------------------

    /// <summary>
    /// Supplies the two required values in memory. App configuration added by the factory is applied last,
    /// so it overrides user-secrets and environment variables on the machine (CI sets both); null blanks the key.
    /// </summary>
    private static WebApplicationFactory<Program> Configured(WorkbenchFactory factory, string? connection, string? demoPassword) =>
        factory.WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Workbench"] = connection ?? string.Empty,
                ["Demo:Password"] = demoPassword ?? string.Empty,
            })));

    private static bool IsUserSecrets(IConfigurationProvider provider) =>
        provider is JsonConfigurationProvider json
        && string.Equals(Path.GetFileName(json.Source.Path), "secrets.json", StringComparison.OrdinalIgnoreCase);

    private static Task<ApiProcessResult> Run(string? connection, string? demoPassword) =>
        ApiProcessRunner.RunToExitAsync(new ApiProcessOptions { ConnectionString = connection, DemoPassword = demoPassword });

    private sealed class StubEnvironment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;

        public string ApplicationName { get; set; } = "ProtectYou.Api";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
