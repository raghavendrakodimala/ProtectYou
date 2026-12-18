using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using ProtectYou.Application.Documents;
using ProtectYou.Infrastructure.Configuration;

namespace ProtectYou.Infrastructure.Documents;

/// <summary>
/// The local-disk adapter of <see cref="IDocumentStore"/> (design.md LLD-7 "Document storage", HLD-6.10, ADR-0005). Its
/// root is <see cref="DocumentsOptions.RootPath"/>, already expanded with <see cref="Environment.ExpandEnvironmentVariables"/>
/// and checked (and created) by <see cref="DocumentRootValidator"/> at start-up. Each file is stored as
/// <c>{yyyy}/{MM}/{documentId:N}</c> with no extension (DOM-26).
/// </summary>
/// <remarks>
/// Every member first matches the key against <see cref="KeyPattern"/> (culture-invariant, ASCII digits only, <c>\z</c>
/// so a trailing newline fails; SEC-19) and only then combines it with the root; the full path must start with the full
/// root plus a trailing directory separator (so <c>C:\docs2</c> is not under <c>C:\docs</c>), compared
/// <see cref="StringComparison.OrdinalIgnoreCase"/> on Windows and <see cref="StringComparison.Ordinal"/> elsewhere;
/// otherwise it throws (defence in depth, SEC-06, SEC-19). Stateless apart from the root, so one instance serves every
/// request. Exception messages are developer text and never name the key or a path.
/// </remarks>
public sealed partial class LocalDiskDocumentStore : IDocumentStore
{
    /// <summary>The storage-key pattern of LLD-7 (SEC-19).</summary>
    public const string KeyPattern = @"^[0-9]{4}/[0-9]{2}/[0-9a-f]{32}\z";

    private const int BufferSize = 81920;

    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private readonly string root;
    private readonly string rootWithSeparator;

    /// <summary>Roots the store at the configured, validated document root.</summary>
    /// <param name="options">The <c>Documents</c> options.</param>
    /// <exception cref="ArgumentException">The configured root is empty or not fully qualified.</exception>
    public LocalDiskDocumentStore(IOptions<DocumentsOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var configured = options.Value.RootPath;
        if (string.IsNullOrWhiteSpace(configured) || !Path.IsPathFullyQualified(configured))
        {
            throw new ArgumentException("The document root must be an absolute path.", nameof(options));
        }

        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(configured));
        rootWithSeparator = root + Path.DirectorySeparatorChar;
    }

    /// <inheritdoc />
    public Stream OpenWrite(string storageKey)
    {
        var path = Resolve(storageKey);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        // CreateNew: a stored file is never overwritten (DOM-26), and two writers can never share a key.
        return new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, FileOptions.Asynchronous);
    }

    /// <inheritdoc />
    public Stream OpenRead(string storageKey)
    {
        var path = Resolve(storageKey);
        return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
    }

    /// <inheritdoc />
    public void Delete(string storageKey)
    {
        // File.Delete does nothing when the file is missing, so a compensation delete can be repeated.
        File.Delete(Resolve(storageKey));
    }

    /// <inheritdoc />
    public IReadOnlyList<string> ListOlderThan(DateTimeOffset instant)
    {
        var cutOff = instant.UtcDateTime;
        var keys = new List<string>();

        // The root is opened first, non-recursively, with IgnoreInaccessible = false and moved once: a missing root throws
        // DirectoryNotFoundException and an unreadable root throws UnauthorizedAccessException, so a failed root is fatal
        // to the sweep, never a silent empty list (LLD-7 "Failure behaviour", "Root versus sub-folder").
        _ = Directory.EnumerateFileSystemEntries(root, "*", new EnumerationOptions { IgnoreInaccessible = false, RecurseSubdirectories = false }).Any();

        // Then the tree is enumerated recursively; a sub-folder that cannot be read is skipped. Reparse points (junctions,
        // symbolic links) are neither followed nor listed (SEC-06); hidden and system files are listed like any other, so
        // only the exact key pattern decides.
        var enumeration = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
            IgnoreInaccessible = true,
        };

        foreach (var file in new DirectoryInfo(root).EnumerateFiles("*", enumeration))
        {
            if (!file.FullName.StartsWith(rootWithSeparator, PathComparison))
            {
                continue;
            }

            var key = file.FullName[rootWithSeparator.Length..].Replace(Path.DirectorySeparatorChar, '/');
            if (!IsStorageKey(key))
            {
                continue;
            }

            if (file.LastWriteTimeUtc < cutOff)
            {
                keys.Add(key);
            }
        }

        return keys;
    }

    /// <summary>True when <paramref name="storageKey"/> matches the storage-key pattern exactly.</summary>
    /// <param name="storageKey">The candidate key.</param>
    /// <returns>Whether it is a storage key.</returns>
    public static bool IsStorageKey(string? storageKey) => storageKey is not null && StorageKeyRegex().IsMatch(storageKey);

    /// <summary>
    /// True when <paramref name="fullPath"/> starts with the full <paramref name="rootPath"/> plus a trailing directory
    /// separator, so a sibling folder that shares the root's name as a prefix (<c>C:\docs2</c> for <c>C:\docs</c>) and
    /// the root itself are not under it; compared case-insensitively on Windows and ordinally elsewhere (SEC-19).
    /// </summary>
    /// <param name="fullPath">A full path.</param>
    /// <param name="rootPath">The root folder, with or without a trailing separator.</param>
    /// <returns>Whether the path lies under the root.</returns>
    internal static bool IsUnderRoot(string fullPath, string rootPath)
    {
        var withSeparator = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootPath)) + Path.DirectorySeparatorChar;
        return fullPath.StartsWith(withSeparator, PathComparison);
    }

    [GeneratedRegex(KeyPattern, RegexOptions.CultureInvariant)]
    private static partial Regex StorageKeyRegex();

    /// <summary>Checks the key, then combines it with the root and checks that the result lies under the root.</summary>
    private string Resolve(string storageKey)
    {
        if (!IsStorageKey(storageKey))
        {
            throw new ArgumentException("The value is not a storage key.", nameof(storageKey));
        }

        var path = Path.GetFullPath(Path.Combine(root, storageKey));
        if (!IsUnderRoot(path, root))
        {
            throw new ArgumentException("The storage key does not resolve under the document root.", nameof(storageKey));
        }

        return path;
    }
}
