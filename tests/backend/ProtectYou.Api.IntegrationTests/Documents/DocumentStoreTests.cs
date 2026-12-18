using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using System.Security.Principal;
using Microsoft.Extensions.Options;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Infrastructure.Configuration;
using ProtectYou.Infrastructure.Documents;

namespace ProtectYou.Api.IntegrationTests.Documents;

/// <summary>
/// Task T7.02: <see cref="LocalDiskDocumentStore"/> (design.md LLD-7 "Document storage"; HLD-6.10; ADR-0005; DOM-26,
/// SEC-06, SEC-19). Every member checks the key against <c>^[0-9]{4}/[0-9]{2}/[0-9a-f]{32}\z</c> before it combines;
/// the combined path must lie under the root plus a trailing separator. Each test uses its own root under the temporary
/// folder; no host and no database.
/// </summary>
public sealed class DocumentStoreTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "protectyou-tests", Guid.NewGuid().ToString("N"));
    private readonly LocalDiskDocumentStore store;

    public DocumentStoreTests()
    {
        Directory.CreateDirectory(root);
        store = new LocalDiskDocumentStore(Options.Create(new DocumentsOptions { RootPath = root }));
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose() => TestFolders.DeleteTolerantly(root);

    /// <summary>Keys that are not storage keys: traversal, absolute, wrong shape, non-ASCII digits, trailing newline.</summary>
    public static TheoryData<string> InvalidKeys() =>
    [
        "../2026/01/0123456789abcdef0123456789abcdef",
        "2026/01/../../../outside",
        "2026/../../0123456789abcdef0123456789abcdef",
        "..\\..\\0123456789abcdef0123456789abcdef",
        "2026\\01\\0123456789abcdef0123456789abcdef",
        "/2026/01/0123456789abcdef0123456789abcdef",
        "C:/2026/01/0123456789abcdef0123456789abcdef",
        "2026/01/0123456789abcdef0123456789abcdef\n",
        "2026/01/0123456789abcdef0123456789abcdef/x",
        "2026/01/0123456789ABCDEF0123456789ABCDEF",
        "2026/01/0123456789abcdef0123456789abcde",
        "2026/1/0123456789abcdef0123456789abcdef",
        "\u0662\u0660\u0662\u0666/01/0123456789abcdef0123456789abcdef",
        "2026/01/0123456789abcdef0123456789abcdef.pdf",
        "",
        " 2026/01/0123456789abcdef0123456789abcdef",
    ];

    [Theory]
    [MemberData(nameof(InvalidKeys))]
    public void Every_member_refuses_a_key_that_is_not_a_storage_key(string key)
    {
        Assert.Throws<ArgumentException>(() => store.OpenWrite(key));
        Assert.Throws<ArgumentException>(() => store.OpenRead(key));
        Assert.Throws<ArgumentException>(() => store.Delete(key));
        Assert.Empty(Directory.EnumerateFileSystemEntries(root));
    }

    [Fact]
    public void A_null_key_is_refused()
    {
        Assert.ThrowsAny<ArgumentException>(() => store.OpenWrite(null!));
        Assert.ThrowsAny<ArgumentException>(() => store.OpenRead(null!));
        Assert.ThrowsAny<ArgumentException>(() => store.Delete(null!));
    }

    [Fact]
    public void A_sibling_folder_that_shares_the_root_as_a_prefix_is_not_under_the_root()
    {
        var sibling = root + "2";
        Assert.False(LocalDiskDocumentStore.IsUnderRoot(Path.Combine(sibling, "2026", "01", Key()), root));
        Assert.False(LocalDiskDocumentStore.IsUnderRoot(Path.GetFullPath(sibling), root));

        // The root itself is not under the root; a file below it is, with or without a trailing separator on the root.
        Assert.False(LocalDiskDocumentStore.IsUnderRoot(Path.GetFullPath(root), root));
        Assert.True(LocalDiskDocumentStore.IsUnderRoot(Path.Combine(root, "2026", "01", Key()), root));
        Assert.True(LocalDiskDocumentStore.IsUnderRoot(Path.Combine(root, "2026", "01", Key()), root + Path.DirectorySeparatorChar));
    }

    [Fact]
    public void The_case_rule_of_the_under_root_check_follows_the_operating_system()
    {
        var upper = Path.Combine(root.ToUpperInvariant(), "2026", "01", Key());
        Assert.Equal(OperatingSystem.IsWindows(), LocalDiskDocumentStore.IsUnderRoot(upper, root.ToLowerInvariant()));
    }

    [Fact]
    public void A_relative_or_empty_root_is_refused()
    {
        Assert.Throws<ArgumentException>(() => new LocalDiskDocumentStore(Options.Create(new DocumentsOptions { RootPath = "documents" })));
        Assert.Throws<ArgumentException>(() => new LocalDiskDocumentStore(Options.Create(new DocumentsOptions { RootPath = string.Empty })));
    }

    [Fact]
    public async Task A_file_is_written_under_its_key_without_extension_and_read_back()
    {
        var key = Key();
        byte[] content = [0x25, 0x50, 0x44, 0x46, 0x2D, 1, 2, 3];

        await using (var write = store.OpenWrite(key))
        {
            await write.WriteAsync(content, Cancellation);
        }

        var path = Path.Combine(root, key.Replace('/', Path.DirectorySeparatorChar));
        Assert.True(File.Exists(path));
        Assert.Equal(string.Empty, Path.GetExtension(path));

        await using var read = store.OpenRead(key);
        using var copy = new MemoryStream();
        await read.CopyToAsync(copy, Cancellation);
        Assert.Equal(content, copy.ToArray());
    }

    [Fact]
    public async Task A_stored_file_is_never_overwritten()
    {
        var key = Key();
        await using (var write = store.OpenWrite(key))
        {
            await write.WriteAsync(new byte[] { 1 }, Cancellation);
        }

        Assert.Throws<IOException>(() => store.OpenWrite(key));
        Assert.Equal(1, new FileInfo(Path.Combine(root, key)).Length);
    }

    [Fact]
    public async Task Delete_removes_the_file_keeps_the_folders_and_can_be_repeated()
    {
        var key = Key();
        await using (var write = store.OpenWrite(key))
        {
            await write.WriteAsync(new byte[] { 1 }, Cancellation);
        }

        store.Delete(key);
        store.Delete(key);

        Assert.False(File.Exists(Path.Combine(root, key)));
        Assert.True(Directory.Exists(Path.GetDirectoryName(Path.Combine(root, key))));
        Assert.Throws<FileNotFoundException>(() => store.OpenRead(key));
    }

    [Fact]
    public async Task ListOlderThan_lists_only_key_shaped_files_last_written_before_the_instant()
    {
        var old = Key();
        var young = Key();
        await WriteAsync(old);
        await WriteAsync(young);
        File.SetLastWriteTimeUtc(Path.Combine(root, old), DateTime.UtcNow.AddHours(-2));

        // A decoy name and a key-shaped name at the wrong depth are never listed.
        Directory.CreateDirectory(Path.Combine(root, "2026", "01"));
        var decoy = Path.Combine(root, "2026", "01", "notes.txt");
        await File.WriteAllTextAsync(decoy, "x", Cancellation);
        File.SetLastWriteTimeUtc(decoy, DateTime.UtcNow.AddHours(-2));
        var shallow = Path.Combine(root, "2026", Key()[8..]);
        await File.WriteAllTextAsync(shallow, "x", Cancellation);
        File.SetLastWriteTimeUtc(shallow, DateTime.UtcNow.AddHours(-2));

        var listed = store.ListOlderThan(DateTimeOffset.UtcNow.AddHours(-1));

        Assert.Equal([old], listed);
    }

    [Fact]
    public void ListOlderThan_on_a_missing_root_throws_instead_of_listing_nothing()
    {
        // A failed enumeration is fatal to the sweep (LLD-7 "Failure behaviour"), never a silent empty list.
        Directory.Delete(root, recursive: true);
        Assert.Throws<DirectoryNotFoundException>(() => store.ListOlderThan(DateTimeOffset.UtcNow));
    }

    private const string SkipReason = "The platform did not enforce the read denial on the folder (for example an elevated account).";

    [Fact]
    public async Task ListOlderThan_skips_an_unreadable_sub_folder_and_still_lists_the_readable_key()
    {
        var readable = Key();
        await WriteAsync(readable);
        File.SetLastWriteTimeUtc(Path.Combine(root, readable), DateTime.UtcNow.AddHours(-2));
        var locked = Path.Combine(root, "1999", "01");
        Directory.CreateDirectory(locked);

        IReadOnlyList<string> listed;
        var restore = DenyRead(locked);
        try
        {
            RequireDenied(locked);
            listed = store.ListOlderThan(DateTimeOffset.UtcNow.AddHours(-1));
        }
        finally
        {
            restore();
        }

        Assert.Equal([readable], listed);
    }

    [Fact]
    public void ListOlderThan_on_an_unreadable_root_throws_UnauthorizedAccessException()
    {
        var restore = DenyRead(root);
        try
        {
            RequireDenied(root);
            Assert.Throws<UnauthorizedAccessException>(() => store.ListOlderThan(DateTimeOffset.UtcNow));
        }
        finally
        {
            restore();
        }
    }

    /// <summary>Denies reading the folder's entries; returns the action that restores it. A failed deny throws.</summary>
    private static Action DenyRead(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            var sid = WindowsIdentity.GetCurrent().User!.Value;
            RunIcacls(path, "/deny", $"*{sid}:(OI)(CI)(RD)");
            return () => RunIcacls(path, "/remove:d", $"*{sid}");
        }

        return DenyReadUnix(path);
    }

    [UnsupportedOSPlatform("windows")]
    private static Action DenyReadUnix(string path)
    {
        var previous = File.GetUnixFileMode(path);
        File.SetUnixFileMode(path, UnixFileMode.None);
        return () => File.SetUnixFileMode(path, previous);
    }

    private static void RunIcacls(string path, string switchName, string argument)
    {
        var info = new ProcessStartInfo("icacls") { RedirectStandardOutput = true, RedirectStandardError = true };
        info.ArgumentList.Add(path);
        info.ArgumentList.Add(switchName);
        info.ArgumentList.Add(argument);
        using var process = Process.Start(info)!;
        process.StandardOutput.ReadToEnd();
        process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }

    /// <summary>Skips only when the deny succeeded yet the folder is still readable; a failed set-up never skips.</summary>
    private static void RequireDenied(string path)
    {
        try
        {
            _ = Directory.EnumerateFileSystemEntries(path).Any();
        }
        catch (UnauthorizedAccessException)
        {
            return;
        }

        Assert.Skip(SkipReason);
    }

    /// <summary>A new storage key, <c>{yyyy}/{MM}/{documentId:N}</c>.</summary>
    internal static string Key()
    {
        var now = DateTime.UtcNow;
        return string.Create(CultureInfo.InvariantCulture, $"{now:yyyy}/{now:MM}/{Guid.NewGuid():N}");
    }

    private async Task WriteAsync(string key)
    {
        await using var write = store.OpenWrite(key);
        await write.WriteAsync(new byte[] { 1 }, Cancellation);
    }
}
