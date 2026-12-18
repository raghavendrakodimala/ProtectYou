using System.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Api.IntegrationTests.Persistence;
using ProtectYou.Application.Documents;
using ProtectYou.Infrastructure.Documents;
using ProtectYou.Infrastructure.Seeding;

namespace ProtectYou.Api.IntegrationTests.Documents;

/// <summary>
/// Task T7.02: <see cref="OrphanFileSweeper"/> (design.md LLD-7 "Sweep"; HLD-6.10; ADR-0005; DOM-28; SEC-06, SEC-19;
/// QH54-03, QH54-07). It deletes files older than one hour with no <c>documents</c> row; reparse points are neither
/// followed nor deleted, only exact key-shaped root-relative paths are candidates, and folders are never deleted. Each
/// sweep logs <c>DocumentLog.OrphanSweepCompleted</c> (4000, <c>Information</c>) once, with the deleted and skipped counts only. The sweeps
/// run on the host's own per-factory document root against <c>protectyou_test</c>.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class OrphanSweepTests(TestDatabase database)
{
    private const int OrphanSweepCompleted = 4000;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_sweep_deletes_only_an_old_orphan_and_every_decoy_survives()
    {
        await using var root = new WorkbenchFactory(database);
        var logs = new CapturingLoggerProvider();
        await using var factory = WithLogs(root, logs);
        var documents = DocumentsRoot(factory, root);
        var outside = Path.Combine(Path.GetTempPath(), "protectyou-tests", Guid.NewGuid().ToString("N"));

        try
        {
            // Positive control: a key-shaped file at the right depth, backdated, with no row, is deleted in the same run.
            var orphan = DocumentStoreTests.Key();
            var orphanPath = Old(WriteFile(documents, orphan));

            // Every survivor is backdated past the one-hour age, so it survives because of the safety rules, not its age
            // (LLD-7 "Sweep", review R1-3): a decoy name, and a key-shaped name at the wrong depth (too shallow, too deep).
            var decoy = Old(WriteFile(documents, "2026/01/0123456789abcdef0123456789abcdef.pdf"));
            var shallow = Old(WriteFile(documents, "2026/0123456789abcdef0123456789abcdef"));
            var deep = Old(WriteFile(documents, "2026/01/02/0123456789abcdef0123456789abcdef"));
            var survivors = new List<string> { decoy, shallow, deep };

            // A key-shaped name with a trailing newline: a valid file name on Linux only.
            if (!OperatingSystem.IsWindows())
            {
                survivors.Add(Old(WriteFile(documents, "2026/01/0123456789abcdef0123456789abcdef\n")));
            }

            // A link inside the root to an outside folder holding a key-shaped file: <root>/1999 -> <outside>, so
            // <root>/1999/01/<id> would be an exact key if the link were followed.
            var outsideFile = Old(WriteFile(outside, "01/" + Guid.NewGuid().ToString("N")));
            var link = await CreateDirectoryLinkAsync(Path.Combine(documents, "1999"), outside);
            Assert.True(link.Attributes.HasFlag(FileAttributes.ReparsePoint), "The link entry is not a reparse point.");
            survivors.Add(outsideFile);

            int deleted;
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                deleted = await scope.ServiceProvider.GetRequiredService<OrphanFileSweeper>().SweepAsync(Cancellation);
            }

            Assert.Equal(1, deleted);
            Assert.False(File.Exists(orphanPath));
            Assert.All(survivors, path => Assert.True(File.Exists(path), "A file that is not an old orphan was deleted."));

            // Folders are never deleted: the emptied orphan folder, and the link itself, remain.
            Assert.True(Directory.Exists(Path.GetDirectoryName(orphanPath)));
            link.Refresh();
            Assert.True(link.Exists);
            Assert.NotNull(link.LinkTarget);

            AssertSweepLoggedOnce(logs, deleted: 1, skipped: 0, documents, orphan);
        }
        finally
        {
            // The link goes first, so deleting the root never reaches the outside folder through it.
            var linkPath = Path.Combine(documents, "1999");
            if (Directory.Exists(linkPath))
            {
                Directory.Delete(linkPath);
            }

            TestFolders.DeleteTolerantly(outside);
        }
    }

    [Fact]
    public async Task An_old_file_with_a_documents_row_survives()
    {
        await using var factory = new WorkbenchFactory(database);
        var documents = DocumentsRoot(factory, factory);
        var scenario = await PersistenceScenario.CreateAsync(factory.Services);
        var number = await scenario.LodgeAsync(ClaimStage.Lodged);

        var kept = DocumentStoreTests.Key();
        var keptPath = Old(WriteFile(documents, kept));
        var orphanPath = Old(WriteFile(documents, DocumentStoreTests.Key()));

        await using (var connection = await database.OpenConnectionAsync())
        {
            var inserted = await TestDatabase.ExecuteAsync(
                connection,
                null,
                "insert into documents.documents (id, claim_id, document_type, original_file_name, size_bytes, content_type, storage_key, uploaded_by, uploaded_at) "
                + "select @id, c.id, 'Photo', 'photo.png', 1, 'image/png', @key, @user, now() from claims.claims c where c.claim_number = @number",
                ("id", (object?)Guid.CreateVersion7()),
                ("key", kept),
                ("user", scenario.Adjuster.UserId),
                ("number", number.Value));
            Assert.Equal(1, inserted);
        }

        int deleted;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            deleted = await scope.ServiceProvider.GetRequiredService<OrphanFileSweeper>().SweepAsync(Cancellation);
        }

        Assert.Equal(1, deleted);
        Assert.True(File.Exists(keptPath));
        Assert.False(File.Exists(orphanPath));
    }

    [Fact]
    public async Task Reseed_runs_the_sweep_after_the_seed()
    {
        await using var root = new WorkbenchFactory(database);
        var logs = new CapturingLoggerProvider();
        await using var factory = WithLogs(root, logs);
        var documents = DocumentsRoot(factory, root);
        var orphan = DocumentStoreTests.Key();
        var orphanPath = Old(WriteFile(documents, orphan));
        var youngPath = WriteFile(documents, DocumentStoreTests.Key());

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ReseedCommand>().RunAsync(Cancellation);
        }

        Assert.False(File.Exists(orphanPath));
        Assert.True(File.Exists(youngPath));
        AssertSweepLoggedOnce(logs, deleted: 1, skipped: 0, documents, orphan);
    }

    [Fact]
    public async Task An_empty_root_is_swept_without_contacting_the_database()
    {
        // The parameterless factory's connection is unreachable (Port=1): a sweep with no candidate never opens it.
        await using var root = new WorkbenchFactory();
        await using var factory = root.WithWebHostBuilder(b =>
            b.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Workbench"] = ApiProcessRunner.DummyConnection,
                ["Demo:Password"] = ApiProcessRunner.DummyDemoPassword,
            })));

        await using var scope = factory.Services.CreateAsyncScope();
        Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<OrphanFileSweeper>().SweepAsync(Cancellation));
    }

    /// <summary>
    /// Makes a directory link with <see cref="Directory.CreateSymbolicLink"/> (LLD-7 "Windows fallback", SEC-19). On
    /// Windows without the symbolic-link privilege (no Developer Mode, not elevated) that throws, and the test makes an
    /// NTFS junction with <c>cmd /c mklink /J</c> instead (test-owned temporary paths), which needs no privilege and is a
    /// reparse point too. On Linux only <see cref="Directory.CreateSymbolicLink"/> is used. The caller asserts the
    /// reparse-point attribute before sweeping and fails if it is missing; nothing is skipped.
    /// </summary>
    private static async Task<DirectoryInfo> CreateDirectoryLinkAsync(string path, string target)
    {
        try
        {
            return (DirectoryInfo)Directory.CreateSymbolicLink(path, target);
        }
        catch (Exception exception) when (OperatingSystem.IsWindows() && exception is IOException or UnauthorizedAccessException)
        {
            var start = new ProcessStartInfo("cmd.exe")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            start.ArgumentList.Add("/c");
            start.ArgumentList.Add("mklink");
            start.ArgumentList.Add("/J");
            start.ArgumentList.Add(path);
            start.ArgumentList.Add(target);
            using var process = Process.Start(start)!;
            await process.WaitForExitAsync(Cancellation);
            Assert.Equal(0, process.ExitCode);
            return new DirectoryInfo(path);
        }
    }

    /// <summary>
    /// LLD-7 "Failure behaviour": a per-file <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> from a
    /// delete leaves that file for the next sweep, is not counted as deleted, and the sweep goes on. A decorator over the
    /// real store, not a real file lock, so both operating systems fail the same way.
    /// </summary>
    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    public async Task A_per_file_delete_failure_is_skipped_and_the_sweep_goes_on(Type exceptionType)
    {
        await using var root = new WorkbenchFactory(database);
        var logs = new CapturingLoggerProvider();
        string? lockedKey = null;
        await using var factory = root.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
        {
            services.AddLogging(logging => logging.AddProvider(logs));
            services.AddSingleton<IDocumentStore>(provider => new FailingDeleteStore(
                ActivatorUtilities.CreateInstance<LocalDiskDocumentStore>(provider),
                key => key == lockedKey,
                () => (Exception)Activator.CreateInstance(exceptionType, "Simulated delete failure.")!));
        }));
        var documents = DocumentsRoot(factory, root);

        var locked = DocumentStoreTests.Key();
        lockedKey = locked;
        var lockedPath = Old(WriteFile(documents, locked));
        var otherPath = Old(WriteFile(documents, DocumentStoreTests.Key()));

        int deleted;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            deleted = await scope.ServiceProvider.GetRequiredService<OrphanFileSweeper>().SweepAsync(Cancellation);
        }

        Assert.Equal(1, deleted);
        Assert.False(File.Exists(otherPath));
        Assert.True(File.Exists(lockedPath));
        AssertSweepLoggedOnce(logs, deleted: 1, skipped: 1, documents, locked);
    }

    [Fact]
    public async Task A_failing_row_query_is_fatal_to_the_sweep()
    {
        // LLD-7 "Failure behaviour": with a candidate, the row query runs; on the unreachable Port=1 connection it fails,
        // and the failure propagates. Nothing is deleted and nothing is logged as completed.
        await using var root = new WorkbenchFactory();
        var logs = new CapturingLoggerProvider();
        await using var factory = WithLogs(root, logs).WithWebHostBuilder(b =>
            b.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Workbench"] = ApiProcessRunner.DummyConnection,
                ["Demo:Password"] = ApiProcessRunner.DummyDemoPassword,
            })));
        var documents = DocumentsRoot(factory, root);
        var orphanPath = Old(WriteFile(documents, DocumentStoreTests.Key()));

        await using var scope = factory.Services.CreateAsyncScope();
        var sweeper = scope.ServiceProvider.GetRequiredService<OrphanFileSweeper>();
        await Assert.ThrowsAnyAsync<Exception>(() => sweeper.SweepAsync(Cancellation));

        Assert.True(File.Exists(orphanPath));
        Assert.DoesNotContain(logs.Entries, e => e.EventId.Id == OrphanSweepCompleted);
    }

    [Fact]
    public async Task A_root_that_cannot_be_enumerated_is_fatal_to_the_sweep()
    {
        await using var factory = new WorkbenchFactory(database);
        var documents = DocumentsRoot(factory, factory);

        // Resolved first: reading the options runs DocumentRootValidator, which would create the root again.
        await using var scope = factory.Services.CreateAsyncScope();
        var sweeper = scope.ServiceProvider.GetRequiredService<OrphanFileSweeper>();
        Directory.Delete(documents, recursive: true);
        await Assert.ThrowsAsync<DirectoryNotFoundException>(() => sweeper.SweepAsync(Cancellation));
    }

    private static WebApplicationFactory<Program> WithLogs(WorkbenchFactory root, CapturingLoggerProvider logs) =>
        root.WithWebHostBuilder(b => b.ConfigureTestServices(services => services.AddLogging(logging => logging.AddProvider(logs))));

    /// <summary>The factory's document root, created by the host's root validator when the host is built.</summary>
    private static string DocumentsRoot(WebApplicationFactory<Program> factory, WorkbenchFactory root)
    {
        _ = factory.Services;
        Assert.True(Directory.Exists(root.DocumentsRoot));
        return root.DocumentsRoot;
    }

    private static string WriteFile(string folder, string relative)
    {
        var path = Path.Combine(folder, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, [1]);
        return path;
    }

    /// <summary>Makes the file two hours old, past the sweep's one-hour minimum age.</summary>
    private static string Old(string path)
    {
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow - OrphanFileSweeper.MinimumAge - TimeSpan.FromHours(1));
        return path;
    }

    private static void AssertSweepLoggedOnce(CapturingLoggerProvider logs, int deleted, int skipped, string documents, string key)
    {
        var entry = Assert.Single(logs.Entries, e => e.EventId.Id == OrphanSweepCompleted);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Equal($"Orphan sweep completed: {deleted} deleted, {skipped} left for the next sweep", entry.Message);
        Assert.All(entry.State.Where(p => p.Key != "{OriginalFormat}"), p => Assert.IsType<int>(p.Value));

        // No file name, storage key or path in any entry of the sweep.
        Assert.DoesNotContain(logs.Entries, e => e.Message.Contains(key[8..], StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(logs.Entries, e => e.Message.Contains(documents, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A test decorator whose <see cref="Delete"/> throws for the chosen keys and otherwise forwards.</summary>
    private sealed class FailingDeleteStore(IDocumentStore inner, Func<string, bool> fails, Func<Exception> failure) : IDocumentStore
    {
        public Stream OpenWrite(string storageKey) => inner.OpenWrite(storageKey);

        public Stream OpenRead(string storageKey) => inner.OpenRead(storageKey);

        public void Delete(string storageKey)
        {
            if (fails(storageKey))
            {
                throw failure();
            }

            inner.Delete(storageKey);
        }

        public IReadOnlyList<string> ListOlderThan(DateTimeOffset instant) => inner.ListOlderThan(instant);
    }
}
