using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Auth;

/// <summary>
/// AUTH-HOST (Task T8.03; design.md "Required authorization tests", SEC-01, LD-30 D2): <c>Host: evil.example</c> on any
/// endpoint gets 400 from the framework's host filter. Status only (LD-30 D2), no
/// <c>ProblemDetails</c>. Needs no database: the filter answers before routing.
/// </summary>
public sealed class AuthHostTests
{
    public static TheoryData<string, string> Requests => new()
    {
        { "POST", "/api/auth/sign-in" },
        { "GET", "/api/me" },
        { "GET", "/api/claims/UK-MOT-000123" },
        { "POST", "/api/claims/UK-MOT-000123/notes" },
        { "GET", "/api/does-not-exist" },
    };

    [Theory]
    [MemberData(nameof(Requests))]
    public async Task A_foreign_host_gets_400_without_ProblemDetails(string method, string path)
    {
        await using var factory = new WorkbenchFactory().WithWebHostBuilder(b => b
            .UseEnvironment("Development")
            .ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Workbench"] = ApiProcessRunner.DummyConnection,
                    ["Demo:Password"] = "demo",
                })));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var request = new HttpRequestMessage(new HttpMethod(method), new Uri(path, UriKind.Relative));
        request.Headers.Host = "evil.example";

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotEqual("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }
}
