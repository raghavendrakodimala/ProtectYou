using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Documents;

/// <summary>
/// The file rules of INV-39 (LLD-2.3, DOM-27, FR-75, EC-27): the detected kind must be one of the configured
/// <see cref="BusinessDefaultsSnapshot.AllowedFileKinds"/> (<c>DOCUMENT_TYPE_NOT_ALLOWED</c>), then the size must be at
/// most <see cref="BusinessDefaultsSnapshot.MaxDocumentBytes"/> (<c>DOCUMENT_TOO_LARGE</c>). Called before the first
/// write with the size so far, and again by <see cref="DocumentRecord.Create"/> with the final size (SQ-09).
/// </summary>
public static class DocumentFileRules
{
    /// <summary>Checks a file's kind and size.</summary>
    /// <param name="kind">The kind detected by <see cref="FileSignature.Detect"/>.</param>
    /// <param name="sizeBytes">The size in bytes (so far, or final).</param>
    /// <param name="d">The business defaults snapshot.</param>
    /// <returns>Null when allowed; otherwise the refusal.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="d"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="sizeBytes"/> is negative.</exception>
    public static DomainError? Check(DetectedFileKind kind, long sizeBytes, BusinessDefaultsSnapshot d)
    {
        ArgumentNullException.ThrowIfNull(d);
        ArgumentOutOfRangeException.ThrowIfNegative(sizeBytes);

        if (!IsAllowed(kind, d))
        {
            return DomainErrors.DocumentTypeNotAllowed();
        }

        if (sizeBytes > d.MaxDocumentBytes)
        {
            return DomainErrors.DocumentTooLarge();
        }

        return null;
    }

    /// <summary>
    /// Whether <paramref name="kind"/> is accepted: it has a content type (never <c>Unknown</c>) and its name is in the
    /// configured list (ordinal, as the codes are configured).
    /// </summary>
    private static bool IsAllowed(DetectedFileKind kind, BusinessDefaultsSnapshot d) =>
        FileKindContentTypes.Table.ContainsKey(kind)
        && d.AllowedFileKinds.Contains(kind.ToString(), StringComparer.Ordinal);
}
