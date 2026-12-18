using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ProtectYou.Infrastructure.Documents;
using ProtectYou.Infrastructure.Logging;
using ProtectYou.Infrastructure.Persistence;

namespace ProtectYou.Infrastructure.Seeding;

/// <summary>
/// The work of the <c>reseed</c> verb and of the integration tests' <c>ReseedAsync</c> (design.md Security step 4
/// "reseed and the table list"; HLD-6.12; FR-131; SEC-13): one constant <c>TRUNCATE … RESTART IDENTITY CASCADE</c> of
/// all 17 tables of <c>0001</c> (<c>platform.idempotency_records</c> and <c>identity.users</c> included,
/// <c>__EFMigrationsHistory</c> never), then <see cref="DemoSeeder"/> in one transaction. The truncate is statement
/// level, so the append-only row triggers do not fire. After the seed commits, <see cref="OrphanFileSweeper"/> removes
/// every document file older than one hour that has no row (LLD-7 "Sweep": at start-up and from <c>reseed</c>). Scoped.
/// Guarding is the caller's: the verb runs the start-up validation and <c>ReseedGuard</c> first; the tests run only against <c>protectyou_test</c>.
/// </summary>
public sealed class ReseedCommand(
    WorkbenchDbContext context,
    DemoSeeder seeder,
    StressSeeder stressSeeder,
    OrphanFileSweeper sweeper,
    ILogger<ReseedCommand> logger)
{
    /// <summary>The constant table list (SEC-13): every table of migration <c>0001</c>.</summary>
    internal const string TruncateSql =
        "TRUNCATE TABLE "
        + "identity.users, "
        + "policy.policyholders, policy.policies, "
        + "repairer_network.repairers, repairer_network.vendors, "
        + "platform.idempotency_records, "
        + "claims.claims, claims.claimants, claims.reserve_movements, claims.payments, claims.payment_state_changes, claims.file_notes, "
        + "documents.documents, "
        + "communications.messages, communications.message_attachments, communications.letters, "
        + "audit.audit_events "
        + "RESTART IDENTITY CASCADE;";

    /// <summary>The value of <c>--dataset</c> that adds the stress dataset D2 (T8.10, Q-03).</summary>
    public const string DatasetD2 = "d2";

    /// <summary>
    /// Empties every table, seeds the demo data, logs <see cref="PersistenceLog.ReseedCompleted"/> once, then runs the
    /// orphan sweep (which logs <see cref="DocumentLog.OrphanSweepCompleted"/> once).
    /// </summary>
    /// <param name="ct">The cancellation token; the seed's transaction is token-free once begun.</param>
    /// <returns>The numbers of seeded rows.</returns>
    public Task<DemoSeeder.SeedCounts> RunAsync(CancellationToken ct) => RunAsync(includeStressDataset: false, ct);

    /// <summary>
    /// As <see cref="RunAsync(CancellationToken)"/>; with <paramref name="includeStressDataset"/> the stress dataset D2
    /// (<see cref="StressSeeder"/>) is added after the demo seed, up to 5,000 claims (<c>reseed --dataset d2</c>).
    /// </summary>
    /// <param name="includeStressDataset">True to add D2.</param>
    /// <param name="ct">The cancellation token; the seeds' transactions are token-free once begun.</param>
    /// <returns>The numbers of seeded rows.</returns>
    public async Task<DemoSeeder.SeedCounts> RunAsync(bool includeStressDataset, CancellationToken ct)
    {
        await context.Database.ExecuteSqlRawAsync(TruncateSql, ct);

        var counts = await seeder.SeedAsync(ct);
        if (includeStressDataset)
        {
            counts = counts with { Claims = await stressSeeder.SeedAsync(ct) };
        }

        PersistenceLog.ReseedCompleted(logger, counts.Users, counts.Policyholders, counts.Policies, counts.Repairers, counts.Vendors, counts.Claims);

        await sweeper.SweepAsync(ct);
        return counts;
    }
}
