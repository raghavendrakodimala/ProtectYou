namespace ProtectYou.Domain.Documents;

/// <summary>File kind detected from the file's leading bytes (LLD-2.3, LLD-7).</summary>
public enum DetectedFileKind
{
    /// <summary>PDF.</summary>
    Pdf,

    /// <summary>JPEG.</summary>
    Jpeg,

    /// <summary>PNG.</summary>
    Png,

    /// <summary>Not a recognised kind.</summary>
    Unknown,
}
