using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Startup;

/// <summary>
/// Host-header filtering (Task T0.06; Security "Environments, binding and start-up checks" step 5, HLD-4, SEC-01,
/// ADR-0013). <c>AllowedHosts</c> = <c>localhost;127.0.0.1;[::1]</c>: any other <c>Host</c> gets 400, which blocks
/// DNS rebinding. Early form of AUTH-HOST; the named set is re-asserted in T8.03. Needs no database.
/// </summary>
public sealed class HostFilteringTests
{
    private const string ValidConnection = ApiProcessRunner.DummyConnection;

    public static TheoryData<string, string> RefusedHosts => new()
    {
        { "Development", "evil.example" },
        { "Demo", "evil.example" },
        { "Development", "evil.example:5080" },
        { "Development", "localhost.evil.example" },
        { "Development", "0.0.0.0:5080" },
        { "Development", "192.168.1.10:5080" },
    };

    public static TheoryData<string, string> AllowedHosts => new()
    {
        { "Development", "localhost" },
        { "Demo", "localhost" },
        { "Development", "localhost:5080" },
        { "Development", "127.0.0.1:5080" },
        { "Development", "[::1]:5080" },
        { "Demo", "[::1]" },
    };

    [Theory]
    [MemberData(nameof(RefusedHosts))]
    public async Task Request_with_a_host_outside_AllowedHosts_gets_400(string environment, string host)
    {
        using var response = await SendWithHost(environment, host);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [MemberData(nameof(AllowedHosts))]
    public async Task Request_with_a_loopback_host_passes_the_filter(string environment, string host)
    {
        using var response = await SendWithHost(environment, host);

        // A request that passes host filtering reaches the anonymous /api fallback and gets 404 (since T3.05 an unmatched
        // path outside /api is under the fallback authorization policy).
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public void AllowedHosts_is_the_loopback_set_in_appsettings()
    {
        using var factory = Configured(environment: "Development");
        _ = factory.Server;

        var configuration = (IConfiguration)factory.Services.GetService(typeof(IConfiguration))!;

        Assert.Equal("localhost;127.0.0.1;[::1]", configuration["AllowedHosts"]);
        Assert.Equal("http://localhost:5080", configuration["Kestrel:Endpoints:Http:Url"]);
    }

    private static async Task<HttpResponseMessage> SendWithHost(string environment, string host)
    {
        using var factory = Configured(environment);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/api/does-not-exist", UriKind.Relative));
        request.Headers.Host = host;

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    /// <summary>Supplies the two required start-up values in memory, above user-secrets and environment variables.</summary>
    private static WebApplicationFactory<Program> Configured(string environment) =>
        new WorkbenchFactory().WithWebHostBuilder(b => b
            .UseEnvironment(environment)
            .ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Workbench"] = ValidConnection,
                    ["Demo:Password"] = "demo",
                })));
}
