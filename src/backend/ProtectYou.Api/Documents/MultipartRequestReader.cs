using System.Diagnostics.CodeAnalysis;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;
using ProtectYou.Api.Common;
using ProtectYou.Domain.Documents;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.Documents;

/// <summary>
/// Reads the E40 multipart body as a stream, with no form binding and no buffering to disk (LLD-7 "Streaming upload",
/// SEC-05). Field order is <c>documentType</c>, <c>confirmedClaimNumber</c>, then the one <c>file</c> section. It returns
/// as soon as the file section starts, so the file streams straight to the use case; a section after the file is caught
/// when the file's stream ends (see <see cref="GuardedFileStream"/>). Every refusal is a <see cref="FieldError"/> with a
/// <see cref="ValidationRules"/> token, never text (H52), and never names a submitted value (SEC-11).
/// </summary>
public static class MultipartRequestReader
{
    /// <summary>The <c>documentType</c> field.</summary>
    public const string DocumentTypeField = "documentType";

    /// <summary>The <c>confirmedClaimNumber</c> field.</summary>
    public const string ConfirmedClaimNumberField = "confirmedClaimNumber";

    /// <summary>The <c>file</c> section.</summary>
    public const string FileField = "file";

    /// <summary>The field a refusal names when the body as a whole is wrong.</summary>
    public const string BodyField = "body";

    /// <summary>The cap of one non-file field, in bytes (LLD-7: covers 4,000 characters in UTF-8).</summary>
    public const int MaxFieldBytes = 16 * 1024;

    private const string FormDataMediaType = "multipart/form-data";

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>
    /// Reads the fields and opens the file section.
    /// </summary>
    /// <param name="request">The request; its body is read as <c>multipart/form-data</c>.</param>
    /// <param name="defaults">The business defaults (the configured document types).</param>
    /// <param name="ct">The request token.</param>
    /// <returns>The parts, or the 400 refusal.</returns>
    public static async Task<Result<UploadParts>> ReadAsync(HttpRequest request, BusinessDefaultsSnapshot defaults, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(defaults);

        // A missing or malformed content type, or a boundary over the reader's length limit (default kept, LLD-7).
        if (!TryOpenReader(request, out var reader))
        {
            return Refuse(BodyField, ValidationRules.Invalid);
        }

        DocumentType? type = null;
        string? confirmed = null;
        try
        {
            while (await reader.ReadNextSectionAsync(ct) is { } section)
            {
                if (!ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var disposition)
                    || !disposition.IsFormDisposition() && !disposition.IsFileDisposition()
                    || HeaderUtilities.RemoveQuotes(disposition.Name).Value is not { } name)
                {
                    return Refuse(BodyField, ValidationRules.Invalid);
                }

                if (disposition.IsFileDisposition())
                {
                    if (!string.Equals(name, FileField, StringComparison.Ordinal))
                    {
                        return Refuse(BodyField, ValidationRules.Unexpected);
                    }

                    // R1-1: the type is checked before anything else; the confirmation must be present with a file (SEC-20).
                    if (type is null)
                    {
                        return Refuse(DocumentTypeField, ValidationRules.Required);
                    }

                    if (confirmed is null)
                    {
                        return Refuse(ConfirmedClaimNumberField, ValidationRules.Required);
                    }

                    var fileName = FileNameOf(disposition);
                    return Result<UploadParts>.Success(
                        new UploadParts(type.Value, confirmed, fileName, new GuardedFileStream(section.Body, reader)));
                }

                switch (name)
                {
                    case DocumentTypeField:
                        if (type is not null)
                        {
                            return Refuse(DocumentTypeField, ValidationRules.Unexpected);
                        }

                        var typeText = await ReadFieldAsync(section, ct);
                        if (typeText is null)
                        {
                            return Refuse(DocumentTypeField, ValidationRules.TooLong);
                        }

                        if (typeText.Length == 0)
                        {
                            return Refuse(DocumentTypeField, ValidationRules.Required);
                        }

                        if (ConfiguredType(typeText, defaults) is not { } parsed)
                        {
                            return Refuse(DocumentTypeField, ValidationRules.Invalid);
                        }

                        type = parsed;
                        break;
                    case ConfirmedClaimNumberField:
                        if (confirmed is not null)
                        {
                            return Refuse(ConfirmedClaimNumberField, ValidationRules.Unexpected);
                        }

                        confirmed = await ReadFieldAsync(section, ct);
                        if (confirmed is null)
                        {
                            return Refuse(ConfirmedClaimNumberField, ValidationRules.TooLong);
                        }

                        break;
                    default:
                        return Refuse(BodyField, ValidationRules.Unexpected);
                }
            }
        }
        catch (InvalidDataException)
        {
            // A truncated or ill-formed multipart framing, or a section header over the reader's limit.
            return Refuse(BodyField, ValidationRules.Invalid);
        }
        catch (DecoderFallbackException)
        {
            return Refuse(BodyField, ValidationRules.Invalid);
        }

        // The body ended without a file section: a missing type is reported first (R1-1).
        return type is null
            ? Refuse(DocumentTypeField, ValidationRules.Required)
            : Refuse(FileField, ValidationRules.Required);
    }

    /// <summary>The validation refusal of a <see cref="MalformedUploadException"/> or a reader refusal.</summary>
    /// <param name="field">The wire field.</param>
    /// <param name="rule">The rule token.</param>
    /// <returns>The 400 error.</returns>
    public static DomainError ValidationError(string field, string rule) =>
        ApiErrors.ValidationFailed([new FieldError(field, rule)]);

    private static Result<UploadParts> Refuse(string field, string rule) =>
        Result<UploadParts>.Failure(ValidationError(field, rule));

    /// <summary>Opens the multipart reader over the request body.</summary>
    /// <param name="request">The request.</param>
    /// <param name="reader">The reader when the request is <c>multipart/form-data</c> with a usable boundary.</param>
    /// <returns>False when the content type is not multipart form data, has no boundary, or the boundary is too long.</returns>
    internal static bool TryOpenReader(HttpRequest request, [NotNullWhen(true)] out MultipartReader? reader)
    {
        reader = null;
        if (!MediaTypeHeaderValue.TryParse(request.ContentType, out var mediaType)
            || !mediaType.MediaType.Equals(FormDataMediaType, StringComparison.OrdinalIgnoreCase)
            || HeaderUtilities.RemoveQuotes(mediaType.Boundary).Value is not { Length: > 0 } boundary)
        {
            return false;
        }

        try
        {
            reader = new MultipartReader(boundary, request.Body);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /// <summary>The file name of a file section, preferring the extended <c>filename*</c>.</summary>
    /// <param name="disposition">The section's content disposition.</param>
    /// <returns>The file name as uploaded, or null.</returns>
    internal static string? FileNameOf(ContentDispositionHeaderValue disposition) =>
        HeaderUtilities.RemoveQuotes(disposition.FileNameStar.HasValue ? disposition.FileNameStar : disposition.FileName).Value;

    // The type must be a defined member written exactly as configured (ordinal; no numbers, no case folding).
    internal static DocumentType? ConfiguredType(string text, BusinessDefaultsSnapshot defaults) =>
        defaults.DocumentTypes.Contains(text, StringComparer.Ordinal)
        && Enum.TryParse<DocumentType>(text, ignoreCase: false, out var type)
        && Enum.IsDefined(type)
        && string.Equals(type.ToString(), text, StringComparison.Ordinal)
            ? type
            : null;

    // Reads one text field up to the cap; null when it is longer.
    internal static async Task<string?> ReadFieldAsync(MultipartSection section, CancellationToken ct)
    {
        var buffer = new byte[MaxFieldBytes + 1];
        var read = await section.Body.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, ct);
        return read > MaxFieldBytes ? null : StrictUtf8.GetString(buffer, 0, read);
    }
}

/// <summary>What the reader hands the endpoint once the file section starts.</summary>
/// <param name="Type">The configured document type.</param>
/// <param name="ConfirmedClaimNumber">The <c>confirmedClaimNumber</c> field as received (may be empty).</param>
/// <param name="FileName">The file name as uploaded, or null.</param>
/// <param name="File">The file's content as a forward-only stream that watches for a section after the file.</param>
public sealed record UploadParts(DocumentType Type, string ConfirmedClaimNumber, string? FileName, Stream File);

/// <summary>
/// The file section's body as a forward-only, read-only stream. When the file ends it reads the next section header: any
/// further section (a field after the file, or a second file) throws <see cref="MalformedUploadException"/> while the use
/// case is still streaming, so the partly written file is deleted and nothing commits (LLD-7 "field after file → 400").
/// </summary>
internal sealed class GuardedFileStream(Stream inner, MultipartReader reader) : Stream
{
    private bool ended;

    /// <inheritdoc />
    public override bool CanRead => true;

    /// <inheritdoc />
    public override bool CanSeek => false;

    /// <inheritdoc />
    public override bool CanWrite => false;

    /// <inheritdoc />
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc />
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <inheritdoc />
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var read = await inner.ReadAsync(buffer, cancellationToken);
        if (read == 0 && !ended && !buffer.IsEmpty)
        {
            ended = true;
            try
            {
                if (await reader.ReadNextSectionAsync(cancellationToken) is not null)
                {
                    throw new MalformedUploadException(MultipartRequestReader.BodyField, ValidationRules.Unexpected);
                }
            }
            catch (InvalidDataException)
            {
                throw new MalformedUploadException(MultipartRequestReader.BodyField, ValidationRules.Invalid);
            }
        }

        return read;
    }

    /// <inheritdoc />
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc />
    public override void Flush()
    {
    }

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc />
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
