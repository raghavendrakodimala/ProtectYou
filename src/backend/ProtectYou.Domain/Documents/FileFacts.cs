namespace ProtectYou.Domain.Documents;

/// <summary>
/// The facts of a file written to the document store, handed to <see cref="DocumentRecord.Create"/> (LLD-2.3,
/// A-T2.16). A P4 data carrier without invariants: the name arrives already normalised by the Api (SEC-08), and the
/// content type is not a member because it is derived from <see cref="Kind"/> through
/// <see cref="FileKindContentTypes"/>.
/// </summary>
/// <param name="OriginalFileName">The normalised file name as uploaded.</param>
/// <param name="SizeBytes">The file size in bytes.</param>
/// <param name="Kind">The kind detected from the file's leading bytes (<see cref="FileSignature.Detect"/>).</param>
/// <param name="StorageKey">The key the file was written under.</param>
public sealed record FileFacts(string OriginalFileName, long SizeBytes, DetectedFileKind Kind, string StorageKey);
