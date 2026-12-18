using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Infrastructure.Seeding;
using static ProtectYou.Api.IntegrationTests.Documents.UploadSupport;

namespace ProtectYou.Api.IntegrationTests.Documents;

/// <summary>
/// Task T7.04, NFR-12j and NFR-12k (design.md LLD-7 "Performance target"): a 10 MB upload is stored within 3 s, an oversize
/// upload is refused within 300 ms of its headers, a download's first byte arrives within 300 ms and the whole file
/// within 2 s. Real elapsed time, so the assertions are in the <c>Performance</c> category.
/// </summary>
[Collection(TestDatabase.Collection)]
[Trait("Category", "Performance")]
public sealed class DocumentTimingTests(TestDatabase database)
{
    private const int TenMegabytes = 10 * 1024 * 1024;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_10_MB_upload_is_stored_within_3_seconds_and_downloads_with_first_byte_in_300_ms_and_whole_in_2_s()
    {
        await using var factory = new WorkbenchFactory(database);
        await factory.ReseedAsync();
        var token = Token(factory, SeedScenarioCatalogue.AdjusterA);
        using var client = factory.CreateClient();
        var bytes = Pdf(TenMegabytes - Pdf().Length);
        Assert.Equal(TenMegabytes, bytes.Length);

        using var form = Form("Photo", OpenClaim, bytes, "ten.pdf");
        using var upload = Request(OpenClaim, token, NewKey(), form);
        var uploadWatch = Stopwatch.StartNew();
        using var created = await client.SendAsync(upload, Cancellation);
        uploadWatch.Stop();
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.True(uploadWatch.ElapsedMilliseconds <= 3000, $"Upload took {uploadWatch.ElapsedMilliseconds} ms.");
        var id = (Guid)JsonNode.Parse(await created.Content.ReadAsStringAsync(Cancellation))!["item"]!["id"]!;

        using var download = new HttpRequestMessage(HttpMethod.Get, new Uri($"/api/claims/{OpenClaim}/documents/{id}/content", UriKind.Relative));
        download.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var downloadWatch = Stopwatch.StartNew();
        using var response = await client.SendAsync(download, HttpCompletionOption.ResponseHeadersRead, Cancellation);
        await using var stream = await response.Content.ReadAsStreamAsync(Cancellation);
        var first = new byte[1];
        Assert.Equal(1, await stream.ReadAsync(first, Cancellation));
        var firstByteMs = downloadWatch.ElapsedMilliseconds;
        await stream.CopyToAsync(Stream.Null, Cancellation);
        downloadWatch.Stop();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(firstByteMs <= 300, $"First byte after {firstByteMs} ms.");
        Assert.True(downloadWatch.ElapsedMilliseconds <= 2000, $"Download took {downloadWatch.ElapsedMilliseconds} ms.");
    }

    [Fact]
    public async Task An_oversize_upload_is_refused_within_300_ms_of_its_headers()
    {
        await using var factory = new ProbeWorkbenchFactory(database).OnKestrel();
        await factory.ReseedAsync();
        var token = Token(factory, SeedScenarioCatalogue.AdjusterA);
        using var client = factory.CreateClient();
        using var form = Form("Photo", OpenClaim, Pdf(11 * 1024 * 1024), "big.pdf");
        using var request = Request(OpenClaim, token, NewKey(), form);

        // The client waits for the server's answer to Expect: 100-continue, so the clock starts at the headers.
        var watch = Stopwatch.StartNew();
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, Cancellation);
        watch.Stop();

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.True(watch.ElapsedMilliseconds <= 300, $"Refusal took {watch.ElapsedMilliseconds} ms.");
    }
}
