using System.Collections.Frozen;

namespace ProtectYou.Domain.Documents;

/// <summary>
/// The fixed kind→MIME table (LLD-2.3, LLD-4, SAR-2-06(b), A-T2.16): one table that sets
/// <c>documents.content_type</c> and that <c>GetReferenceData</c> maps <c>AllowedFileKinds</c> through for
/// <c>ReferenceDataDto.AllowedContentTypes</c>. <see cref="DetectedFileKind.Unknown"/> has no entry.
/// </summary>
public static class FileKindContentTypes
{
    /// <summary>The content type of each accepted file kind (<c>Pdf</c>, <c>Jpeg</c>, <c>Png</c>).</summary>
    public static IReadOnlyDictionary<DetectedFileKind, string> Table { get; } =
        new Dictionary<DetectedFileKind, string>
        {
            [DetectedFileKind.Pdf] = "application/pdf",
            [DetectedFileKind.Jpeg] = "image/jpeg",
            [DetectedFileKind.Png] = "image/png",
        }.ToFrozenDictionary();

    /// <summary>The content type of <paramref name="kind"/>.</summary>
    /// <param name="kind">An accepted file kind.</param>
    /// <returns>The content type from <see cref="Table"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> has no entry (<c>Unknown</c> or undefined).</exception>
    public static string Of(DetectedFileKind kind) =>
        Table.TryGetValue(kind, out var contentType)
            ? contentType
            : throw new ArgumentOutOfRangeException(nameof(kind), kind, "The file kind has no content type.");
}
