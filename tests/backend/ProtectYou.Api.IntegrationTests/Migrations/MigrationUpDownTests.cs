using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using static ProtectYou.Api.IntegrationTests.Infrastructure.TestDatabase;

namespace ProtectYou.Api.IntegrationTests.Migrations;

/// <summary>
/// Task T1.08: every migration migrates an empty database up and down (Migration plan; Down only on
/// <c>protectyou_test</c>, never on the shared <c>protectyou</c>), with the hand-written <c>ux_users_username</c> index
/// (M-1, R1-M1-1) and the <c>0002a</c> sum-insured currency column, backfill and check (M-3 F1).
/// </summary>
/// <remarks>
/// Runs in the serial <see cref="TestDatabase.Collection"/>, under the advisory lock. Before it drops anything it
/// checks on its own connection that the server is on <c>protectyou_test</c>; it ends at the latest migration.
/// </remarks>
[Collection(TestDatabase.Collection)]
public sealed class MigrationUpDownTests(TestDatabase database)
{
    private const string InitialSchema = "20261217052740_0001_InitialSchema";
    private const string AppendOnlyTriggers = "20261217053334_0002_AppendOnlyTriggers";
    private const string PolicySumInsuredCurrency = "20261217060259_0002a_PolicySumInsuredCurrency";
    private const string PaymentApproval = "20261218020621_0004_S2_PaymentApproval";
    private const string ClaimantEmail = "20261218032206_0005_S3_ClaimantEmail";

    /// <summary>The Stretch 2 objects: two payment columns, the awaiting-approval index and two decision money columns.</summary>
    private const string ApprovalObjectsSql =
        "select (select count(*) from information_schema.columns where table_schema = 'claims' and table_name = 'payments' and column_name in ('requires_approval', 'approval_trigger'))"
        + " + (select count(*) from pg_indexes where schemaname = 'claims' and indexname = 'ix_payments_awaiting_approval')"
        + " + (select count(*) from information_schema.columns where table_schema = 'claims' and table_name = 'payment_state_changes' and column_name in ('threshold_in_force_amount', 'amount_at_decision'))";

    /// <summary>The <c>pg_indexes.indexdef</c> that M-1 requires after <c>0001</c> (R1-M1-1).</summary>
    private const string UsernameIndexDefinition =
        "CREATE UNIQUE INDEX ux_users_username ON identity.users USING btree (lower(username))";

    private const string TableCountSql =
        "select count(*) from information_schema.tables where table_schema in ('identity','policy','repairer_network','claims','documents','communications','audit','platform') and table_type = 'BASE TABLE'";

    private const string TriggerCountSql =
        "select count(*) from pg_trigger t join pg_class c on c.oid = t.tgrelid join pg_namespace n on n.oid = c.relnamespace where not t.tgisinternal and n.nspname in ('claims','documents','communications','audit')";

    private const string FunctionCountSql =
        "select count(*) from pg_proc p join pg_namespace n on n.oid = p.pronamespace where (n.nspname = 'platform' and p.proname = 'reject_change') or (n.nspname = 'claims' and p.proname = 'payments_guard')";

    private const string UsernameIndexSql =
        "select indexdef from pg_indexes where schemaname = 'identity' and indexname = 'ux_users_username'";

    private const string SumInsuredColumnSql =
        "select count(*) from information_schema.columns where table_schema = 'policy' and table_name = 'policies' and column_name = 'sum_insured_currency' and data_type = 'character' and character_maximum_length = 3 and is_nullable = 'YES'";

    private const string SumInsuredCheckSql =
        "select count(*) from pg_constraint where conrelid = 'policy.policies'::regclass and conname = 'ck_policies_sum_insured'";

    private const string ClaimantEmailSql =
        "select count(*) from information_schema.columns where table_schema = 'communications' and table_name = 'messages' and ((column_name = 'recipient_type' and is_nullable = 'NO') or (column_name = 'subject' and is_nullable = 'YES') or (column_name = 'repairer_id' and is_nullable = 'YES'))";

    private const string ClaimantEmailCheckSql =
        "select count(*) from pg_constraint where conname = 'ck_msg_recipient'";

    private static readonly SchemaState Empty = new(0, 0, 0, null, SumInsuredCurrency: false, ClaimantEmail: false);

    /// <summary>The schema each migration leaves behind (T1.06: 17 tables; T1.07: 11 triggers, 2 functions; M-3 F1).</summary>
    private static readonly Dictionary<string, SchemaState> AfterMigration = new(StringComparer.Ordinal)
    {
        [InitialSchema] = new(17, 0, 0, UsernameIndexDefinition, SumInsuredCurrency: false, ClaimantEmail: false),
        [AppendOnlyTriggers] = new(17, 11, 2, UsernameIndexDefinition, SumInsuredCurrency: false, ClaimantEmail: false),
        [PolicySumInsuredCurrency] = new(17, 11, 2, UsernameIndexDefinition, SumInsuredCurrency: true, ClaimantEmail: false),
        [PaymentApproval] = new(17, 11, 2, UsernameIndexDefinition, SumInsuredCurrency: true, ClaimantEmail: false), // S2 adds columns and an index, no table
        [ClaimantEmail] = new(17, 11, 2, UsernameIndexDefinition, SumInsuredCurrency: true, ClaimantEmail: true), // S3 changes messages and ck_audit_type only
    };

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Each_migration_migrates_an_empty_database_up_and_down()
    {
        await using var context = database.CreateContext();
        var migrator = context.GetService<IMigrator>();
        var migrations = context.Database.GetMigrations().ToList();
        Assert.Equal(new[] { InitialSchema, AppendOnlyTriggers, PolicySumInsuredCurrency, PaymentApproval, ClaimantEmail }, migrations);

        await using (var connection = await database.OpenConnectionAsync())
        {
            await EnsureServerDatabaseAsync(connection);
        }

        var holderId = Guid.NewGuid();
        var withAmount = Guid.NewGuid();
        var withoutAmount = Guid.NewGuid();
        try
        {
            await migrator.MigrateAsync(Migration.InitialDatabase, Cancellation);
            Assert.Equal(Empty, await ReadStateAsync());
            Assert.Empty(await context.Database.GetAppliedMigrationsAsync(Cancellation));

            // Up, one migration at a time.
            foreach (var migration in migrations)
            {
                if (migration == PolicySumInsuredCurrency)
                {
                    await InsertPoliciesBeforeF1Async(holderId, withAmount, withoutAmount);
                }

                await migrator.MigrateAsync(migration, Cancellation);
                Assert.Equal(AfterMigration[migration], await ReadStateAsync());
                Assert.Equal(migration is PaymentApproval or ClaimantEmail ? 5L : 0L, await ApprovalObjectCountAsync());
            }

            // 0002a backfills the currency of an existing sum insured and leaves a missing one null.
            Assert.Equal(("INR", "INR"), await SumInsuredCurrencyAsync(withAmount));
            Assert.Equal(("INR", (string?)null), await SumInsuredCurrencyAsync(withoutAmount));

            // Down, one migration at a time, back to the empty database.
            for (var i = migrations.Count - 1; i >= 0; i--)
            {
                var target = i == 0 ? Migration.InitialDatabase : migrations[i - 1];
                await migrator.MigrateAsync(target, Cancellation);
                Assert.Equal(i == 0 ? Empty : AfterMigration[target], await ReadStateAsync());
                Assert.Equal(target == PaymentApproval ? 5L : 0L, await ApprovalObjectCountAsync()); // Down removes every S2 object
            }
        }
        finally
        {
            // The collection shares one migrated database (HLD-8.3): leave it empty of rows, at the latest migration.
            await migrator.MigrateAsync(Migration.InitialDatabase, Cancellation);
            await context.Database.MigrateAsync(Cancellation);
        }

        Assert.Equal(AfterMigration[ClaimantEmail], await ReadStateAsync());
        Assert.Equal(5L, await ApprovalObjectCountAsync());
    }

    private async Task<long> ApprovalObjectCountAsync()
    {
        await using var connection = await database.OpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = ApprovalObjectsSql;
        return Convert.ToInt64(await command.ExecuteScalarAsync(Cancellation), System.Globalization.CultureInfo.InvariantCulture);
    }

    private async Task InsertPoliciesBeforeF1Async(Guid holderId, Guid withAmount, Guid withoutAmount)
    {
        const string insertPolicy =
            "insert into policy.policies (id, policy_number, line, market, currency, inception_date, expiry_date, policyholder_id, excess_amount, sum_insured_amount, risk_kind, vehicle_registration, vehicle_make, vehicle_model) "
            + "values (@id, @number, 'Motor', 'IN', 'INR', date '2026-01-01', date '2026-12-31', @holder, 5000, @sumInsured, 'Vehicle', 'RT 01', 'Maruti', 'Swift')";

        await using var connection = await database.OpenConnectionAsync();
        await ExecuteAsync(connection, null, "insert into policy.policyholders (id, name) values (@id, 'Backfill Holder')", ("id", holderId));
        await ExecuteAsync(connection, null, insertPolicy, ("id", withAmount), ("number", "BF-1"), ("holder", holderId), ("sumInsured", 250000m));
        await ExecuteAsync(connection, null, insertPolicy, ("id", withoutAmount), ("number", "BF-2"), ("holder", holderId), ("sumInsured", null));
    }

    private async Task<(string? Currency, string? SumInsuredCurrency)> SumInsuredCurrencyAsync(Guid policyId)
    {
        await using var connection = await database.OpenConnectionAsync();
        return (
            await ScalarAsync(connection, null, "select currency from policy.policies where id = @id", ("id", policyId)) as string,
            await ScalarAsync(connection, null, "select sum_insured_currency from policy.policies where id = @id", ("id", policyId)) as string);
    }

    private async Task<SchemaState> ReadStateAsync()
    {
        await using var connection = await database.OpenConnectionAsync();
        var hasPolicies = await ScalarAsync(connection, null, "select to_regclass('policy.policies') is not null") is true;
        return new SchemaState(
            await CountAsync(connection, TableCountSql),
            await CountAsync(connection, TriggerCountSql),
            await CountAsync(connection, FunctionCountSql),
            await ScalarAsync(connection, null, UsernameIndexSql) as string,
            hasPolicies && await CountAsync(connection, SumInsuredColumnSql) == 1 && await CountAsync(connection, SumInsuredCheckSql) == 1,
            await CountAsync(connection, ClaimantEmailSql) == 3 && await CountAsync(connection, ClaimantEmailCheckSql) == 1);
    }

    private static async Task<int> CountAsync(NpgsqlConnection connection, string sql) =>
        Convert.ToInt32(await ScalarAsync(connection, null, sql), CultureInfo.InvariantCulture);

    /// <summary>The schema objects a migration owns, as counted after it ran.</summary>
    private sealed record SchemaState(int Tables, int Triggers, int Functions, string? UsernameIndex, bool SumInsuredCurrency, bool ClaimantEmail);
}
