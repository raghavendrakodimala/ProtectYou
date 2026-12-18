using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Documents;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Persistence;
using ProtectYou.Infrastructure.Seeding;
using static ProtectYou.Api.IntegrationTests.Documents.UploadSupport;

namespace ProtectYou.Api.IntegrationTests.Documents;

/// <summary>
/// Task T7.03, E40 attach a document (design.md SQ-09; LLD-7 "Streaming upload"; API contracts E40; US-43, US-44;
/// FR-73…FR-77; AC-43.x, AC-44.x; SEC-05, SEC-08, SEC-20). Runs against the seeded <c>protectyou_test</c> database on the
/// in-memory host, with the host's own per-factory document root. Kestrel's own 413 is in
/// <see cref="AttachDocumentKestrelTests"/>.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class AttachDocumentTests(TestDatabase database) : IAsyncLifetime
{
    private readonly WorkbenchFactory factory = new(database);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await factory.ReseedAsync();

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    private string Adjuster => Token(factory, SeedScenarioCatalogue.AdjusterA);

    private async Task<(JsonObject Body, HttpResponseMessage Response)> SendAsync(HttpRequestMessage request)
    {
        using var client = factory.CreateClient();
        var response = await client.SendAsync(request, Cancellation);
        var text = await response.Content.ReadAsStringAsync(Cancellation);
        return (text.Length == 0 ? [] : JsonNode.Parse(text)!.AsObject(), response);
    }

    private async Task<(HttpStatusCode Status, JsonObject Body)> UploadAsync(
        MultipartFormDataContent form,
        string claim = OpenClaim,
        string? key = null,
        string? bearer = null)
    {
        using var content = form;
        using var request = Request(claim, bearer ?? Adjuster, key ?? NewKey(), content);
        var (body, response) = await SendAsync(request);
        using (response)
        {
            return (response.StatusCode, body);
        }
    }

    private async Task<int> RowCountAsync(string claimNumber)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>();
        var id = await ClaimIdAsync(context, claimNumber);
        return await context.Set<DocumentRecord>().CountAsync(d => d.ClaimId == id, Cancellation);
    }

    private static async Task<Guid> ClaimIdAsync(WorkbenchDbContext context, string claimNumber)
    {
        var number = ClaimNumber.Normalize(claimNumber);
        return await context.Set<Claim>().AsNoTracking().Where(c => c.Number == number).Select(c => c.Id).SingleAsync(Cancellation);
    }

    private static void AssertProblem(JsonObject body, string code, string? field = null, string? rule = null)
    {
        Assert.Equal(code, (string?)body["code"]);
        if (field is not null)
        {
            Assert.NotNull(body["errors"]?[field]);
        }

        _ = rule;
    }

    [Theory]
    [InlineData("pdf", "application/pdf")]
    [InlineData("jpeg", "image/jpeg")]
    [InlineData("png", "image/png")]
    public async Task A_PDF_JPEG_or_PNG_is_attached_by_content_with_201_and_the_item_and_flags(string kind, string contentType)
    {
        var bytes = kind switch { "pdf" => Pdf(2000), "jpeg" => Jpeg(2000), _ => Png(2000) };
        var before = await RowCountAsync(OpenClaim);
        var filesBefore = FilesUnder(factory.DocumentsRoot).Length;

        // The declared name and type are ignored for the decision: a .txt name still stores the detected kind.
        using var form = Form("Photo", OpenClaim, bytes, fileName: "evidence.txt");
        using var request = Request(OpenClaim, Adjuster, NewKey(), form);
        var (body, response) = await SendAsync(request);
        using (response)
        {
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            Assert.Equal("no-store", Assert.Single(response.Headers.GetValues("Cache-Control")));
            Assert.Matches("^\"[0-9]+\"$", Assert.Single(response.Headers.GetValues("ETag")));
            var item = body["item"]!.AsObject();
            Assert.Equal("Photo", (string?)item["documentType"]);
            Assert.Equal("evidence.txt", (string?)item["originalFileName"]);
            Assert.Equal(bytes.Length, (long)item["sizeBytes"]!);
            Assert.Equal(contentType, (string?)item["contentType"]);
            Assert.Equal(SeedScenarioCatalogue.AdjusterA.Id, (Guid)item["uploadedBy"]!["id"]!);
            Assert.IsType<JsonArray>(body["flags"]);
            Assert.Equal(
                $"/api/claims/{OpenClaim}/documents/{(Guid)item["id"]!}/content",
                response.Headers.Location?.OriginalString);
        }

        Assert.Equal(before + 1, await RowCountAsync(OpenClaim));
        Assert.Equal(filesBefore + 1, FilesUnder(factory.DocumentsRoot).Length);
    }

    [Fact]
    public async Task The_stored_row_and_file_agree_and_one_DocumentAttached_event_is_written_without_a_version_change()
    {
        var bytes = Pdf(500);
        Guid claimId;
        int versionBefore;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>();
            claimId = await ClaimIdAsync(context, OpenClaim);
            versionBefore = await context.Set<Claim>().AsNoTracking().Where(c => c.Id == claimId).Select(c => c.Version).SingleAsync(Cancellation);
        }

        var (status, body) = await UploadAsync(Form("Invoice", OpenClaim.ToLowerInvariant(), bytes, "invoice.pdf"));

        Assert.Equal(HttpStatusCode.Created, status);
        var id = (Guid)body["item"]!["id"]!;
        await using var check = factory.Services.CreateAsyncScope();
        var db = check.ServiceProvider.GetRequiredService<WorkbenchDbContext>();
        var row = await db.Set<DocumentRecord>().AsNoTracking().SingleAsync(d => d.ClaimId == claimId && d.OriginalFileName == "invoice.pdf", Cancellation);
        Assert.Equal(id, row.Id);
        Assert.Equal(DocumentType.Invoice, row.Type);
        Assert.Equal(bytes.Length, row.SizeBytes);
        Assert.Matches(@"^[0-9]{4}/[0-9]{2}/[0-9a-f]{32}$", row.StorageKey);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(Path.Combine(factory.DocumentsRoot, row.StorageKey), Cancellation));
        var events = await db.Set<AuditEvent>().AsNoTracking()
            .Where(a => a.ClaimId == claimId && a.Type == AuditEventType.DocumentAttached && a.Link!.EntityId == id)
            .ToListAsync(Cancellation);
        Assert.Single(events);
        Assert.Equal(SeedScenarioCatalogue.AdjusterA.Id, events[0].ActorId);
        Assert.Equal(versionBefore, await db.Set<Claim>().AsNoTracking().Where(c => c.Id == claimId).Select(c => c.Version).SingleAsync(Cancellation));
    }

    [Fact]
    public async Task A_document_is_accepted_on_a_closed_claim()
    {
        string closed;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>();
            closed = (await context.Set<Claim>().AsNoTracking().Where(c => c.Status == ClaimStatus.Closed).Select(c => c.Number).FirstAsync(Cancellation)).Value;
        }

        var (status, _) = await UploadAsync(Form("Correspondence", closed, Pdf(100)), closed);

        Assert.Equal(HttpStatusCode.Created, status);
    }

    [Fact]
    public async Task A_file_name_is_normalised_and_an_empty_one_becomes_document_with_the_detected_extension()
    {
        var (_, nested) = await UploadAsync(Form("Other", OpenClaim, Pdf(10), fileName: @"..\..\secret/folder\report.pdf"));
        var (_, none) = await UploadAsync(Form("Other", OpenClaim, Jpeg(10), fileName: " "));
        var (_, longName) = await UploadAsync(Form("Other", OpenClaim, Png(10), fileName: new string('n', 300) + ".png"));

        Assert.Equal("report.pdf", (string?)nested["item"]!["originalFileName"]);
        Assert.Equal("document.jpg", (string?)none["item"]!["originalFileName"]);
        Assert.Equal(255, ((string)longName["item"]!["originalFileName"]!).Length);
    }

    [Theory]
    [InlineData("heic")]
    [InlineData("text")]
    [InlineData("empty")]
    public async Task A_HEIC_a_renamed_file_or_an_empty_file_gets_415_and_nothing_is_written(string kind)
    {
        var bytes = kind switch { "heic" => Heic(), "text" => PlainText(), _ => [] };
        var rows = await RowCountAsync(OpenClaim);
        var files = FilesUnder(factory.DocumentsRoot).Length;

        var (status, body) = await UploadAsync(Form("Photo", OpenClaim, bytes, "photo.pdf"));

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, status);
        AssertProblem(body, "DOCUMENT_TYPE_NOT_ALLOWED");
        Assert.Equal(rows, await RowCountAsync(OpenClaim));
        Assert.Equal(files, FilesUnder(factory.DocumentsRoot).Length);
    }

    [Fact]
    public async Task A_file_over_the_limit_gets_413_DOCUMENT_TOO_LARGE_and_the_partial_file_is_deleted()
    {
        var limit = factory.Services.GetRequiredService<IBusinessDefaults>().Current.MaxDocumentBytes;
        var rows = await RowCountAsync(OpenClaim);
        var files = FilesUnder(factory.DocumentsRoot).Length;

        var (status, body) = await UploadAsync(Form("Photo", OpenClaim, Pdf(checked((int)limit - 8 + 1))));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, status);
        AssertProblem(body, "DOCUMENT_TOO_LARGE");
        Assert.Equal(rows, await RowCountAsync(OpenClaim));
        Assert.Equal(files, FilesUnder(factory.DocumentsRoot).Length);
    }

    [Fact]
    public async Task A_file_of_exactly_the_limit_is_accepted()
    {
        var limit = factory.Services.GetRequiredService<IBusinessDefaults>().Current.MaxDocumentBytes;

        var (status, body) = await UploadAsync(Form("Photo", OpenClaim, Pdf(checked((int)limit - 9))));

        Assert.Equal(HttpStatusCode.Created, status);
        Assert.Equal(limit, (long)body["item"]!["sizeBytes"]!);
    }

    [Theory]
    [InlineData(null, "documentType", "Required")]
    [InlineData("", "documentType", "Required")]
    [InlineData("Banana", "documentType", "Invalid")]
    [InlineData("photo", "documentType", "Invalid")]
    [InlineData("0", "documentType", "Invalid")]
    public async Task A_missing_or_unconfigured_document_type_gets_400_before_anything_is_written(string? type, string field, string rule)
    {
        var rows = await RowCountAsync(OpenClaim);
        var files = FilesUnder(factory.DocumentsRoot).Length;

        var (status, body) = await UploadAsync(Form(type, OpenClaim, Pdf(100)));

        Assert.Equal(HttpStatusCode.BadRequest, status);
        AssertProblem(body, "VALIDATION_FAILED", field, rule);
        if (type is null)
        {
            Assert.Equal("Choose a document type.", (string?)body["errors"]![field]![0]);
        }

        Assert.Equal(rows, await RowCountAsync(OpenClaim));
        Assert.Equal(files, FilesUnder(factory.DocumentsRoot).Length);
    }

    [Fact]
    public async Task A_file_without_a_confirmedClaimNumber_field_gets_400()
    {
        var (status, body) = await UploadAsync(Form("Photo", null, Pdf(100)));

        Assert.Equal(HttpStatusCode.BadRequest, status);
        AssertProblem(body, "VALIDATION_FAILED", "confirmedClaimNumber");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("UK-MOT-000124")]
    public async Task An_empty_or_different_confirmation_gets_422_before_any_file_is_written(string confirmed)
    {
        var rows = await RowCountAsync(OpenClaim);
        var files = FilesUnder(factory.DocumentsRoot).Length;

        var (status, body) = await UploadAsync(Form("Photo", confirmed, Pdf(100)));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, status);
        AssertProblem(body, "CLAIM_NUMBER_CONFIRMATION_REQUIRED");
        Assert.Equal(rows, await RowCountAsync(OpenClaim));
        Assert.Equal(files, FilesUnder(factory.DocumentsRoot).Length);
    }

    [Fact]
    public async Task A_confirmation_that_differs_only_by_case_and_spaces_is_accepted()
    {
        var (status, _) = await UploadAsync(Form("Photo", "  uk-mot-000123 ", Pdf(100)));

        Assert.Equal(HttpStatusCode.Created, status);
    }

    [Fact]
    public async Task A_field_after_the_file_gets_400_and_nothing_is_written()
    {
        var rows = await RowCountAsync(OpenClaim);
        var files = FilesUnder(factory.DocumentsRoot).Length;
        using var form = new MultipartFormDataContent
        {
            { new StringContent("Photo"), "documentType" },
            { new StringContent(OpenClaim), "confirmedClaimNumber" },
            { new ByteArrayContent(Pdf(100)), "file", "a.pdf" },
            { new StringContent("late"), "documentType" },
        };

        var (status, body) = await UploadAsync(form);

        Assert.Equal(HttpStatusCode.BadRequest, status);
        AssertProblem(body, "VALIDATION_FAILED");
        Assert.Equal(rows, await RowCountAsync(OpenClaim));
        Assert.Equal(files, FilesUnder(factory.DocumentsRoot).Length);
    }

    [Fact]
    public async Task A_file_before_the_fields_gets_400_for_the_missing_type()
    {
        using var form = new MultipartFormDataContent
        {
            { new ByteArrayContent(Pdf(100)), "file", "a.pdf" },
            { new StringContent("Photo"), "documentType" },
        };

        var (status, body) = await UploadAsync(form);

        Assert.Equal(HttpStatusCode.BadRequest, status);
        AssertProblem(body, "VALIDATION_FAILED", "documentType");
    }

    [Fact]
    public async Task A_second_file_gets_400_and_the_first_is_not_kept()
    {
        var rows = await RowCountAsync(OpenClaim);
        var files = FilesUnder(factory.DocumentsRoot).Length;
        using var form = Form("Photo", OpenClaim, Pdf(100), "one.pdf");
        form.Add(new ByteArrayContent(Pdf(100)), "file", "two.pdf");

        var (status, body) = await UploadAsync(form);

        Assert.Equal(HttpStatusCode.BadRequest, status);
        AssertProblem(body, "VALIDATION_FAILED");
        Assert.Equal(rows, await RowCountAsync(OpenClaim));
        Assert.Equal(files, FilesUnder(factory.DocumentsRoot).Length);
    }

    [Fact]
    public async Task A_body_with_no_file_section_gets_400_for_the_file()
    {
        var (status, body) = await UploadAsync(Form("Photo", OpenClaim, null));

        Assert.Equal(HttpStatusCode.BadRequest, status);
        AssertProblem(body, "VALIDATION_FAILED", "file");
    }

    [Theory]
    [InlineData("documentType")]
    [InlineData("confirmedClaimNumber")]
    public async Task A_repeated_scalar_field_gets_400(string field)
    {
        using var form = new MultipartFormDataContent
        {
            { new StringContent("Photo"), "documentType" },
            { new StringContent(OpenClaim), "confirmedClaimNumber" },
            { new StringContent(field == "documentType" ? "Photo" : OpenClaim), field },
            { new ByteArrayContent(Pdf(100)), "file", "a.pdf" },
        };

        var (status, body) = await UploadAsync(form);

        Assert.Equal(HttpStatusCode.BadRequest, status);
        AssertProblem(body, "VALIDATION_FAILED", field);
    }

    [Fact]
    public async Task An_unknown_section_name_gets_400_and_the_name_is_not_echoed()
    {
        using var form = new MultipartFormDataContent
        {
            { new StringContent("Photo"), "documentType" },
            { new StringContent("x"), "surpriseSection9" },
            { new StringContent(OpenClaim), "confirmedClaimNumber" },
            { new ByteArrayContent(Pdf(100)), "file", "a.pdf" },
        };
        using var request = Request(OpenClaim, Adjuster, NewKey(), form);

        var (body, response) = await SendAsync(request);

        using (response)
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            AssertProblem(body, "VALIDATION_FAILED", "body");
            Assert.DoesNotContain("surpriseSection9", body.ToJsonString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_field_over_16_KB_gets_400()
    {
        var (status, body) = await UploadAsync(Form("Photo", new string('x', 16 * 1024 + 1), Pdf(100)));

        Assert.Equal(HttpStatusCode.BadRequest, status);
        AssertProblem(body, "VALIDATION_FAILED", "confirmedClaimNumber");
    }

    [Fact]
    public async Task A_body_that_is_not_multipart_gets_400_for_the_body()
    {
        using var content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json");
        using var request = Request(OpenClaim, Adjuster, NewKey(), content);

        var (body, response) = await SendAsync(request);

        using (response)
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            AssertProblem(body, "VALIDATION_FAILED", "body");
        }
    }

    [Fact]
    public async Task A_missing_idempotency_key_gets_400()
    {
        using var form = Form("Photo", OpenClaim, Pdf(100));
        using var request = Request(OpenClaim, Adjuster, key: null, form);

        var (body, response) = await SendAsync(request);

        using (response)
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            AssertProblem(body, "IDEMPOTENCY_KEY_REQUIRED");
        }
    }

    [Fact]
    public async Task An_unknown_claim_gets_404_CLAIM_NOT_FOUND()
    {
        var (status, body) = await UploadAsync(Form("Photo", "UK-MOT-999999", Pdf(100)), "UK-MOT-999999");

        Assert.Equal(HttpStatusCode.NotFound, status);
        AssertProblem(body, "CLAIM_NOT_FOUND");
        Assert.Empty(FilesUnder(factory.DocumentsRoot));
    }

    [Fact]
    public async Task A_Manager_gets_403_and_nothing_is_written()
    {
        var (status, _) = await UploadAsync(Form("Photo", OpenClaim, Pdf(100)), bearer: Token(factory, SeedScenarioCatalogue.Manager));

        Assert.Equal(HttpStatusCode.Forbidden, status);
        Assert.Empty(FilesUnder(factory.DocumentsRoot));
    }

    [Fact]
    public async Task A_request_without_a_token_gets_401()
    {
        using var form = Form("Photo", OpenClaim, Pdf(100));
        using var request = Request(OpenClaim, bearer: null, NewKey(), form);

        var (body, response) = await SendAsync(request);

        using (response)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            AssertProblem(body, "UNAUTHENTICATED");
        }
    }

    [Fact]
    public async Task The_same_key_and_the_same_file_replays_the_201_with_one_row_and_one_event()
    {
        var key = NewKey();
        var bytes = Pdf(300);
        var (first, firstBody) = await UploadAsync(Form("Photo", OpenClaim, bytes, "same.pdf"), key: key);
        var rows = await RowCountAsync(OpenClaim);
        var files = FilesUnder(factory.DocumentsRoot).Length;

        var (second, secondBody) = await UploadAsync(Form("Photo", OpenClaim, bytes, "same.pdf"), key: key);

        Assert.Equal(HttpStatusCode.Created, first);
        Assert.Equal(HttpStatusCode.Created, second);
        Assert.Equal((Guid)firstBody["item"]!["id"]!, (Guid)secondBody["item"]!["id"]!);
        Assert.Equal(rows, await RowCountAsync(OpenClaim));
        Assert.Equal(files, FilesUnder(factory.DocumentsRoot).Length);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>();
        var id = (Guid)firstBody["item"]!["id"]!;
        Assert.Equal(1, await db.Set<AuditEvent>().CountAsync(a => a.Link!.EntityId == id, Cancellation));
    }

    [Fact]
    public async Task A_reused_key_with_another_file_gets_422_and_writes_nothing()
    {
        var key = NewKey();
        await UploadAsync(Form("Photo", OpenClaim, Pdf(300), "first.pdf"), key: key);
        var rows = await RowCountAsync(OpenClaim);
        var files = FilesUnder(factory.DocumentsRoot).Length;

        var (status, body) = await UploadAsync(Form("Photo", OpenClaim, Pdf(301), "first.pdf"), key: key);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, status);
        AssertProblem(body, "IDEMPOTENCY_KEY_REUSED");
        Assert.Equal(rows, await RowCountAsync(OpenClaim));
        Assert.Equal(files, FilesUnder(factory.DocumentsRoot).Length);
    }

    [Fact]
    public async Task A_reused_key_with_another_field_value_gets_422()
    {
        var key = NewKey();
        var bytes = Pdf(300);
        await UploadAsync(Form("Photo", OpenClaim, bytes), key: key);

        var (status, body) = await UploadAsync(Form("Invoice", OpenClaim, bytes), key: key);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, status);
        AssertProblem(body, "IDEMPOTENCY_KEY_REUSED");
    }

    [Fact]
    public async Task A_parallel_twin_with_the_same_key_never_gets_500_and_leaves_one_row_and_one_file()
    {
        var key = NewKey();
        var bytes = Pdf(200_000);
        var rows = await RowCountAsync(OpenClaim);
        var files = FilesUnder(factory.DocumentsRoot).Length;

        var results = await Task.WhenAll(
            UploadAsync(Form("Photo", OpenClaim, bytes, "twin.pdf"), key: key),
            UploadAsync(Form("Photo", OpenClaim, bytes, "twin.pdf"), key: key));

        Assert.All(results, r => Assert.Equal(HttpStatusCode.Created, r.Status));
        Assert.Equal((Guid)results[0].Body["item"]!["id"]!, (Guid)results[1].Body["item"]!["id"]!);
        Assert.Equal(rows + 1, await RowCountAsync(OpenClaim));
        Assert.Equal(files + 1, FilesUnder(factory.DocumentsRoot).Length);
    }

    [Fact]
    public async Task A_Manager_and_a_wrong_confirmation_are_refused_with_no_file_bytes_read()
    {
        var manager = new Actor(SeedScenarioCatalogue.Manager.Id, "Manager", Role.Manager);
        var adjuster = new Actor(SeedScenarioCatalogue.AdjusterA.Id, "Adjuster A", Role.Adjuster);

        var asManager = await AttachDirectlyAsync(manager, OpenClaim);
        var wrong = await AttachDirectlyAsync(adjuster, "UK-MOT-000124");

        Assert.Equal("ROLE_NOT_PERMITTED", Assert.IsType<CommandOutcome<AppendResult<ProtectYou.Application.Caseload.DocumentRow>>.Refused>(asManager.Outcome).Error.Code);
        Assert.Equal("CLAIM_NUMBER_CONFIRMATION_REQUIRED", Assert.IsType<CommandOutcome<AppendResult<ProtectYou.Application.Caseload.DocumentRow>>.Refused>(wrong.Outcome).Error.Code);
        Assert.Equal(0, asManager.Stream.BytesRead);
        Assert.Equal(0, wrong.Stream.BytesRead);
    }

    private async Task<(CommandOutcome<AppendResult<ProtectYou.Application.Caseload.DocumentRow>> Outcome, UnreadableStream Stream)> AttachDirectlyAsync(
        Actor actor,
        string confirmed)
    {
        await using var derived = factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            services.AddScoped<ICurrentActor>(_ => new FixedActor(actor))));
        await using var scope = derived.Services.CreateAsyncScope();
        var stream = new UnreadableStream();
        var outcome = await scope.ServiceProvider.GetRequiredService<ProtectYou.Application.Documents.AttachDocument>().ExecuteAsync(
            new ProtectYou.Application.Documents.AttachDocumentInput(
                ClaimNumber.Normalize(OpenClaim),
                NewKey(),
                "POST",
                "/api/claims/{claimNumber}/documents",
                DocumentType.Photo,
                confirmed,
                "a.pdf",
                stream),
            Cancellation);
        return (outcome, stream);
    }

    private sealed class FixedActor(Actor actor) : ICurrentActor
    {
        public Actor Actor => actor;
    }

    /// <summary>A stream that counts what is read from it and returns no bytes.</summary>
    private sealed class UnreadableStream : MemoryStream
    {
        public int BytesRead { get; private set; }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            BytesRead += buffer.Length;
            return base.ReadAsync(buffer, cancellationToken);
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            BytesRead += count;
            return base.Read(buffer, offset, count);
        }
    }
}
