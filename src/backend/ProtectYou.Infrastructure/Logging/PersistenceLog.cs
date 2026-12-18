using Microsoft.Extensions.Logging;

namespace ProtectYou.Infrastructure.Logging;

/// <summary>
/// Source-generated log events of persistence, migrations, seed and <c>reseed</c>, event ids 9000–9999 (HLD-6.16,
/// LLD-H54 H54-5 "Log classes", QH54-03, QH54-07). Counts only: never a connection string, host, database name or row
/// value. Public because the host verb <c>migrate</c> in <c>Program</c> (the only Api type that may reference
/// Infrastructure, HLD-5.3) writes <see cref="MigrationsApplied"/>.
/// </summary>
public static partial class PersistenceLog
{
    /// <summary>The host verb <c>migrate</c> brought the database up to date (once per run).</summary>
    /// <param name="logger">The logger of the migrating component.</param>
    /// <param name="appliedCount">The number of migrations applied by this run.</param>
    /// <param name="totalCount">The number of migrations applied to the database after this run.</param>
    [LoggerMessage(
        EventId = 9000,
        Level = LogLevel.Information,
        Message = "Migrations applied: {AppliedCount} in this run, {TotalCount} in the database")]
    public static partial void MigrationsApplied(ILogger logger, int appliedCount, int totalCount);

    /// <summary>Seed-if-empty seeded an empty database at start-up (once per seeding start; step 4b).</summary>
    /// <param name="logger">The logger of the seeder.</param>
    /// <param name="userCount">Seeded staff users.</param>
    /// <param name="policyholderCount">Seeded policyholders.</param>
    /// <param name="policyCount">Seeded policies.</param>
    /// <param name="repairerCount">Seeded repairers.</param>
    /// <param name="vendorCount">Seeded vendors.</param>
    /// <param name="claimCount">Seeded claims.</param>
    [LoggerMessage(
        EventId = 9001,
        Level = LogLevel.Information,
        Message = "Seed completed: {UserCount} users, {PolicyholderCount} policyholders, {PolicyCount} policies, {RepairerCount} repairers, {VendorCount} vendors, {ClaimCount} claims")]
    public static partial void SeedCompleted(ILogger logger, int userCount, int policyholderCount, int policyCount, int repairerCount, int vendorCount, int claimCount);

    /// <summary>The <c>reseed</c> work emptied the database and seeded it again (once per run).</summary>
    /// <param name="logger">The logger of the reseed command.</param>
    /// <param name="userCount">Seeded staff users.</param>
    /// <param name="policyholderCount">Seeded policyholders.</param>
    /// <param name="policyCount">Seeded policies.</param>
    /// <param name="repairerCount">Seeded repairers.</param>
    /// <param name="vendorCount">Seeded vendors.</param>
    /// <param name="claimCount">Seeded claims.</param>
    [LoggerMessage(
        EventId = 9002,
        Level = LogLevel.Information,
        Message = "Reseed completed: {UserCount} users, {PolicyholderCount} policyholders, {PolicyCount} policies, {RepairerCount} repairers, {VendorCount} vendors, {ClaimCount} claims")]
    public static partial void ReseedCompleted(ILogger logger, int userCount, int policyholderCount, int policyCount, int repairerCount, int vendorCount, int claimCount);

    /// <summary>
    /// The start-up cleanup deleted the idempotency records older than <c>ReplayWindowHours</c> (once per cleanup, also
    /// when none was deleted; LD-05, step 4b, QH54-03). The count only, never a key.
    /// </summary>
    /// <param name="logger">The logger of the idempotency store.</param>
    /// <param name="purgedCount">The number of records deleted.</param>
    [LoggerMessage(
        EventId = 9003,
        Level = LogLevel.Information,
        Message = "Idempotency records purged: {PurgedCount}")]
    public static partial void IdempotencyRecordsPurged(ILogger logger, int purgedCount);
}
