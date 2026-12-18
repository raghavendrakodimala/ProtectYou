using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using ProtectYou.Api.IntegrationTests.Errors;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Contract;

/// <summary>
/// OpenAPI export (Task T8.08; design.md ".NET API Contracts" header, HLD-6.13, SEC-07, LD-18, LLD-H54 H54-4 and H54-7
/// "OpenAPI 429 and 504"): the <c>Development</c> test host serves <c>/openapi/v1.json</c> (the document of
/// <c>Microsoft.AspNetCore.OpenApi</c> at run time; no build-time generation), and this test writes it to
/// <c>artifacts/openapi/v1.json</c> at the repository root for the model check. Needs no database; the document lists the
/// 40 MVP endpoints only once every MVP endpoint exists (start-ahead rule, SOFT predecessors).
/// </summary>
public sealed partial class OpenApiExportTest
{
    /// <summary>The 40 MVP endpoints E01 to E40 (design.md "Endpoint catalogue"); parameter names are normalised before comparing.</summary>
    private static readonly (string Method, string Path)[] MvpOperations =
    [
        ("post", "/api/auth/sign-in"), ("get", "/api/me"), ("get", "/api/reference"), ("get", "/api/reference/repairers"),
        ("get", "/api/reference/vendors"), ("get", "/api/caseload/mine"), ("get", "/api/caseload/unassigned"),
        ("get", "/api/caseload/open"), ("get", "/api/caseload/open/summary"), ("get", "/api/caseload/closed"),
        ("get", "/api/claims/{}"), ("get", "/api/claims/{}/history"), ("get", "/api/claims/{}/reserve-movements"),
        ("get", "/api/claims/{}/payments"), ("get", "/api/claims/{}/documents"), ("get", "/api/claims/{}/documents/{}/content"),
        ("get", "/api/claims/{}/messages"), ("get", "/api/claims/{}/notes"), ("get", "/api/claims/{}/letters"),
        ("get", "/api/claims/{}/letters/{}"), ("post", "/api/claims/{}/reserves/preview"), ("post", "/api/claims/{}/payments/preview"),
        ("post", "/api/claims/{}/pick-up"), ("post", "/api/claims/{}/ask-for-information"), ("post", "/api/claims/{}/information-received"),
        ("post", "/api/claims/{}/approve"), ("post", "/api/claims/{}/back-to-assessment"), ("post", "/api/claims/{}/close"),
        ("post", "/api/claims/{}/reopen"), ("post", "/api/claims/{}/take-over"), ("post", "/api/claims/{}/follow-up-date"),
        ("post", "/api/claims/{}/reserves"), ("post", "/api/claims/{}/payments"), ("post", "/api/claims/{}/payments/{}/send"),
        ("post", "/api/claims/{}/payments/{}/simulate-rejection"), ("post", "/api/claims/{}/payments/{}/cancel"),
        ("post", "/api/claims/{}/notes"), ("post", "/api/claims/{}/messages/outbound"), ("post", "/api/claims/{}/messages/inbound"),
        ("post", "/api/claims/{}/documents"),
    ];

    /// <summary>The stretch endpoints now built (LD-18: added by their stretch task): E41 (S1, TS1.01).</summary>
    private static readonly (string Method, string Path)[] StretchOperations =
    [
        ("get", "/api/dashboard"),
        ("get", "/api/approvals"), ("post", "/api/approvals/{}/{}/approve"), ("post", "/api/approvals/{}/{}/reject"),
        ("post", "/api/claims/{}/claimant-emails"), // S3 E45
    ];

    /// <summary>Stretch endpoints still to be built and their schema and field names (LD-18): none may appear (S1, E41, is built).</summary>
    private static readonly string[] StretchMarkers =
    [
    ];

    private static readonly string[] HttpMethods = ["get", "post", "put", "patch", "delete"];

    [Fact]
    public async Task The_document_is_written_to_artifacts_openapi_v1_json()
    {
        var raw = await FetchAsync();

        var path = Path.Combine(TestSupport.RepositoryRoot(), "artifacts", "openapi", "v1.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, raw, TestContext.Current.CancellationToken);

        Assert.True(File.Exists(path));
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
        Assert.True(document.RootElement.TryGetProperty("paths", out _));
    }

    [Fact]
    public async Task The_document_lists_the_MVP_and_built_stretch_endpoints_each_with_a_success_response()
    {
        using var document = JsonDocument.Parse(await FetchAsync());
        var operations = Operations(document.RootElement);

        var apiOperations = operations.Where(o => o.Path.StartsWith("/api/", StringComparison.Ordinal)).ToList();
        foreach (var expected in MvpOperations.Concat(StretchOperations))
        {
            var found = apiOperations.SingleOrDefault(o => o.Method == expected.Method && o.Normalised == expected.Path);
            Assert.True(found is not null, $"The OpenAPI document has no operation {expected.Method.ToUpperInvariant()} {expected.Path}.");
            Assert.Contains(found.Responses, r => r.StartsWith('2'));
        }

        Assert.Equal(MvpOperations.Length + StretchOperations.Length, apiOperations.Count);
    }

    [Fact]
    public async Task Every_api_operation_lists_429_and_504_as_problem_json()
    {
        using var document = JsonDocument.Parse(await FetchAsync());

        foreach (var operation in Operations(document.RootElement).Where(o => o.Path.StartsWith("/api/", StringComparison.Ordinal)))
        {
            foreach (var status in new[] { "429", "504" })
            {
                Assert.True(operation.Responses.Contains(status), $"{operation.Method.ToUpperInvariant()} {operation.Path} lists no {status} response.");
                var content = operation.Element.GetProperty("responses").GetProperty(status).GetProperty("content");
                Assert.True(content.TryGetProperty("application/problem+json", out _), $"{operation.Method.ToUpperInvariant()} {operation.Path} {status} is not application/problem+json.");
            }
        }
    }

    [Fact]
    public async Task No_stretch_endpoint_schema_or_field_is_in_the_document()
    {
        var raw = await FetchAsync();

        foreach (var marker in StretchMarkers)
        {
            Assert.DoesNotContain(marker, raw, StringComparison.Ordinal);
        }
    }

    private static async Task<string> FetchAsync()
    {
        await using var factory = new ProbeWorkbenchFactory();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
    }

    private static List<OperationEntry> Operations(JsonElement root)
    {
        var list = new List<OperationEntry>();
        foreach (var path in root.GetProperty("paths").EnumerateObject())
        {
            foreach (var operation in path.Value.EnumerateObject().Where(p => HttpMethods.Contains(p.Name)))
            {
                var responses = operation.Value.TryGetProperty("responses", out var r)
                    ? r.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal)
                    : [];
                list.Add(new OperationEntry(operation.Name, path.Name, Parameter().Replace(path.Name, "{}"), responses, operation.Value));
            }
        }

        return list;
    }

    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex Parameter();

    private sealed record OperationEntry(string Method, string Path, string Normalised, HashSet<string> Responses, JsonElement Element);
}
