using System.Net;
using System.Text.Json.Nodes;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Infrastructure.Seeding;
using static ProtectYou.Api.IntegrationTests.Documents.UploadSupport;

namespace ProtectYou.Api.IntegrationTests.Documents;

/// <summary>
/// Task T7.03: the Kestrel limit of E40 (design.md Security "Input limits": <c>MaxDocumentBytes</c> plus form overhead;
/// R4-1, QU-02). The in-memory server enforces no body limit, so these cases run on Kestrel with the
/// <c>Expect: 100-continue</c> client (code audit T3.02b).
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class AttachDocumentKestrelTests(TestDatabase database)
{
    [Fact]
    public async Task A_body_over_the_Kestrel_limit_gets_413_DOCUMENT_TOO_LARGE_and_writes_nothing()
    {
        await using var factory = new ProbeWorkbenchFactory(database).OnKestrel();
        await factory.ReseedAsync();
        var token = Token(factory, SeedScenarioCatalogue.AdjusterA);
        using var client = factory.CreateClient();
        using var form = Form("Photo", OpenClaim, Pdf(11 * 1024 * 1024), "big.pdf");
        using var request = Request(OpenClaim, token, NewKey(), form);

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        var raw = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Equal("DOCUMENT_TOO_LARGE", (string?)JsonNode.Parse(raw)!["code"]);
        Assert.Single(factory.Logs.Entries, e => e.EventId.Id == 1006);
        Assert.Empty(FilesUnder(factory.DocumentsRoot));
    }

    [Fact]
    public async Task A_file_just_over_the_limit_that_fits_the_Kestrel_limit_gets_the_same_413_from_the_cut_off()
    {
        await using var factory = new ProbeWorkbenchFactory(database).OnKestrel();
        await factory.ReseedAsync();
        var token = Token(factory, SeedScenarioCatalogue.AdjusterA);
        using var client = factory.CreateClient();
        using var form = Form("Photo", OpenClaim, Pdf(10 * 1024 * 1024 + 1), "big.pdf");
        using var request = Request(OpenClaim, token, NewKey(), form);

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        var raw = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Equal("DOCUMENT_TOO_LARGE", (string?)JsonNode.Parse(raw)!["code"]);
        Assert.Empty(FilesUnder(factory.DocumentsRoot));
    }
}
