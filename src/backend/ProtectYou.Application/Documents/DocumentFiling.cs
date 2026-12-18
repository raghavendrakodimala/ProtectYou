using System.Globalization;
using System.Security.Cryptography;
using ProtectYou.Domain.Documents;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Documents;

/// <summary>
/// Files uploaded documents and removes the files of a request that did not commit (design.md G-3, SQ-09, LLD-7).
/// <see cref="Discard"/> serves the pipeline's compensation deletes (R1-10); <see cref="HashOnlyAsync"/> and
/// <see cref="FileAsync"/> serve the upload use cases. Every compensation delete goes through <see cref="Discard"/>.
/// </summary>
/// <param name="store">The file store.</param>
/// <param name="defaults">The business defaults.</param>
/// <param name="time">The clock (the storage key's year, month and id).</param>
public sealed class DocumentFiling(IDocumentStore store, Common.IBusinessDefaults defaults, TimeProvider time)
{
    private const int CopyBufferBytes = 81920;
    private const int MaxFileNameLength = 255;
    private static ReadOnlySpan<char> PathSeparators => ['/', '\\'];

    private readonly IDocumentStore store = store ?? throw new ArgumentNullException(nameof(store));
    private readonly Common.IBusinessDefaults defaults = defaults ?? throw new ArgumentNullException(nameof(defaults));
    private readonly TimeProvider time = time ?? throw new ArgumentNullException(nameof(time));

    /// <summary>
    /// SQ-09 found-key branch: the SHA-256 of the whole stream, lowercase hexadecimal; nothing is written. Honours the
    /// request token.
    /// </summary>
    /// <param name="content">The file's content.</param>
    /// <param name="ct">The request token.</param>
    /// <returns>The hash.</returns>
    public async Task<string> HashOnlyAsync(Stream content, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(content);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(content, ct));
    }

    /// <summary>
    /// Detects the kind from the first <see cref="FileSignature.HeaderLength"/> bytes, refuses before any write when the
    /// kind is not allowed, then streams to a new file while counting bytes and hashing; at
    /// <c>MaxDocumentBytes + 1</c> bytes it stops, deletes the file and refuses. On cancellation or any other exception
    /// while streaming it deletes the file (no token) and rethrows (G-3, SQ-09, R8-1).
    /// </summary>
    /// <param name="content">The file's content.</param>
    /// <param name="originalFileName">The name as uploaded; normalised here (SEC-08).</param>
    /// <param name="ct">The request token.</param>
    /// <returns>The filed file, or <c>DOCUMENT_TYPE_NOT_ALLOWED</c> / <c>DOCUMENT_TOO_LARGE</c>.</returns>
    public async Task<Result<FiledFile>> FileAsync(Stream content, string? originalFileName, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(content);

        var snapshot = defaults.Current;
        var header = new byte[FileSignature.HeaderLength];
        var headerLength = await content.ReadAtLeastAsync(header, FileSignature.HeaderLength, throwOnEndOfStream: false, ct);
        var kind = FileSignature.Detect(header.AsSpan(0, headerLength));
        if (DocumentFileRules.Check(kind, 0, snapshot) is { } refusal)
        {
            return Result<FiledFile>.Failure(refusal);
        }

        var now = time.GetUtcNow();
        var key = string.Create(
            CultureInfo.InvariantCulture,
            $"{now.Year:D4}/{now.Month:D2}/{Guid.CreateVersion7(now):N}");

        var output = store.OpenWrite(key);
        try
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await output.WriteAsync(header.AsMemory(0, headerLength), ct);
            hash.AppendData(header.AsSpan(0, headerLength));
            long size = headerLength;

            var limit = snapshot.MaxDocumentBytes + 1;
            var buffer = new byte[CopyBufferBytes];
            while (size < limit)
            {
                var want = (int)Math.Min(buffer.Length, limit - size);
                var read = await content.ReadAsync(buffer.AsMemory(0, want), ct);
                if (read == 0)
                {
                    break;
                }

                await output.WriteAsync(buffer.AsMemory(0, read), ct);
                hash.AppendData(buffer.AsSpan(0, read));
                size += read;
            }

            await output.DisposeAsync();
            if (DocumentFileRules.Check(kind, size, snapshot) is { } tooLarge)
            {
                Discard([key]);
                return Result<FiledFile>.Failure(tooLarge);
            }

            var facts = new FileFacts(NormalizeFileName(originalFileName, kind), size, kind, key);
            return Result<FiledFile>.Success(new FiledFile(facts, Convert.ToHexStringLower(hash.GetHashAndReset())));
        }
        catch
        {
            await output.DisposeAsync();
            Discard([key]);
            throw;
        }
    }

    /// <summary>Deletes the files, best effort; the orphan sweep is the backstop.</summary>
    /// <param name="storageKeys">The keys to delete.</param>
    public void Discard(IEnumerable<string> storageKeys)
    {
        ArgumentNullException.ThrowIfNull(storageKeys);
        foreach (var key in storageKeys)
        {
            try
            {
                store.Delete(key);
            }
            catch (IOException)
            {
                // Best effort: the orphan sweep removes what is left.
            }
            catch (UnauthorizedAccessException)
            {
                // Best effort: the orphan sweep removes what is left.
            }
        }
    }

    /// <summary>
    /// SEC-08: keeps the last path segment (split on <c>/</c> and <c>\</c>), removes control characters, trims, caps at 255
    /// characters (never splitting a surrogate pair), and uses <c>document.{ext}</c> (ext from the detected kind) when
    /// nothing is left. The name is personal data: never logged.
    /// </summary>
    private static string NormalizeFileName(string? name, DetectedFileKind kind)
    {
        var segment = (name ?? string.Empty)[((name ?? string.Empty).LastIndexOfAny(PathSeparators) + 1)..];
        var cleaned = string.Concat(segment.Where(static c => !char.IsControl(c))).Trim();
        if (cleaned.Length > MaxFileNameLength)
        {
            var cut = char.IsHighSurrogate(cleaned[MaxFileNameLength - 1]) ? MaxFileNameLength - 1 : MaxFileNameLength;
            cleaned = cleaned[..cut];
        }

        return cleaned.Length > 0 ? cleaned : "document." + ExtensionOf(kind);
    }

    private static string ExtensionOf(DetectedFileKind kind) => kind switch
    {
        DetectedFileKind.Pdf => "pdf",
        DetectedFileKind.Jpeg => "jpg",
        DetectedFileKind.Png => "png",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "A stored file has a detected kind."),
    };
}
