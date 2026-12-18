namespace ProtectYou.Domain.Documents;

/// <summary>
/// Detects a file's kind from its leading bytes (LLD-2.3, LLD-7, FR-75, AC-44.x): PDF <c>25 50 44 46 2D</c>, JPEG
/// <c>FF D8 FF</c>, PNG <c>89 50 4E 47 0D 0A 1A 0A</c>; anything else, HEIC included, is
/// <see cref="DetectedFileKind.Unknown"/>. The client's content type and file extension are never consulted.
/// </summary>
public static class FileSignature
{
    /// <summary>
    /// The number of leading bytes the upload reader slices to detect a kind (LLD-7, code audit T2.16 item 4): the length of
    /// the longest signature (PNG). A shorter file is detected from the bytes it has; a file that is shorter than every
    /// signature it could match is <see cref="DetectedFileKind.Unknown"/>.
    /// </summary>
    public const int HeaderLength = 8;

    private static ReadOnlySpan<byte> Pdf => [0x25, 0x50, 0x44, 0x46, 0x2D];

    private static ReadOnlySpan<byte> Jpeg => [0xFF, 0xD8, 0xFF];

    private static ReadOnlySpan<byte> Png => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Detects the kind of a file from its first bytes.</summary>
    /// <param name="header">The file's first bytes (the first 8, LLD-7; fewer for a shorter file).</param>
    /// <returns>The detected kind; <see cref="DetectedFileKind.Unknown"/> when no signature matches.</returns>
    public static DetectedFileKind Detect(ReadOnlySpan<byte> header)
    {
        if (header.StartsWith(Pdf))
        {
            return DetectedFileKind.Pdf;
        }

        if (header.StartsWith(Jpeg))
        {
            return DetectedFileKind.Jpeg;
        }

        if (header.StartsWith(Png))
        {
            return DetectedFileKind.Png;
        }

        return DetectedFileKind.Unknown;
    }
}
