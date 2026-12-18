using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Documents;
using ProtectYou.Domain.Documents;
using ProtectYou.Infrastructure.Documents;
using ProtectYou.Infrastructure.Persistence;
using ProtectYou.Infrastructure.Seeding;
using static ProtectYou.Api.IntegrationTests.Documents.UploadSupport;

namespace ProtectYou.Api.IntegrationTests.Documents;

/// <summary>
/// Task T7.03, H54 additions (RATE-5 and TIMEOUT-3 upload part; SQ-09 "Cancellation boundary"; LLD-H54 H54-4, H54-7 row
/// "RATE-5 and TIMEOUT-3 upload part"): E40 sits in the <c>uploads</c> concurrency policy, and a cancelled body leaves no
/// file and no row.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class AttachDocumentLimitTests(TestDatabase database)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task RATE_5_with_one_upload_in_flight_a_second_gets_429_RATE_LIMITED_at_once_and_leaves_no_file_and_no_row()
    {
        using var gate = new WriteGate();
        await using var root = new WorkbenchFactory(database) { LowersRateLimits = true };
        root.Settings["RateLimiting:Uploads:PermitLimit"] = "1";
        await root.ReseedAsync();
        await using var factory = root.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            services.AddSingleton<IDocumentStore>(provider => new GatedStore(ActivatorUtilities.CreateInstance<LocalDiskDocumentStore>(provider), gate))));
        var token = Token(root, SeedScenarioCatalogue.AdjusterA);
        using var client = factory.CreateClient();
        Guid claimId;
        int rowsBefore;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>();
            claimId = await context.Set<ProtectYou.Domain.Claims.Claim>().AsNoTracking()
                .Where(c => c.Number == ProtectYou.Domain.Claims.ClaimNumber.Normalize(OpenClaim)).Select(c => c.Id).SingleAsync(Cancellation);
            rowsBefore = await context.Set<DocumentRecord>().CountAsync(d => d.ClaimId == claimId, Cancellation);
        }

        // The first upload is held inside the document store's write, so its permit stays taken.
        using var firstForm = Form("Photo", OpenClaim, Pdf(100), "first.pdf");
        using var firstRequest = Request(OpenClaim, token, NewKey(), firstForm);
        var first = client.SendAsync(firstRequest, Cancellation);
        await gate.Entered.WaitAsync(TimeSpan.FromSeconds(30), Cancellation);

        // The held first upload already has its in-flight file; the refused second one must add none.
        var inFlight = FilesUnder(root.DocumentsRoot).Count();
        using var secondForm = Form("Photo", OpenClaim, Pdf(100), "second.pdf");
        using var secondRequest = Request(OpenClaim, token, NewKey(), secondForm);
        using var second = await client.SendAsync(secondRequest, Cancellation);

        Assert.Equal(HttpStatusCode.TooManyRequests, second.StatusCode);
        Assert.True(second.Headers.Contains("Retry-After"));
        var body = JsonNode.Parse(await second.Content.ReadAsStringAsync(Cancellation))!.AsObject();
        Assert.Equal("RATE_LIMITED", (string?)body["code"]);
        Assert.Equal(inFlight, FilesUnder(root.DocumentsRoot).Count());

        gate.Release();
        using var firstResponse = await first;
        Assert.Equal(HttpStatusCode.Created, firstResponse.StatusCode);
        await using var check = factory.Services.CreateAsyncScope();
        var db = check.ServiceProvider.GetRequiredService<WorkbenchDbContext>();
        Assert.Equal(rowsBefore + 1, await db.Set<DocumentRecord>().CountAsync(d => d.ClaimId == claimId, Cancellation));
        Assert.Single(FilesUnder(root.DocumentsRoot));
    }

    [Fact]
    public async Task A_cancelled_body_while_streaming_leaves_no_file_and_no_row()
    {
        await using var root = new WorkbenchFactory(database);
        await root.ReseedAsync();
        var token = Token(root, SeedScenarioCatalogue.AdjusterA);
        using var client = root.CreateClient();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);

        // The body announces a file, sends its first bytes and then stalls until the client gives up.
        using var content = new StalledUploadContent(cancel);
        using var request = Request(OpenClaim, token, NewKey(), content);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.SendAsync(request, cancel.Token));

        // The host observes the abort asynchronously; wait for the partial file to go.
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (FilesUnder(root.DocumentsRoot).Length > 0 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(100, Cancellation);
        }

        Assert.Empty(FilesUnder(root.DocumentsRoot));
        await using var scope = root.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>();
        Assert.Equal(0, await db.Set<DocumentRecord>().CountAsync(d => d.OriginalFileName == StalledUploadContent.FileName, Cancellation));
    }

    private sealed class WriteGate : IDisposable
    {
        private readonly ManualResetEventSlim released = new(initialState: false);

        public SemaphoreSlim Entered { get; } = new(0);

        public void Hold()
        {
            Entered.Release();
            released.Wait(TimeSpan.FromSeconds(60));
        }

        public void Release() => released.Set();

        public void Dispose()
        {
            released.Set();
            released.Dispose();
            Entered.Dispose();
        }
    }

    private sealed class GatedStore(IDocumentStore inner, WriteGate gate) : IDocumentStore
    {
        public Stream OpenWrite(string storageKey)
        {
            var stream = inner.OpenWrite(storageKey);
            gate.Hold();
            return stream;
        }

        public Stream OpenRead(string storageKey) => inner.OpenRead(storageKey);

        public void Delete(string storageKey) => inner.Delete(storageKey);

        public IReadOnlyList<string> ListOlderThan(DateTimeOffset instant) => inner.ListOlderThan(instant);
    }

    private sealed class StalledUploadContent : MultipartFormDataContent
    {
        public const string FileName = "stalled-upload.pdf";

        public StalledUploadContent(CancellationTokenSource cancel)
        {
            Add(new StringContent("Photo"), "documentType");
            Add(new StringContent(OpenClaim), "confirmedClaimNumber");
            Add(new StallingContent(cancel), "file", FileName);
        }
    }

    private sealed class StallingContent(CancellationTokenSource cancel) : HttpContent
    {
        protected override async Task SerializeToStreamAsync(Stream stream, System.Net.TransportContext? context)
        {
            await stream.WriteAsync(Pdf(60_000));
            await stream.FlushAsync();
            await Task.Delay(300, CancellationToken.None);
            await cancel.CancelAsync();
            await Task.Delay(Timeout.Infinite, cancel.Token);
        }

        protected override bool TryComputeLength(out long length)
        {
            length = -1;
            return false;
        }
    }
}
