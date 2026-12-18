using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProtectYou.Api.Common;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Api.IntegrationTests.Unit;
using ProtectYou.Api.IntegrationTests.Unit.Text;

namespace ProtectYou.Api.IntegrationTests.Errors;

/// <summary>
/// Request-size limit (Task T3.02; Security "Input limits", TA-15; status-code rules, SAR-2-05; LLD-H54 H54-5, R8-9).
/// The in-memory test server enforces no <c>MaxRequestBodySize</c>, so the end-to-end cases run the host on Kestrel
/// (<see cref="ProbeWorkbenchFactory.OnKestrel"/>, a free loopback port). Needs no database.
/// </summary>
public sealed class RequestSizeTests
{
    /// <summary>
    /// Minimal-API body binding answers Kestrel's 413 itself with an empty body; <c>RequestTooLargeWriter</c> writes the
    /// <c>ProblemDetails</c> and the single 1006 entry (T3.02b; LLD-2.11 "Empty 413 from body binding", OQ-T3.02-1).
    /// </summary>
    [Fact]
    public async Task A_1_5_MB_body_to_the_JSON_probe_gets_413_REQUEST_TOO_LARGE()
    {
        await using var factory = new ProbeWorkbenchFactory().OnKestrel();
        using var client = factory.CreateClient();
        using var content = Body(1_536 * 1024);

        using var response = await client.PostAsync(new Uri("/probe/json", UriKind.Relative), content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var raw = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var body = JsonNode.Parse(raw)!.AsObject();
        AssertRequestTooLarge(body);
        Assert.Matches("^[0-9a-f]{32}$", (string?)body["traceId"]);
        Assert.DoesNotContain("Request body too large", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("BadHttpRequest", raw, StringComparison.Ordinal);
        var entry = Assert.Single(factory.Logs.Entries, e => e.EventId.Id == 1006);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal("/probe/json", entry.State.Single(kv => kv.Key == "RouteTemplate").Value);
    }

    [Fact]
    public async Task An_empty_response_other_than_413_stays_empty()
    {
        await using var factory = new ProbeWorkbenchFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/probe/empty-404", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Null(response.Content.Headers.ContentType);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
        Assert.DoesNotContain(factory.Logs.Entries, e => e.EventId.Id == 1006);
    }

    [Fact]
    public async Task A_body_under_1_MB_reaches_the_probe_on_Kestrel()
    {
        await using var factory = new ProbeWorkbenchFactory().OnKestrel();
        using var client = factory.CreateClient();
        using var content = Body(900 * 1024);

        using var response = await client.PostAsync(new Uri("/probe/json", UriKind.Relative), content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task A_1_5_MB_body_is_refused_by_Kestrel_with_413()
    {
        await using var factory = new ProbeWorkbenchFactory().OnKestrel();
        using var client = factory.CreateClient();
        using var content = Body(1_536 * 1024);

        using var response = await client.PostAsync(new Uri("/probe/json", UriKind.Relative), content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public void The_default_body_limit_is_1_MB()
    {
        Assert.Equal(1_048_576, Program.DefaultMaxRequestBodyBytes);
    }

    [Fact]
    public async Task The_exception_handler_maps_Kestrels_413_to_REQUEST_TOO_LARGE_and_logs_RequestTooLarge()
    {
        var (handler, logs, services) = CreateHandler();
        await using var _ = services;
        var context = new DefaultHttpContext { RequestServices = services };
        using var stream = new MemoryStream();
        context.Response.Body = stream;

        var handled = await handler.TryHandleAsync(
            context, new BadHttpRequestException("Request body too large.", StatusCodes.Status413PayloadTooLarge), TestContext.Current.CancellationToken);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status413PayloadTooLarge, context.Response.StatusCode);
        Assert.StartsWith("application/problem+json", context.Response.ContentType, StringComparison.Ordinal);
        var raw = Encoding.UTF8.GetString(stream.ToArray());
        AssertRequestTooLarge(JsonNode.Parse(raw)!.AsObject());
        Assert.DoesNotContain("Request body too large", raw, StringComparison.Ordinal);
        var entry = Assert.Single(logs.Entries);
        Assert.Equal(1006, entry.EventId.Id);
        Assert.Equal(LogLevel.Warning, entry.Level);
    }

    internal static (GlobalExceptionHandler Handler, CapturingLogger<GlobalExceptionHandler> Logs, ServiceProvider Services) CreateHandler()
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddProblemDetails(o => o.CustomizeProblemDetails = ValidationProblemRewriter.Customize)
            .BuildServiceProvider();
        var (text, _) = TextResources.CreateApiText();
        var logs = new CapturingLogger<GlobalExceptionHandler>();
        return (new GlobalExceptionHandler(new ProblemDetailsMapper(text, ProblemDetailsMapperTests.Defaults), logs), logs, services);
    }

    private static void AssertRequestTooLarge(JsonObject body)
    {
        Assert.Equal("REQUEST_TOO_LARGE", (string?)body["code"]);
        Assert.Equal(413, (int?)body["status"]);
        Assert.Equal("https://protectyou.local/problems/request-too-large", (string?)body["type"]);
        Assert.Equal("Request too large", (string?)body["title"]);
        Assert.Equal("This request is too large.", (string?)body["detail"]);
        Assert.False(string.IsNullOrEmpty((string?)body["traceId"]));
    }

    private static StringContent Body(int paddingLength) =>
        new($$"""{"followUpDate":"2026-12-20","padding":"{{new string('x', paddingLength)}}"}""", Encoding.UTF8, "application/json");
}
