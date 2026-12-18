using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.IntegrationTests.Identity;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Infrastructure.Persistence;

namespace ProtectYou.Api.IntegrationTests.Reliability;

/// <summary>
/// All-or-nothing (Task T8.07; HLD-7 NFR-07, HLD-6.4, HLD-9.6, ADR-0004; AC-21.10, AC-38.5, AC-43.4, AC-51.1, AC-56.5): a
/// failure injected <b>after</b> the command's rows were written inside its transaction (the fault is raised by an EF
/// interceptor once <c>SaveChanges</c> has run) leaves no claim change, no audit event, no letter, no idempotency record,
/// no message, note or payment and no visible document or file. The same request with the same key then succeeds, which
/// shows no record of the failed attempt remained. The failing renderer case is in <c>Communications/LetterFailureTests</c>
/// (T6.03). Waits for the command endpoints E23 to E40 (start-ahead rule).
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class AllOrNothingTests(TestDatabase database) : IAsyncLifetime
{
    private readonly FailAfterSaveInterceptor fault = new();
    private IdentityWorkbenchFactory? factory;

    public async ValueTask InitializeAsync()
    {
        factory = new IdentityWorkbenchFactory(database, services =>
            services.ConfigureDbContext<WorkbenchDbContext>(options => options.AddInterceptors(fault)));
        await factory.ReseedAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (factory is not null)
        {
            await factory.DisposeAsync();
        }
    }

    [Fact]
    public async Task A_failed_pick_up_changes_nothing_and_the_same_key_then_succeeds()
    {
        var ct = TestContext.Current.CancellationToken;
        var session = await SignInAsync(ct);
        var before = await session.GetAsync("/api/claims/" + CommandWalkthrough.ClaimNumber, ct);
        var key = Guid.NewGuid().ToString("N");
        var counts = await RowCounts.ReadAsync(database);

        fault.Armed = true;
        var failed = await session.PostAsync(PickUp, null, before.Version, ct, key);
        fault.Armed = false;

        Assert.Equal(HttpStatusCode.InternalServerError, failed.Status);
        Assert.Equal("INTERNAL_ERROR", failed.Body.GetProperty("code").GetString());
        Assert.Equal(counts, await RowCounts.ReadAsync(database));
        var after = await session.GetAsync("/api/claims/" + CommandWalkthrough.ClaimNumber, ct);
        Assert.Equal(before.Version, after.Version);
        Assert.Equal(before.Body.GetProperty("status").GetString(), after.Body.GetProperty("status").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, after.Body.GetProperty("assignee").ValueKind);

        var retry = await session.PostAsync(PickUp, null, before.Version, ct, key);
        Assert.Equal(HttpStatusCode.OK, retry.Status);
        Assert.Equal(before.Version + 1, retry.Version);
    }

    [Fact]
    public async Task A_failed_approval_writes_no_audit_event_no_letter_and_no_idempotency_record()
    {
        var ct = TestContext.Current.CancellationToken;
        var session = await SignInAsync(ct);
        var pickedUp = await session.PostAsync(PickUp, null, (await session.GetAsync(Claim, ct)).Version, ct);
        Assert.Equal(HttpStatusCode.OK, pickedUp.Status);
        var reserve = await session.PostAsync(Claim + "/reserves", new { costType = "Indemnity", newTotal = "3000.00", reason = "Reserve set before approval." }, pickedUp.Version, ct);
        Assert.Equal(HttpStatusCode.OK, reserve.Status);
        var counts = await RowCounts.ReadAsync(database);
        var key = Guid.NewGuid().ToString("N");

        fault.Armed = true;
        var failed = await session.PostAsync(Claim + "/approve", new { coverageOverrideReason = (string?)null }, reserve.Version, ct, key);
        fault.Armed = false;

        Assert.Equal(HttpStatusCode.InternalServerError, failed.Status);
        Assert.Equal(counts, await RowCounts.ReadAsync(database));
        var after = await session.GetAsync(Claim, ct);
        Assert.Equal(reserve.Version, after.Version);
        Assert.NotEqual("Approved", after.Body.GetProperty("status").GetString());
        var retry = await session.PostAsync(Claim + "/approve", new { coverageOverrideReason = (string?)null }, reserve.Version, ct, key);
        Assert.Equal(HttpStatusCode.OK, retry.Status);
        Assert.Equal("Approved", retry.Body.GetProperty("status").GetString());
    }

    [Fact]
    public async Task A_failed_note_creates_no_note_and_no_idempotency_record()
    {
        var ct = TestContext.Current.CancellationToken;
        var session = await SignInAsync(ct);
        var counts = await RowCounts.ReadAsync(database);
        var key = Guid.NewGuid().ToString("N");
        var body = new { text = "All-or-nothing note " + Guid.NewGuid().ToString("N") };

        fault.Armed = true;
        var failed = await session.PostAsync(Claim + "/notes", body, null, ct, key);
        fault.Armed = false;

        Assert.Equal(HttpStatusCode.InternalServerError, failed.Status);
        Assert.Equal(counts, await RowCounts.ReadAsync(database));
        var retry = await session.PostAsync(Claim + "/notes", body, null, ct, key);
        Assert.Equal(HttpStatusCode.Created, retry.Status);
    }

    [Fact]
    public async Task A_failed_upload_leaves_no_document_row_and_no_visible_or_stored_file()
    {
        var ct = TestContext.Current.CancellationToken;
        var session = await SignInAsync(ct);
        var counts = await RowCounts.ReadAsync(database);
        var filesBefore = StoredFiles();
        using var client = Client;

        fault.Armed = true;
        using var failed = await SendDocumentAsync(client, ct);
        fault.Armed = false;

        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        Assert.Equal(counts, await RowCounts.ReadAsync(database));
        Assert.Equal(filesBefore, StoredFiles());
        var documents = await session.GetAsync(Claim + "/documents", ct);
        Assert.Equal(0, documents.Body.GetArrayLength());
    }

    private const string Claim = "/api/claims/" + CommandWalkthrough.ClaimNumber;
    private const string PickUp = Claim + "/pick-up";

    private HttpClient? client;

    private HttpClient Client => client ?? throw new InvalidOperationException("Sign in first.");

    private async Task<WorkbenchApiSession> SignInAsync(CancellationToken ct)
    {
        client = factory!.CreateClient();
        return await WorkbenchApiSession.SignInAsync(client, "adjuster.a", factory.DemoPassword, ct);
    }

    private static async Task<HttpResponseMessage> SendDocumentAsync(HttpClient http, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(Claim + "/documents", UriKind.Relative));
        request.Headers.TryAddWithoutValidation("Idempotency-Key", Guid.NewGuid().ToString("N"));
        var file = new ByteArrayContent(System.Text.Encoding.ASCII.GetBytes("%PDF-1.4\n%%EOF\n"));
        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
        request.Content = new MultipartFormDataContent
        {
            { new StringContent("Invoice"), "documentType" },
            { new StringContent(CommandWalkthrough.ClaimNumber), "confirmedClaimNumber" },
            { file, "file", "all-or-nothing.pdf" },
        };
        return await http.SendAsync(request, ct);
    }

    private string[] StoredFiles() =>
        Directory.Exists(factory!.DocumentsRoot)
            ? [.. Directory.EnumerateFiles(factory.DocumentsRoot, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)]
            : [];

    /// <summary>Raises a failure after <c>SaveChanges</c> has written its rows inside the open transaction, while armed.</summary>
    private sealed class FailAfterSaveInterceptor : SaveChangesInterceptor
    {
        public volatile bool Armed;

        public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
        {
            Fail();
            return base.SavedChanges(eventData, result);
        }

        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
        {
            Fail();
            return base.SavedChangesAsync(eventData, result, cancellationToken);
        }

        private void Fail()
        {
            if (Armed)
            {
                throw new InvalidOperationException("Injected store failure after SaveChanges.");
            }
        }
    }
}
