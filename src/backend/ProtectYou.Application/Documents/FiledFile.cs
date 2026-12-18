using ProtectYou.Domain.Documents;

namespace ProtectYou.Application.Documents;

/// <summary>
/// A file written to the document store (design.md G-3): the facts <see cref="DocumentRecord.Create"/> takes, with the
/// file's SHA-256 for the multipart fingerprint. A P4 data carrier.
/// </summary>
/// <param name="Facts">The file facts; <see cref="FileFacts.OriginalFileName"/> is already normalised (LLD-7, SEC-08).</param>
/// <param name="Sha256">The SHA-256 of the whole file, 64 lowercase hexadecimal characters.</param>
public sealed record FiledFile(FileFacts Facts, string Sha256);
