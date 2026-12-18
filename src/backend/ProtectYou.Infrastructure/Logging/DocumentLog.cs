using Microsoft.Extensions.Logging;

namespace ProtectYou.Infrastructure.Logging;

/// <summary>
/// Source-generated log events of document storage and the orphan sweep, event ids 4000–4999 (HLD-6.16, LLD-H54 H54-5
/// "Log classes", QH54-03, QH54-07). Counts only: never a file name, a storage key or a path (SEC-08, SEC-12).
/// </summary>
public static partial class DocumentLog
{
    /// <summary>The orphan sweep finished (once per sweep: at start-up and from <c>reseed</c>).</summary>
    /// <param name="logger">The logger of the sweeper.</param>
    /// <param name="deletedCount">The number of orphan files deleted.</param>
    /// <param name="skippedCount">The number of orphan files that could not be deleted and stay for the next sweep.</param>
    [LoggerMessage(
        EventId = 4000,
        Level = LogLevel.Information,
        Message = "Orphan sweep completed: {DeletedCount} deleted, {SkippedCount} left for the next sweep")]
    public static partial void OrphanSweepCompleted(ILogger logger, int deletedCount, int skippedCount);
}
