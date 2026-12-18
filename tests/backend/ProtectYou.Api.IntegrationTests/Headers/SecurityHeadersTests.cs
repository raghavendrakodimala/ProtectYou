using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using ProtectYou.Api.Common;
using ProtectYou.Api.IntegrationTests.Errors;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Headers;

/// <summary>
/// Response headers and the middleware order (Task T3.03; Security step 6 and "Transport and headers"; LD-20; HLD-6.11;
/// HLD-6.16 "Middleware order after H54"; NFR-04, SEC-04, SEC-07; OQ-T3.02-1 condition 4, QU-01). API responses,
/// success and error alike, carry <c>nosniff</c>, <c>no-referrer</c>, <c>no-store</c>, COOP and the API JSON CSP; an HTML
/// response carries the LD-20 policy; the OpenAPI document is mapped in <c>Development</c> only. Needs no database.
/// </summary>
public sealed class SecurityHeadersTests
{
    [Fact]
    public async Task A_JSON_API_response_carries_the_security_headers()
    {
        await using var factory = new ProbeWorkbenchFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/probe/record", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertApiHeaders(response);
    }

    [Theory]
    [InlineData("/api/does-not-exist", HttpStatusCode.NotFound)]
    [InlineData("/probe/throw", HttpStatusCode.InternalServerError)]
    public async Task A_ProblemDetails_response_carries_the_security_headers(string path, HttpStatusCode status)
    {
        await using var factory = new ProbeWorkbenchFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        AssertApiHeaders(response);
    }

    /// <summary>
    /// OQ-T3.02-1 condition 4 (QU-01): the 413 that <c>RequestTooLargeWriter</c> writes for the empty 413 of body binding
    /// carries the security headers. On Kestrel (the in-memory server enforces no body limit), through the factory's
    /// client, which sends <c>Expect: 100-continue</c> (code audit T3.02b). The request line records the 413.
    /// </summary>
    [Fact]
    public async Task The_413_REQUEST_TOO_LARGE_carries_the_security_headers()
    {
        await using var factory = new ProbeWorkbenchFactory().OnKestrel();
        using var client = factory.CreateClient();
        using var content = new StringContent(
            $$"""{"followUpDate":"2026-12-20","padding":"{{new string('x', 1_536 * 1024)}}"}""", Encoding.UTF8, "application/json");

        using var response = await client.PostAsync(new Uri("/probe/json", UriKind.Relative), content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!.AsObject();
        Assert.Equal("REQUEST_TOO_LARGE", (string?)body["code"]);
        AssertApiHeaders(response);
        await FaultInjectionTests.WaitForCompletion(factory, "/probe/json");
        var line = Assert.Single(factory.Logs.Entries, e => e.EventId.Id == 1000);
        Assert.Equal(413, line.State.Single(kv => kv.Key == "Status").Value);
    }

    [Fact]
    public async Task An_HTML_response_carries_the_LD_20_policy_and_a_JSON_response_the_API_policy()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        await using var app = builder.Build();
        app.UseMiddleware<SecurityHeadersMiddleware>();
        app.UseMiddleware<NoStoreHeaderMiddleware>();
        app.MapGet("/index.html", () => Results.Content("<!doctype html><title>t</title>", "text/html; charset=utf-8"));
        app.MapGet("/data", () => Results.Json(new { value = 1 }));
        await app.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.GetTestClient();

        using var html = await client.GetAsync(new Uri("/index.html", UriKind.Relative), TestContext.Current.CancellationToken);
        using var json = await client.GetAsync(new Uri("/data", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(
            "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; font-src 'self'; img-src 'self' data:; "
                + "connect-src 'self'; object-src 'none'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'",
            Single(html, "Content-Security-Policy"));
        Assert.Equal("no-store", Single(html, "Cache-Control"));
        Assert.Equal("same-origin", Single(html, "Cross-Origin-Opener-Policy"));
        AssertApiHeaders(json);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task The_OpenAPI_document_is_served_in_Development_with_the_headers()
    {
        await using var factory = new ProbeWorkbenchFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", Single(response, "Cache-Control"));
        Assert.Equal("nosniff", Single(response, "X-Content-Type-Options"));
    }

    [Fact]
    public async Task The_OpenAPI_document_is_not_mapped_in_Demo()
    {
        await using var probe = new ProbeWorkbenchFactory();
        await using var factory = probe.WithWebHostBuilder(builder => builder.UseEnvironment("Demo"));
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken);

        // Not mapped, so no anonymous endpoint answers it: since T3.05 the fallback authorization policy gives 401 (a
        // mapped document would be anonymous and 200).
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("no-store", Single(response, "Cache-Control"));
    }

    /// <summary>Security step 6 as amended by HLD-6.16: the order of the middlewares Program adds.</summary>
    [Fact]
    public void Program_adds_the_middlewares_in_the_step_6_order()
    {
        var program = File.ReadAllText(Path.Combine(TestSupport.RepositoryRoot(), "src", "backend", "ProtectYou.Api", "Program.cs"));
        var afterBuild = program[program.IndexOf("builder.Build();", StringComparison.Ordinal)..];
        string[] expected =
        [
            "app.UseExceptionHandler();",
            "app.UseRequestLocalization();",
            "app.UseStatusCodePages(RequestTooLargeWriter.WriteAsync);",
            "app.UseMiddleware<SecurityHeadersMiddleware>();",
            "app.UseMiddleware<NoStoreHeaderMiddleware>();",
            "app.UseMiddleware<RequestLogMiddleware>();",
        ];

        var uses = new List<string>();
        for (var at = afterBuild.IndexOf("app.Use", StringComparison.Ordinal); at >= 0; at = afterBuild.IndexOf("app.Use", at + 1, StringComparison.Ordinal))
        {
            uses.Add(afterBuild[at..(afterBuild.IndexOf(';', at) + 1)]);
        }

        Assert.Equal(expected, uses.Take(expected.Length).ToArray());
        Assert.DoesNotContain("UseHttpLogging", program, StringComparison.Ordinal);
        Assert.DoesNotContain("UseHsts", program, StringComparison.Ordinal);
        Assert.DoesNotContain("UseHttpsRedirection", program, StringComparison.Ordinal);
    }

    private static void AssertApiHeaders(HttpResponseMessage response)
    {
        Assert.Equal("nosniff", Single(response, "X-Content-Type-Options"));
        Assert.Equal("no-referrer", Single(response, "Referrer-Policy"));
        Assert.Equal("no-store", Single(response, "Cache-Control"));
        Assert.Equal("same-origin", Single(response, "Cross-Origin-Opener-Policy"));
        Assert.Equal("default-src 'none'; frame-ancestors 'none'", Single(response, "Content-Security-Policy"));
    }

    private static string Single(HttpResponseMessage response, string name)
    {
        var values = response.Headers.TryGetValues(name, out var found)
            ? found
            : response.Content.Headers.TryGetValues(name, out var content) ? content : [];
        return string.Join(", ", values);
    }
}
