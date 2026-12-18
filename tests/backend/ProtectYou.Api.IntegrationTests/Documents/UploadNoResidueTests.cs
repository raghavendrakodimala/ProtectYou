using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.Documents;

namespace ProtectYou.Api.IntegrationTests.Documents;

/// <summary>
/// Task T7.06: UPLOAD-NO-RESIDUE and TIMEOUT-2 (design.md LLD-7 "Streaming upload"; SAR-3-05b; HLD-6.16 item 4;
/// LLD-H54 H54-7 "TIMEOUT-2"; SEC-05; NFR-07; RT-4). Every refused or cut-off upload leaves no new file in the document
/// root and none in the dedicated ASP.NET temp folder, and no <c>documents.documents</c> row.
/// </summary>
/// <remarks>
/// <para>
/// The tests authenticate through the real E01 sign-in against the reseeded <c>protectyou_test</c> database and call
/// E38 and E40 on the seeded claim <c>UK-MOT-000123</c>, so they need T7.03 and T7.05 (and the sign-in task) merged;
/// until then they fail loudly with an unexpected 404, never pass vacuously. Each test asserts the refusal status first
/// and the empty snapshot second.
/// </para>
/// <para>
/// <b>ASP.NET temp folder.</b> ASP.NET Core reads <c>ASPNETCORE_TEMP</c> once per process, so it cannot be set per test
/// after the first host has started. The module initializer below sets it before any host exists to one dedicated folder
/// of this test process (never <see cref="Path.GetTempPath()"/>), and each test snapshots that folder and its own
/// document root before and after. The class runs in the non-parallel <see cref="TestDatabase.Collection"/>, so no other
/// test writes into that folder during a snapshot.
/// </para>
/// </remarks>
[Collection(TestDatabase.Collection)]
public sealed class UploadNoResidueTests(TestDatabase database) : IAsyncLifetime
{
    private const string ClaimNumber = "UK-MOT-000123";
    private const string AdjusterUsername = "adjuster.a";

    // Seed id of the UK motor repairer (SeedScenarioCatalogue.Id(4, 1, 1): 5eed000{kind}-0000-4000-8000-0000000{market:D3}{item:D2}).
    private const string UkMotorRepairerId = "5eed0004-0000-4000-8000-000000000101";

    private static readonly string TempFolder = Path.Combine(Path.GetTempPath(), "protectyou-aspnet-temp", Guid.NewGuid().ToString("N"));

    private static readonly byte[] PdfHeader = [0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x37, 0x0A];

    private UploadFactory? factory;
    private HttpClient? client;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [ModuleInitializer]
    internal static void RedirectAspNetTemp()
    {
        Directory.CreateDirectory(TempFolder);
        Environment.SetEnvironmentVariable("ASPNETCORE_TEMP", TempFolder);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => TestFolders.DeleteTolerantly(TempFolder);
    }

    public async ValueTask InitializeAsync()
    {
        Assert.Equal(TempFolder, Environment.GetEnvironmentVariable("ASPNETCORE_TEMP"));
        factory = new UploadFactory(database);
        await factory.ReseedAsync();
        client = factory.CreateClient();
        await SignInAsync(client);
    }

    public async ValueTask DisposeAsync()
    {
        client?.Dispose();
        if (factory is not null)
        {
            await factory.DisposeAsync();
        }
    }

    [Fact]
    public async Task An_oversize_file_on_E40_is_refused_413_and_leaves_no_file_and_no_row()
    {
        var before = Snapshot();
        var oversize = await MaxDocumentBytesAsync() + 1;

        using var content = new MultipartFormDataContent
        {
            { new StringContent("Photo"), "documentType" },
            { new StringContent(ClaimNumber), "confirmedClaimNumber" },
            { PdfFile(oversize), "file", "big.pdf" },
        };
        using var response = await PostAsync($"/api/claims/{ClaimNumber}/documents", content);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        await AssertNoResidueAsync(before);
    }

    [Fact]
    public async Task A_four_file_message_on_E38_is_refused_422_and_leaves_no_file_and_no_row()
    {
        var before = Snapshot();

        using var content = MessageContent(fileCount: 4);
        using var response = await PostAsync($"/api/claims/{ClaimNumber}/messages/outbound", content);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("MESSAGE_DOCUMENT_LIMIT_EXCEEDED", await CodeAsync(response));
        await AssertNoResidueAsync(before);
    }

    [Fact]
    public async Task A_field_after_the_file_on_E40_is_refused_400_and_leaves_no_file_and_no_row()
    {
        var before = Snapshot();

        using var content = new MultipartFormDataContent
        {
            { new StringContent("Photo"), "documentType" },
            { PdfFile(1024), "file", "late.pdf" },
            { new StringContent(ClaimNumber), "confirmedClaimNumber" },
        };
        using var response = await PostAsync($"/api/claims/{ClaimNumber}/documents", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("VALIDATION_FAILED", await CodeAsync(response));
        await AssertNoResidueAsync(before);
    }

    [Fact]
    public async Task A_field_after_a_file_on_E38_is_refused_400_and_leaves_no_file_and_no_row()
    {
        var before = Snapshot();

        using var content = new MultipartFormDataContent
        {
            { new StringContent(UkMotorRepairerId), "repairerId" },
            { new StringContent("Please see the attached estimate."), "text" },
            { new StringContent(ClaimNumber), "confirmedClaimNumber" },
            { new StringContent("Photo"), "documentTypes[]" },
            { PdfFile(1024), "files[]", "one.pdf" },
            { new StringContent("Photo"), "documentTypes[]" },
        };
        using var response = await PostAsync($"/api/claims/{ClaimNumber}/messages/outbound", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await AssertNoResidueAsync(before);
    }

    /// <summary>TIMEOUT-2 (a): the file is fully on disk, the commit then fails; the use case deletes the file.</summary>
    [Fact]
    public async Task TIMEOUT_2_a_request_cancelled_after_the_file_is_on_disk_and_before_commit_leaves_no_row_and_no_file()
    {
        var before = Snapshot();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        var commitReached = false;

        // The decorator runs when the use case commits: the file is already on disk. It cancels the client and fails the
        // commit, so the outcome is "cancelled before commit" whichever of the two the server notices first.
        factory!.BeforeCommit = async () =>
        {
            commitReached = true;
            await cancel.CancelAsync();
            throw new InvalidOperationException("Commit refused by the test (TIMEOUT-2 a).");
        };

        using var content = new MultipartFormDataContent
        {
            { new StringContent("Photo"), "documentType" },
            { new StringContent(ClaimNumber), "confirmedClaimNumber" },
            { PdfFile(4096), "file", "cancelled.pdf" },
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/claims/{ClaimNumber}/documents") { Content = content };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());

        try
        {
            using var response = await client!.SendAsync(request, cancel.Token);
            Assert.True((int)response.StatusCode >= 500, "A failed commit must not answer 2xx.");
        }
        catch (OperationCanceledException)
        {
            // The client left first: also a valid outcome of the case.
        }

        Assert.True(commitReached, "The upload never reached the commit, so the case was not exercised.");
        await AssertNoResidueAsync(before);
    }

    /// <summary>TIMEOUT-2 (b): the client leaves while the body is still streaming; the partial file is deleted.</summary>
    [Fact]
    public async Task TIMEOUT_2_b_a_request_cancelled_while_the_body_is_still_streaming_leaves_no_row_and_no_file()
    {
        var before = Snapshot();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        using var content = new StallingUploadContent(cancel.Token);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/claims/{ClaimNumber}/documents") { Content = content };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());

        var send = client!.SendAsync(request, cancel.Token);

        // The server has started writing the file once a new file shows up under the document root.
        var appeared = await WaitForAsync(() => Snapshot().Root.Except(before.Root).Any(), TimeSpan.FromSeconds(15));
        await cancel.CancelAsync();
        try
        {
            using var response = await send;
        }
        catch (OperationCanceledException)
        {
            // Expected: the request was cancelled while streaming.
        }
        catch (HttpRequestException)
        {
            // The in-memory transport may report the abort this way.
        }

        Assert.True(appeared, "The server never started writing the file, so the streaming case was not exercised.");
        await AssertNoResidueAsync(before);
    }

    private static async Task<bool> WaitForAsync(Func<bool> condition, TimeSpan timeout)
    {
        var deadline = DateTimeOffset.UtcNow + timeout;
        while (DateTimeOffset.UtcNow < deadline)
        {
            if (condition())
            {
                return true;
            }

            await Task.Delay(25, Cancellation);
        }

        return condition();
    }

    private static ByteArrayContent PdfFile(long length)
    {
        var bytes = new byte[length];
        PdfHeader.CopyTo(bytes, 0);
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        return file;
    }

    private static MultipartFormDataContent MessageContent(int fileCount)
    {
        var content = new MultipartFormDataContent
        {
            { new StringContent(UkMotorRepairerId), "repairerId" },
            { new StringContent("Please see the attached documents."), "text" },
            { new StringContent(ClaimNumber), "confirmedClaimNumber" },
        };
        for (var i = 0; i < fileCount; i++)
        {
            content.Add(new StringContent("Photo"), "documentTypes[]");
        }

        for (var i = 0; i < fileCount; i++)
        {
            content.Add(PdfFile(1024), "files[]", $"file{i}.pdf");
        }

        return content;
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonObject>(Cancellation);
        return (string?)body?["code"];
    }

    private async Task<long> MaxDocumentBytesAsync()
    {
        await Task.CompletedTask;
        return factory!.Services.GetRequiredService<IConfiguration>().GetValue<long>("BusinessDefaults:MaxDocumentBytes");
    }

    private async Task SignInAsync(HttpClient http)
    {
        var password = factory!.Services.GetRequiredService<IConfiguration>()["Demo:Password"]
            ?? throw new InvalidOperationException("Demo:Password is not set for the test host.");
        using var response = await http.PostAsJsonAsync("/api/auth/sign-in", new { username = AdjusterUsername, password }, Cancellation);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonObject>(Cancellation);
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (string?)body?["accessToken"]);
    }

    private async Task<HttpResponseMessage> PostAsync(string route, HttpContent content)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, route) { Content = content };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return await client!.SendAsync(request, Cancellation);
    }

    private Residue Snapshot() => new(List(factory!.DocumentsRoot), List(TempFolder));

    private static HashSet<string> List(string folder) =>
        Directory.Exists(folder)
            ? [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)]
            : [];

    /// <summary>
    /// Waits for the server side to settle (a cancelled request finishes its clean-up after the client has gone), then
    /// asserts that the document root and the dedicated temp folder hold exactly what they held before and that no
    /// document or message row was written.
    /// </summary>
    private async Task AssertNoResidueAsync(Residue before)
    {
        await WaitForAsync(() => Snapshot().Root.SetEquals(before.Root), TimeSpan.FromSeconds(10));
        var after = Snapshot();

        Assert.Empty(after.Root.Except(before.Root));
        Assert.Empty(after.Temp.Except(before.Temp));

        await using var connection = await database.OpenConnectionAsync();
        Assert.Equal(0L, Convert.ToInt64(await TestDatabase.ScalarAsync(connection, null, "select count(*) from documents.documents"), System.Globalization.CultureInfo.InvariantCulture));
    }

    private sealed record Residue(HashSet<string> Root, HashSet<string> Temp);

    /// <summary>
    /// The application with a seam at the commit: a unit-of-work decorator that runs <see cref="BeforeCommit"/> first.
    /// </summary>
    private sealed class UploadFactory(TestDatabase database) : WorkbenchFactory(database)
    {
        public Func<Task>? BeforeCommit { get; set; }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureTestServices(services =>
            {
                var original = services.Last(d => d.ServiceType == typeof(IUnitOfWork));
                services.Remove(original);
                services.AddScoped<IUnitOfWork>(provider =>
                {
                    IUnitOfWork inner = original.ImplementationFactory is not null
                        ? (IUnitOfWork)original.ImplementationFactory(provider)
                        : (IUnitOfWork)ActivatorUtilities.CreateInstance(provider, original.ImplementationType!);
                    return new GatedUnitOfWork(inner, () => BeforeCommit);
                });
            });
        }
    }

    private sealed class GatedUnitOfWork(IUnitOfWork inner, Func<Func<Task>?> gate) : IUnitOfWork
    {
        public Task BeginAsync(CancellationToken ct) => inner.BeginAsync(ct);

        public void Add(AuditEvent auditEvent) => inner.Add(auditEvent);

        public void Add(Letter letter) => inner.Add(letter);

        public void Add(FileNote note) => inner.Add(note);

        public void Add(Message message) => inner.Add(message);

        public void Add(DocumentRecord document) => inner.Add(document);

        public async Task<SaveOutcome> SaveAsync(CancellationToken ct)
        {
            await RunGateAsync();
            return await inner.SaveAsync(ct);
        }

        public async Task<SaveOutcome> CommitAsync(CancellationToken ct)
        {
            await RunGateAsync();
            return await inner.CommitAsync(ct);
        }

        public Task RollbackAsync(CancellationToken ct) => inner.RollbackAsync(ct);

        private async Task RunGateAsync()
        {
            if (gate() is { } run)
            {
                await run();
            }
        }
    }

    /// <summary>
    /// A valid E40 multipart body that sends the fields and the start of a PDF, then stalls until cancelled, so the
    /// server is still reading the file when the client leaves.
    /// </summary>
    private sealed class StallingUploadContent : HttpContent
    {
        private const string Boundary = "py-stall-boundary";
        private readonly CancellationToken stall;

        public StallingUploadContent(CancellationToken stall)
        {
            this.stall = stall;
            Headers.ContentType = MediaTypeHeaderValue.Parse($"multipart/form-data; boundary={Boundary}");
        }

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            var head = new StringBuilder()
                .Append($"--{Boundary}\r\nContent-Disposition: form-data; name=\"documentType\"\r\n\r\nPhoto\r\n")
                .Append($"--{Boundary}\r\nContent-Disposition: form-data; name=\"confirmedClaimNumber\"\r\n\r\n{ClaimNumber}\r\n")
                .Append($"--{Boundary}\r\nContent-Disposition: form-data; name=\"file\"; filename=\"stalled.pdf\"\r\nContent-Type: application/pdf\r\n\r\n")
                .ToString();
            await stream.WriteAsync(Encoding.ASCII.GetBytes(head), stall);
            var chunk = new byte[64 * 1024];
            PdfHeader.CopyTo(chunk, 0);
            await stream.WriteAsync(chunk, stall);
            await stream.FlushAsync(stall);

            // Never finish the file: wait until the test cancels, then let the cancellation surface.
            await Task.Delay(Timeout.Infinite, stall);
        }

        protected override bool TryComputeLength(out long length)
        {
            length = -1;
            return false;
        }
    }
}
