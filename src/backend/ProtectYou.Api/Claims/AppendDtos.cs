using ProtectYou.Application.Caseload;
using ProtectYou.Application.Common;

namespace ProtectYou.Api.Claims;

// Wire records of the append endpoints (API contracts "DTOs"): E37 file notes and the shared append response that E38 to
// E40 and E45 reuse.

/// <summary>E37 request body (<c>FileNoteRequest</c>).</summary>
/// <param name="Text">The note text; length rules are the Domain's (INV-37).</param>
public sealed record FileNoteRequest(string? Text);

/// <summary>E45 request body (<c>ClaimantEmailRequest</c>, S3).</summary>
/// <param name="Subject">The subject; length rules are the Domain's (INV-37).</param>
/// <param name="Text">The email text; length rules are the Domain's (INV-37).</param>
public sealed record ClaimantEmailRequest(string? Subject, string? Text);

/// <summary>One file note on the wire (<c>FileNoteDto</c>).</summary>
/// <param name="Id">The note's id.</param>
/// <param name="Text">The note text.</param>
/// <param name="Author">The staff member who wrote it.</param>
/// <param name="CreatedAt">When it was written.</param>
public sealed record FileNoteDto(Guid Id, string Text, UserRefDto Author, DateTimeOffset CreatedAt)
{
    /// <summary>Maps the read record field for field.</summary>
    /// <param name="row">The read record.</param>
    /// <returns>The wire record.</returns>
    public static FileNoteDto From(FileNoteRow row)
    {
        ArgumentNullException.ThrowIfNull(row);

        return new FileNoteDto(row.Id, row.Text, UserRefDto.From(row.Author), row.CreatedAt);
    }
}

/// <summary>An append's response: the created item and the claim's flags (E37-E40, E45).</summary>
/// <typeparam name="T">The item's wire type.</typeparam>
/// <param name="Item">The created item.</param>
/// <param name="Flags">The flag names that hold now; they refresh the header without advancing the stale-check version.</param>
public sealed record AppendResponse<T>(T Item, IReadOnlyList<string> Flags)
{
    /// <summary>Maps an append result, mapping the item with <paramref name="mapItem"/>.</summary>
    /// <typeparam name="TRow">The read record of the item.</typeparam>
    /// <param name="result">The Application result.</param>
    /// <param name="mapItem">The item's own <c>From(...)</c>.</param>
    /// <returns>The wire record.</returns>
    public static AppendResponse<T> From<TRow>(AppendResult<TRow> result, Func<TRow, T> mapItem)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(mapItem);

        return new AppendResponse<T>(mapItem(result.Item), [.. result.Flags.Select(f => f.ToString())]);
    }
}

/// <summary>A document on the wire (API contracts "DTOs"; E15, E40).</summary>
/// <param name="Id">The document id.</param>
/// <param name="DocumentType">The document type code (the enum member name).</param>
/// <param name="OriginalFileName">The file name as uploaded.</param>
/// <param name="SizeBytes">The size in bytes.</param>
/// <param name="ContentType">The content type.</param>
/// <param name="UploadedBy">The uploader.</param>
/// <param name="UploadedAt">When it was uploaded.</param>
public sealed record DocumentDto(
    Guid Id,
    string DocumentType,
    string OriginalFileName,
    long SizeBytes,
    string ContentType,
    UserRefDto UploadedBy,
    DateTimeOffset UploadedAt)
{
    /// <summary>Maps the read record field for field; the type becomes its member name.</summary>
    /// <param name="row">The read record.</param>
    /// <returns>The wire record.</returns>
    public static DocumentDto From(DocumentRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return new DocumentDto(
            row.Id,
            row.DocumentType.ToString(),
            row.OriginalFileName,
            row.SizeBytes,
            row.ContentType,
            UserRefDto.From(row.UploadedBy),
            row.UploadedAt);
    }
}
