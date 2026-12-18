using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ProtectYou.Application.Documents;
using ProtectYou.Domain.Documents;
using ProtectYou.Infrastructure.Logging;
using ProtectYou.Infrastructure.Persistence;

namespace ProtectYou.Infrastructure.Documents;

/// <summary>
/// Deletes document files that have no <c>documents</c> row (design.md LLD-7 "Sweep", HLD-6.10, ADR-0005; DOM-28,
/// NFR-07): files left by a write-then-commit failure. Runs once at start-up, last in the Security step-4b
/// <c>Seeding:SeedOnStart</c> block (seed, purge, sweep), and from the <c>reseed</c> work after the seed commits,
/// sequentially (LLD-H54 "Parallelism"). Scoped, on the scope's <see cref="WorkbenchDbContext"/>.
/// </summary>
/// <remarks>
/// Only files last written more than <see cref="MinimumAge"/> ago are candidates, so an upload still in flight is never
/// touched. The candidates come from <see cref="IDocumentStore.ListOlderThan"/>, which skips reparse points and lists only
/// root-relative paths that match the storage-key pattern exactly; the sweep deletes files only through
/// <see cref="IDocumentStore.Delete"/>, which checks each key again, and never deletes a folder (SEC-06, SEC-19). The
/// database is read only when there is at least one candidate. Failure behaviour (LLD-7 "Sweep"): a per-file
/// <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> from a delete is skipped and counted as skipped;
/// a failure to enumerate the root or of the row query propagates (fatal, never retried). Each sweep logs
/// <see cref="DocumentLog.OrphanSweepCompleted"/> once, with the deleted and skipped counts only.
/// </remarks>
public sealed class OrphanFileSweeper(
    IDocumentStore store,
    WorkbenchDbContext context,
    TimeProvider timeProvider,
    ILogger<OrphanFileSweeper> logger)
{
    /// <summary>How old a file must be before the sweep may delete it (LLD-7: older than one hour).</summary>
    public static readonly TimeSpan MinimumAge = TimeSpan.FromHours(1);

    /// <summary>Deletes every candidate file whose storage key has no <c>documents</c> row.</summary>
    /// <param name="ct">The cancellation token of the row lookup.</param>
    /// <returns>The number of files deleted.</returns>
    public async Task<int> SweepAsync(CancellationToken ct)
    {
        var candidates = store.ListOlderThan(timeProvider.GetUtcNow() - MinimumAge);
        var deleted = 0;
        var skipped = 0;

        if (candidates.Count > 0)
        {
            var known = await context.Set<DocumentRecord>()
                .AsNoTracking()
                .Where(d => candidates.Contains(d.StorageKey))
                .Select(d => d.StorageKey)
                .ToListAsync(ct);
            var withRow = new HashSet<string>(known, StringComparer.Ordinal);

            foreach (var key in candidates)
            {
                if (withRow.Contains(key))
                {
                    continue;
                }

                if (TryDelete(key))
                {
                    deleted++;
                }
                else
                {
                    skipped++;
                }
            }
        }

        DocumentLog.OrphanSweepCompleted(logger, deleted, skipped);
        return deleted;
    }

    /// <summary>
    /// Deletes one orphan. An <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> (a locked or
    /// read-only file) leaves the file for the next sweep; any other exception (for example the store's key or under-root
    /// guard, a programming error) propagates (LLD-7 "Sweep", "Failure behaviour").
    /// </summary>
    private bool TryDelete(string key)
    {
        try
        {
            store.Delete(key);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }
}
