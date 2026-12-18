using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Documents;

/// <summary>
/// A document attached to a claim (LLD-2.3); append-only. Persistence shape (T1.01, LD-15); the pre-upload check
/// <see cref="CheckUpload"/> and the factory <see cref="Create"/> (T2.16, INV-39, SQ-09). A document does not change
/// the claim: it is accepted in every claim status, closed included (INV-05). The document type (required, and in
/// the configured <c>DocumentTypes</c>) is checked by the Api before the use case runs (A-T2.16).
/// </summary>
public sealed class DocumentRecord
{
    /// <summary>For EF Core materialization only (LD-15).</summary>
    private DocumentRecord()
    {
    }

    /// <summary>Identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>The claim the document belongs to.</summary>
    public Guid ClaimId { get; private set; }

    /// <summary>Document type code.</summary>
    public DocumentType Type { get; private set; }

    /// <summary>File name as uploaded.</summary>
    public string OriginalFileName { get; private set; } = null!;

    /// <summary>File size in bytes.</summary>
    public long SizeBytes { get; private set; }

    /// <summary>Content type derived from the detected file kind.</summary>
    public string ContentType { get; private set; } = null!;

    /// <summary>Key of the stored file (unique).</summary>
    public string StorageKey { get; private set; } = null!;

    /// <summary>The staff member who uploaded the document.</summary>
    public Guid UploadedBy { get; private set; }

    /// <summary>When the document was uploaded.</summary>
    public DateTimeOffset UploadedAt { get; private set; }

    /// <summary>
    /// Checks an upload before any file byte is read (SQ-09, R1-1, A-T2.16): the actor is an adjuster (INV-04,
    /// SAR-1-15, <c>ROLE_NOT_PERMITTED</c>), then the confirmed number, normalised by
    /// <see cref="ClaimNumber.Normalize"/>, equals the claim's number (INV-39, AC-43.3, EC-53;
    /// <c>CLAIM_NUMBER_CONFIRMATION_REQUIRED</c> when null, empty, white space or different).
    /// </summary>
    /// <param name="claimNumber">The claim's number.</param>
    /// <param name="confirmedNumber">The number the user typed to confirm; null counts as missing.</param>
    /// <param name="actor">The signed-in staff member.</param>
    /// <returns>Null when allowed; otherwise the refusal.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="claimNumber"/> or <paramref name="actor"/> is null.</exception>
    public static DomainError? CheckUpload(ClaimNumber claimNumber, string? confirmedNumber, Actor actor)
    {
        ArgumentNullException.ThrowIfNull(claimNumber);
        ArgumentNullException.ThrowIfNull(actor);

        if (!actor.IsAdjuster())
        {
            return DomainErrors.RoleNotPermitted();
        }

        if (string.IsNullOrWhiteSpace(confirmedNumber) || ClaimNumber.Normalize(confirmedNumber) != claimNumber)
        {
            return DomainErrors.ClaimNumberConfirmationRequired();
        }

        return null;
    }

    /// <summary>
    /// Creates the document record once the file is on disk (LLD-2.3, FR-73…FR-75, DOM-25…DOM-27, SQ-09). Repeats
    /// <see cref="CheckUpload"/> (role, then confirmation) and then
    /// <see cref="DocumentFileRules.Check"/> with the final size (kind, then size), so a record can never exist
    /// without them. The content type is <see cref="FileKindContentTypes.Of"/> of the detected kind, the id is
    /// <c>Guid.CreateVersion7(ctx.Now)</c> (LD-04), and the document is uploaded at the request's instant. The claim's
    /// status is not checked: appends are allowed on a closed claim (INV-05).
    /// </summary>
    /// <param name="claimId">The claim the document belongs to.</param>
    /// <param name="claimNumber">The claim's number.</param>
    /// <param name="confirmedNumber">The number the user typed to confirm; null counts as missing.</param>
    /// <param name="type">The document type, already checked against the configured list by the Api.</param>
    /// <param name="file">The facts of the written file.</param>
    /// <param name="actor">The signed-in staff member; the uploader.</param>
    /// <param name="ctx">The command context.</param>
    /// <returns>The document record, or the refusal.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="claimNumber"/>, <paramref name="file"/>, <paramref name="actor"/> or <paramref name="ctx"/> is null.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="type"/> is not a defined <see cref="DocumentType"/> (R1-8; a programming error, not a refusal),
    /// or the file size is negative.
    /// </exception>
    public static Result<DocumentRecord> Create(
        Guid claimId,
        ClaimNumber claimNumber,
        string? confirmedNumber,
        DocumentType type,
        FileFacts file,
        Actor actor,
        CommandContext ctx)
    {
        ArgumentNullException.ThrowIfNull(claimNumber);
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(ctx);
        if (!Enum.IsDefined(type))
        {
            throw new ArgumentOutOfRangeException(nameof(type), type, "Not a defined DocumentType.");
        }

        var refusal = CheckUpload(claimNumber, confirmedNumber, actor)
            ?? DocumentFileRules.Check(file.Kind, file.SizeBytes, ctx.Defaults);
        if (refusal is not null)
        {
            return Result<DocumentRecord>.Failure(refusal);
        }

        return Result<DocumentRecord>.Success(new DocumentRecord
        {
            Id = Guid.CreateVersion7(ctx.Now),
            ClaimId = claimId,
            Type = type,
            OriginalFileName = file.OriginalFileName,
            SizeBytes = file.SizeBytes,
            ContentType = FileKindContentTypes.Of(file.Kind),
            StorageKey = file.StorageKey,
            UploadedBy = actor.UserId,
            UploadedAt = ctx.Now,
        });
    }
}
