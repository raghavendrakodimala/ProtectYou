namespace ProtectYou.Api.Common.Logging;

/// <summary>Source-generated command log events (HLD-6.16, LLD-H54 H54-5; ids 2000–2999). No personal data.</summary>
internal static partial class CommandLog
{
    /// <summary>One line per command, written by the Api at CP-9.</summary>
    [LoggerMessage(
        EventId = 2000,
        Level = LogLevel.Information,
        Message = "Command {Command} on claim {ClaimNumber} ended {Outcome} (code {Code}, version {Version})")]
    public static partial void CommandOutcome(
        ILogger logger, string command, string claimNumber, string outcome, string code, int version);

    /// <summary>The key re-lookup after a non-saved outcome found no stored outcome (CP-8).</summary>
    [LoggerMessage(
        EventId = 2001,
        Level = LogLevel.Warning,
        Message = "Command {Command} on claim {ClaimNumber} was stale after the re-check: expected version {ExpectedVersion}, current {CurrentVersion}")]
    public static partial void StaleAfterRecheck(
        ILogger logger, string command, string claimNumber, int expectedVersion, int currentVersion);

    /// <summary>A stored outcome was replayed (CP-3).</summary>
    [LoggerMessage(
        EventId = 2002,
        Level = LogLevel.Debug,
        Message = "Command {Command} on claim {ClaimNumber} replayed the stored outcome with status {Status}")]
    public static partial void ReplayDetail(ILogger logger, string command, string claimNumber, int status);
}
