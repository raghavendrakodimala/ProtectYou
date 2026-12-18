using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Infrastructure.Seeding;
using static ProtectYou.Api.IntegrationTests.Documents.UploadSupport;

namespace ProtectYou.Api.IntegrationTests.Documents;

/// <summary>
/// Task T7.04, E16 download a document (design.md LLD-7 downloads; API contracts E16; US-45; FR-78; SEC-08, SEC-09).
/// Documents are attached through E40 first, so the file and its row exist as in production.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class DownloadTests(TestDatabase database) : IAsyncLifetime
{
    private const string OtherClaim = "UK-MOT-000124";

    private readonly WorkbenchFactory factory = new(database);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await factory.ReseedAsync();

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    private async Task<Guid> AttachAsync(string claim, byte[] bytes, string fileName)
    {
        using var client = factory.CreateClient();
        using var form = Form("Photo", claim, bytes, fileName);
        using var request = Request(claim, Token(factory, SeedScenarioCatalogue.AdjusterA), NewKey(), form);
        using var response = await client.SendAsync(request, Cancellation);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync(Cancellation))!;
        return (Guid)body["item"]!["id"]!;
    }

    private async Task<HttpResponseMessage> GetAsync(string claim, Guid id, string? bearer)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"/api/claims/{claim}/documents/{id}/content", UriKind.Relative));
        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        return await client.SendAsync(request, HttpCompletionOption.ResponseContentRead, Cancellation);
    }

    [Theory]
    [InlineData("Adjuster")]
    [InlineData("Manager")]
    public async Task Both_roles_get_200_with_the_exact_bytes_and_the_download_headers(string role)
    {
        var bytes = Pdf(3000);
        var id = await AttachAsync(OpenClaim, bytes, "my report.pdf");
        var user = role == "Manager" ? SeedScenarioCatalogue.Manager : SeedScenarioCatalogue.AdjusterA;

        using var response = await GetAsync(OpenClaim, id, Token(factory, user));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(bytes, await response.Content.ReadAsByteArrayAsync(Cancellation));
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("my report.pdf", response.Content.Headers.ContentDisposition?.FileNameStar ?? response.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("no-store", Assert.Single(response.Headers.GetValues("Cache-Control")));
    }

    [Fact]
    public async Task A_non_ASCII_file_name_is_sent_RFC_5987_encoded()
    {
        var id = await AttachAsync(OpenClaim, Png(200), "Schäden.png");

        using var response = await GetAsync(OpenClaim, id, Token(factory, SeedScenarioCatalogue.AdjusterA));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("Schäden.png", response.Content.Headers.ContentDisposition?.FileNameStar);
    }

    [Fact]
    public async Task A_document_of_claim_B_asked_through_claim_A_is_404_DOCUMENT_NOT_FOUND()
    {
        var id = await AttachAsync(OtherClaim, Pdf(100), "b.pdf");

        using var response = await GetAsync(OpenClaim, id, Token(factory, SeedScenarioCatalogue.AdjusterA));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync(Cancellation))!;
        Assert.Equal("DOCUMENT_NOT_FOUND", (string?)body["code"]);
    }

    [Fact]
    public async Task An_unknown_document_id_is_404_DOCUMENT_NOT_FOUND_and_an_unknown_claim_CLAIM_NOT_FOUND()
    {
        var token = Token(factory, SeedScenarioCatalogue.AdjusterA);

        using var missingDocument = await GetAsync(OpenClaim, Guid.NewGuid(), token);
        using var missingClaim = await GetAsync("UK-MOT-999999", Guid.NewGuid(), token);

        Assert.Equal(HttpStatusCode.NotFound, missingDocument.StatusCode);
        Assert.Equal("DOCUMENT_NOT_FOUND", (string?)JsonNode.Parse(await missingDocument.Content.ReadAsStringAsync(Cancellation))!["code"]);
        Assert.Equal(HttpStatusCode.NotFound, missingClaim.StatusCode);
        Assert.Equal("CLAIM_NOT_FOUND", (string?)JsonNode.Parse(await missingClaim.Content.ReadAsStringAsync(Cancellation))!["code"]);
    }

    [Fact]
    public async Task Without_a_token_the_download_is_401()
    {
        var id = await AttachAsync(OpenClaim, Pdf(100), "a.pdf");

        using var response = await GetAsync(OpenClaim, id, bearer: null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
