using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Documents;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Domain.Tests.Support;

namespace ProtectYou.Domain.Tests.Documents;

/// <summary>
/// Document rules (T2.16; LLD-2.3; INV-39, INV-04, INV-05; SAR-1-15; FR-73…FR-75; DOM-25…DOM-27; AC-43.x, AC-44.x;
/// A-T2.16, R1-1, R1-8). In the order of SQ-09: <see cref="DocumentRecord.CheckUpload"/> (role, then the confirmed
/// number through <see cref="ClaimNumber.Normalize"/>), then <see cref="DocumentFileRules.Check"/> (kind from the
/// configured list, then size from the snapshot), then <see cref="DocumentRecord.Create"/>, which repeats both and
/// throws for an undefined <see cref="DocumentType"/>.
/// </summary>
public sealed class DocumentRecordTests
{
    private const long MaxBytes = 10_485_760;

    private static readonly DateTimeOffset Now = new(2026, 12, 16, 10, 30, 0, TimeSpan.Zero);
    private static readonly Guid ClaimId = Guid.CreateVersion7(DateTimeOffset.UnixEpoch);
    private static readonly ClaimNumber Number = ClaimNumber.Normalize("AU-MOT-000123");
    private static readonly Actor Adjuster = new(Guid.CreateVersion7(DateTimeOffset.UnixEpoch.AddDays(1)), "Ada Adjuster", Role.Adjuster);
    private static readonly Actor Manager = new(Guid.CreateVersion7(DateTimeOffset.UnixEpoch.AddDays(2)), "Max Manager", Role.Manager);

    // ---- 1. CheckUpload: role first (INV-04) ----

    [Fact]
    public void CheckUpload_refuses_a_Manager_with_ROLE_NOT_PERMITTED()
    {
        var error = DocumentRecord.CheckUpload(Number, "AU-MOT-000123", Manager);

        Assert.Equal("ROLE_NOT_PERMITTED", error?.Code);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("AU-MOT-000999")]
    public void CheckUpload_checks_the_role_before_the_confirmation(string? confirmed)
    {
        var error = DocumentRecord.CheckUpload(Number, confirmed, Manager);

        Assert.Equal("ROLE_NOT_PERMITTED", error?.Code);
    }

    // ---- 1. CheckUpload: then the confirmed number (INV-39, AC-43.3, EC-53) ----

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("AU-MOT-000124")]
    [InlineData("UK-MOT-000123")]
    [InlineData("AU-MOT-00012")]
    [InlineData("AU-MOT-0001234")]
    public void CheckUpload_refuses_an_empty_or_different_number_with_CLAIM_NUMBER_CONFIRMATION_REQUIRED(string? confirmed)
    {
        var error = DocumentRecord.CheckUpload(Number, confirmed, Adjuster);

        Assert.NotNull(error);
        Assert.Equal("CLAIM_NUMBER_CONFIRMATION_REQUIRED", error.Code);
        Assert.Null(error.Variant);
        Assert.Empty(error.Args);
    }

    [Theory]
    [InlineData("AU-MOT-000123")]
    [InlineData("au-mot-000123")]
    [InlineData("  Au-Mot-000123\t")]
    public void CheckUpload_compares_the_confirmed_number_after_normalisation(string confirmed)
    {
        Assert.Null(DocumentRecord.CheckUpload(Number, confirmed, Adjuster));
    }

    [Fact]
    public void CheckUpload_with_null_claim_number_or_actor_is_a_programming_error()
    {
        Assert.Throws<ArgumentNullException>(() => DocumentRecord.CheckUpload(null!, "AU-MOT-000123", Adjuster));
        Assert.Throws<ArgumentNullException>(() => DocumentRecord.CheckUpload(Number, "AU-MOT-000123", null!));
    }

    // ---- 2. DocumentFileRules.Check: kind, then size (DOM-27, FR-75, EC-27) ----

    [Theory]
    [InlineData(DetectedFileKind.Pdf)]
    [InlineData(DetectedFileKind.Jpeg)]
    [InlineData(DetectedFileKind.Png)]
    public void Check_accepts_a_configured_kind_up_to_the_limit(DetectedFileKind kind)
    {
        Assert.Null(DocumentFileRules.Check(kind, MaxBytes, Snapshot()));
        Assert.Null(DocumentFileRules.Check(kind, 1, Snapshot()));
    }

    [Fact]
    public void Check_refuses_Unknown_with_DOCUMENT_TYPE_NOT_ALLOWED()
    {
        Assert.Equal("DOCUMENT_TYPE_NOT_ALLOWED", DocumentFileRules.Check(DetectedFileKind.Unknown, 100, Snapshot())?.Code);
    }

    [Fact]
    public void Check_refuses_Unknown_even_if_it_were_configured()
    {
        var snapshot = Snapshot(allowedFileKinds: ["Pdf", "Unknown"]);

        Assert.Equal("DOCUMENT_TYPE_NOT_ALLOWED", DocumentFileRules.Check(DetectedFileKind.Unknown, 100, snapshot)?.Code);
    }

    [Fact]
    public void Check_reads_the_allowed_kinds_from_the_snapshot()
    {
        var pdfOnly = Snapshot(allowedFileKinds: ["Pdf"]);

        Assert.Null(DocumentFileRules.Check(DetectedFileKind.Pdf, 100, pdfOnly));
        Assert.Equal("DOCUMENT_TYPE_NOT_ALLOWED", DocumentFileRules.Check(DetectedFileKind.Png, 100, pdfOnly)?.Code);
        Assert.Equal("DOCUMENT_TYPE_NOT_ALLOWED", DocumentFileRules.Check(DetectedFileKind.Jpeg, 100, pdfOnly)?.Code);
    }

    [Fact]
    public void Check_refuses_one_byte_over_the_limit_with_DOCUMENT_TOO_LARGE()
    {
        var error = DocumentFileRules.Check(DetectedFileKind.Pdf, MaxBytes + 1, Snapshot());

        Assert.NotNull(error);
        Assert.Equal("DOCUMENT_TOO_LARGE", error.Code);
        Assert.Empty(error.Args);
    }

    [Fact]
    public void Check_reads_the_size_limit_from_the_snapshot()
    {
        var small = Snapshot(maxDocumentBytes: 1_000);

        Assert.Null(DocumentFileRules.Check(DetectedFileKind.Png, 1_000, small));
        Assert.Equal("DOCUMENT_TOO_LARGE", DocumentFileRules.Check(DetectedFileKind.Png, 1_001, small)?.Code);
    }

    [Fact]
    public void Check_tests_the_kind_before_the_size()
    {
        Assert.Equal("DOCUMENT_TYPE_NOT_ALLOWED", DocumentFileRules.Check(DetectedFileKind.Unknown, MaxBytes + 1, Snapshot())?.Code);
    }

    [Fact]
    public void Check_with_a_negative_size_or_null_snapshot_is_a_programming_error()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DocumentFileRules.Check(DetectedFileKind.Pdf, -1, Snapshot()));
        Assert.Throws<ArgumentNullException>(() => DocumentFileRules.Check(DetectedFileKind.Pdf, 1, null!));
    }

    // ---- 3. Create: repeats CheckUpload and Check, then builds the record ----

    [Fact]
    public void Create_refuses_a_Manager_with_ROLE_NOT_PERMITTED_before_the_confirmation()
    {
        var result = Create(confirmed: "AU-MOT-000999", actor: Manager);

        Assert.False(result.IsSuccess);
        Assert.Equal("ROLE_NOT_PERMITTED", result.Error.Code);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("AU-MOT-000124")]
    public void Create_refuses_an_empty_or_different_number_with_CLAIM_NUMBER_CONFIRMATION_REQUIRED(string? confirmed)
    {
        var result = Create(confirmed: confirmed);

        Assert.False(result.IsSuccess);
        Assert.Equal("CLAIM_NUMBER_CONFIRMATION_REQUIRED", result.Error.Code);
    }

    [Fact]
    public void Create_checks_the_confirmation_before_the_file()
    {
        var result = Create(confirmed: "", file: File(DetectedFileKind.Unknown, MaxBytes + 1));

        Assert.Equal("CLAIM_NUMBER_CONFIRMATION_REQUIRED", result.Error.Code);
    }

    [Fact]
    public void Create_refuses_an_Unknown_kind_with_DOCUMENT_TYPE_NOT_ALLOWED()
    {
        var result = Create(file: File(DetectedFileKind.Unknown, 100));

        Assert.False(result.IsSuccess);
        Assert.Equal("DOCUMENT_TYPE_NOT_ALLOWED", result.Error.Code);
    }

    [Fact]
    public void Create_refuses_a_kind_not_in_the_snapshot_with_DOCUMENT_TYPE_NOT_ALLOWED()
    {
        var result = Create(file: File(DetectedFileKind.Png, 100), ctx: Context(Snapshot(allowedFileKinds: ["Pdf"])));

        Assert.Equal("DOCUMENT_TYPE_NOT_ALLOWED", result.Error.Code);
    }

    [Fact]
    public void Create_refuses_a_file_over_the_snapshot_limit_with_DOCUMENT_TOO_LARGE()
    {
        Assert.Equal("DOCUMENT_TOO_LARGE", Create(file: File(DetectedFileKind.Pdf, MaxBytes + 1)).Error.Code);
        Assert.Equal(
            "DOCUMENT_TOO_LARGE",
            Create(file: File(DetectedFileKind.Pdf, 501), ctx: Context(Snapshot(maxDocumentBytes: 500))).Error.Code);
    }

    [Theory]
    [InlineData(DetectedFileKind.Pdf, "application/pdf")]
    [InlineData(DetectedFileKind.Jpeg, "image/jpeg")]
    [InlineData(DetectedFileKind.Png, "image/png")]
    public void Create_sets_the_content_type_from_the_detected_kind(DetectedFileKind kind, string expected)
    {
        var document = Create(file: File(kind, 2_048)).Value;

        Assert.Equal(expected, document.ContentType);
    }

    [Fact]
    public void Create_records_claim_type_file_uploader_and_request_instant_with_a_version_7_id()
    {
        var file = new FileFacts("estimate.pdf", MaxBytes, DetectedFileKind.Pdf, "2026/12/0123456789abcdef0123456789abcdef");

        var document = Create(confirmed: " au-mot-000123 ", type: DocumentType.RepairEstimate, file: file).Value;

        Assert.Equal(ClaimId, document.ClaimId);
        Assert.Equal(DocumentType.RepairEstimate, document.Type);
        Assert.Equal("estimate.pdf", document.OriginalFileName);
        Assert.Equal(MaxBytes, document.SizeBytes);
        Assert.Equal("application/pdf", document.ContentType);
        Assert.Equal(file.StorageKey, document.StorageKey);
        Assert.Equal(Adjuster.UserId, document.UploadedBy);
        Assert.Equal(Now, document.UploadedAt);
        Assert.Equal(7, document.Id.Version);
        Assert.Equal(Now.ToUnixTimeMilliseconds(), UnixMillisecondsOf(document.Id));
    }

    [Fact]
    public void Create_accepts_every_defined_document_type()
    {
        foreach (var type in Enum.GetValues<DocumentType>())
        {
            Assert.Equal(type, Create(type: type).Value.Type);
        }
    }

    [Fact]
    public void Create_on_a_closed_claim_is_accepted()
    {
        var claim = new ClaimBuilder().WithStatus(ClaimStatus.Closed).Build();

        var result = DocumentRecord.Create(
            claim.Id, claim.Number, claim.Number.Value, DocumentType.Photo, File(DetectedFileKind.Jpeg, 100), Adjuster, Context());

        Assert.True(result.IsSuccess);
        Assert.Equal(claim.Id, result.Value.ClaimId);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(7)]
    [InlineData(int.MaxValue)]
    public void Create_throws_for_an_undefined_document_type(int value)
    {
        var exception = Assert.Throws<ArgumentOutOfRangeException>(() => Create(type: (DocumentType)value));

        Assert.Equal("type", exception.ParamName);
    }

    [Fact]
    public void Create_throws_for_an_undefined_document_type_before_any_refusal()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Create(type: (DocumentType)99, actor: Manager));
    }

    [Fact]
    public void Create_with_a_null_argument_is_a_programming_error()
    {
        var file = File(DetectedFileKind.Pdf, 100);
        var ctx = Context();

        Assert.Throws<ArgumentNullException>(() => DocumentRecord.Create(ClaimId, null!, "AU-MOT-000123", DocumentType.Photo, file, Adjuster, ctx));
        Assert.Throws<ArgumentNullException>(() => DocumentRecord.Create(ClaimId, Number, "AU-MOT-000123", DocumentType.Photo, null!, Adjuster, ctx));
        Assert.Throws<ArgumentNullException>(() => DocumentRecord.Create(ClaimId, Number, "AU-MOT-000123", DocumentType.Photo, file, null!, ctx));
        Assert.Throws<ArgumentNullException>(() => DocumentRecord.Create(ClaimId, Number, "AU-MOT-000123", DocumentType.Photo, file, Adjuster, null!));
    }

    /// <summary>The 48-bit Unix millisecond timestamp of a version 7 id (RFC 9562).</summary>
    private static long UnixMillisecondsOf(Guid id) => Convert.ToInt64(id.ToString("N")[..12], 16);

    private static Result<DocumentRecord> Create(
        string? confirmed = "AU-MOT-000123",
        DocumentType type = DocumentType.Photo,
        FileFacts? file = null,
        Actor? actor = null,
        CommandContext? ctx = null) =>
        DocumentRecord.Create(
            ClaimId,
            Number,
            confirmed,
            type,
            file ?? File(DetectedFileKind.Pdf, 1_024),
            actor ?? Adjuster,
            ctx ?? Context());

    private static FileFacts File(DetectedFileKind kind, long sizeBytes) =>
        new("photo.jpg", sizeBytes, kind, "2026/12/fedcba9876543210fedcba9876543210");

    private static CommandContext Context(BusinessDefaultsSnapshot? snapshot = null) =>
        new(Now, DateOnly.FromDateTime(Now.UtcDateTime), snapshot ?? Snapshot());

    private static BusinessDefaultsSnapshot Snapshot(IReadOnlyList<string>? allowedFileKinds = null, long maxDocumentBytes = MaxBytes)
    {
        var uk = new MarketCode("UK");
        var gbp = new Currency("GBP");
        return new BusinessDefaultsSnapshot(
            new CurrencyTable(new Dictionary<string, int> { ["GBP"] = 2 }),
            new Dictionary<MarketCode, MarketDefaults> { [uk] = new(uk, gbp, "Utc", 24, 48) },
            new LengthRule(10, 1000),
            new LengthRule(1, 4000),
            new LengthRule(1, 4000),
            [new DeclineReasonDefinition("Other", new HashSet<MarketCode>(), requiresCoverageAlert: false)],
            ["Photo"],
            allowedFileKinds ?? ["Pdf", "Jpeg", "Png"],
            maxDocumentBytes,
            maxDocumentsPerMessage: 3,
            notificationTriggers: new HashSet<string>(StringComparer.Ordinal) { "Approved" },
            inSettlementDays: 30);
    }
}
