namespace ProtectYou.Application.Documents;

/// <summary>
/// Port to the document file store (design.md LLD-7 "Document storage", HLD-6.10, ADR-0005; DOM-26, DOM-28, SEC-06,
/// SEC-19). Implemented in Infrastructure by <c>LocalDiskDocumentStore</c>. A storage key is
/// <c>{yyyy}/{MM}/{documentId:N}</c> and must match <c>^[0-9]{4}/[0-9]{2}/[0-9a-f]{32}\z</c>; every member checks it
/// before touching the store and throws <see cref="ArgumentException"/> when it does not match or does not resolve
/// under the root. Keys are server-generated; the original file name is stored only in the document row.
/// </summary>
public interface IDocumentStore
{
    /// <summary>
    /// Opens a new, empty file under <paramref name="storageKey"/> for writing. A file is never overwritten (DOM-26): an
    /// existing file under the key throws <see cref="IOException"/>. The caller disposes the stream, and deletes the
    /// file with <see cref="Delete"/> when the write or the commit fails (write-then-commit, HLD-6.10).
    /// </summary>
    /// <param name="storageKey">The storage key.</param>
    /// <returns>A writable stream positioned at the start of the new file.</returns>
    /// <exception cref="ArgumentException">The key is not a storage key, or does not resolve under the root.</exception>
    /// <exception cref="IOException">A file already exists under the key, or the file cannot be created.</exception>
    Stream OpenWrite(string storageKey);

    /// <summary>Opens the file under <paramref name="storageKey"/> for reading.</summary>
    /// <param name="storageKey">The storage key.</param>
    /// <returns>A readable stream positioned at the start of the file; the caller disposes it.</returns>
    /// <exception cref="ArgumentException">The key is not a storage key, or does not resolve under the root.</exception>
    /// <exception cref="FileNotFoundException">No file exists under the key.</exception>
    Stream OpenRead(string storageKey);

    /// <summary>
    /// Deletes the file under <paramref name="storageKey"/>; nothing happens when there is none, so a compensation delete
    /// can always be repeated. Folders are never deleted.
    /// </summary>
    /// <param name="storageKey">The storage key.</param>
    /// <exception cref="ArgumentException">The key is not a storage key, or does not resolve under the root.</exception>
    void Delete(string storageKey);

    /// <summary>
    /// The storage keys of the files last written before <paramref name="instant"/>: only files whose root-relative path
    /// (with <c>/</c> separators) matches the storage-key pattern exactly, never through a junction or symbolic link
    /// (reparse points are neither followed nor listed; SEC-06). Used by the orphan sweep.
    /// </summary>
    /// <param name="instant">The cut-off; files last written at or after it are not listed.</param>
    /// <returns>The keys, in no particular order.</returns>
    /// <exception cref="DirectoryNotFoundException">The root does not exist (fatal to the sweep).</exception>
    /// <exception cref="IOException">The root cannot be enumerated (fatal to the sweep); a sub-folder that cannot be read is skipped.</exception>
    /// <exception cref="UnauthorizedAccessException">The root may not be read.</exception>
    IReadOnlyList<string> ListOlderThan(DateTimeOffset instant);
}
