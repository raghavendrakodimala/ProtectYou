using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using ProtectYou.Api.Common.Text;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Common;
using ProtectYou.Infrastructure.Seeding;

namespace ProtectYou.Api.IntegrationTests.Seeding;

/// <summary>
/// Task T3.04: the users and reference seed, seed-if-empty and <c>reseed</c> on <c>protectyou_test</c> (design.md Seed
/// outline "Reference seed of T3.04" and its base-policy figures; Security step 4 "reseed and the table list", step 4b;
/// HLD-6.12; FR-129…FR-131; QH54-03, QH54-07). Every test starts from its own state (a reseed or an emptied database),
/// so class order does not matter. The <c>reseed</c> verb runs as a child process whose test connection reaches it only
/// through its environment; no output contains the connection string or the demo password.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class DemoSeederTests(TestDatabase database)
{
    private const int SeedCompleted = 9001;
    private const int ReseedCompleted = 9002;

    private static readonly string[] Markets = ["UK", "IE", "FR", "AU", "US", "IN"];

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    // ---- The seeded data ------------------------------------------------------------------------------------------

    [Fact]
    public async Task Reseed_seeds_exactly_the_users_and_the_reference_rows_of_the_six_markets()
    {
        await using var factory = new WorkbenchFactory(database);
        await factory.ReseedAsync();

        await using var connection = await database.OpenConnectionAsync();
        Assert.Equal(3L, await CountAsync(connection, "identity.users"));
        // 12 base policies and policyholders plus the T4.02 scenario policy and its policyholder; the full catalogue
        // of claims (T4.01 and T4.02).
        Assert.Equal(13L, await CountAsync(connection, "policy.policyholders"));
        Assert.Equal(13L, await CountAsync(connection, "policy.policies"));
        Assert.Equal(12L, await CountAsync(connection, "repairer_network.repairers"));
        Assert.Equal(18L, await CountAsync(connection, "repairer_network.vendors"));
        Assert.Equal(31L, await CountAsync(connection, "claims.claims"));

        Assert.Equal(
            ["adjuster.a|Adjuster", "adjuster.b|Adjuster", "manager|Manager"],
            await ListAsync(connection, "select username || '|' || role from identity.users order by username"));

        // Per market: one motor repairer, one property contractor, one vendor of each type, one motor and one property
        // base policy (numbers ending 000001; scenario policies follow); the seed stores codes only.
        foreach (var market in Markets)
        {
            Assert.Equal(
                ["MotorRepairer", "PropertyContractor"],
                await ListAsync(connection, "select repairer_type from repairer_network.repairers where market = @m order by repairer_type", ("m", market)));
            Assert.Equal(
                ["Assessor", "Legal", "Surveyor"],
                await ListAsync(connection, "select vendor_type from repairer_network.vendors where market = @m order by vendor_type", ("m", market)));
            Assert.Equal(
                ["Motor", "Property"],
                await ListAsync(connection, "select line from policy.policies where market = @m and policy_number like '%-000001' order by line", ("m", market)));
        }

        Assert.Equal(
            "Northside Motors",
            await TestDatabase.ScalarAsync(connection, null, "select name from repairer_network.repairers where market = 'UK' and repairer_type = 'MotorRepairer'"));

        // Every motor risk is a vehicle without a sum insured; every property risk an address with one.
        Assert.Equal(0L, await TestDatabase.ScalarAsync(connection, null,
            "select count(*) from policy.policies where line = 'Motor' and (risk_kind <> 'Vehicle' or vehicle_registration is null or vehicle_make is null or vehicle_model is null or property_address is not null or sum_insured_amount is not null)"));
        Assert.Equal(0L, await TestDatabase.ScalarAsync(connection, null,
            "select count(*) from policy.policies where line = 'Property' and (risk_kind <> 'Property' or property_address is null or vehicle_registration is not null or sum_insured_amount is null or sum_insured_currency <> currency)"));

        // Every policyholder holds exactly one policy; policy numbers follow the fictional pattern.
        Assert.Equal(13L, await TestDatabase.ScalarAsync(connection, null, "select count(distinct policyholder_id) from policy.policies"));
        Assert.Equal(0L, await TestDatabase.ScalarAsync(connection, null,
            "select count(*) from policy.policies where policy_number !~ ('^' || market || '-POL-(MOT|PRP)-[0-9]{6}$') or (line = 'Motor') <> (policy_number like '%-MOT-%')"));
    }

    [Fact]
    public async Task Base_policies_carry_the_confirmed_figures_in_the_configured_currency_and_relative_cover()
    {
        await using var factory = new WorkbenchFactory(database);
        await factory.ReseedAsync();
        var defaults = factory.Services.GetRequiredService<IBusinessDefaults>().Current;

        await using var connection = await database.OpenConnectionAsync();
        Assert.Equal(
            [
                "AU|AUD|Motor|600.0000|", "AU|AUD|Property|500.0000|600000.0000",
                "FR|EUR|Motor|300.0000|", "FR|EUR|Property|200.0000|250000.0000",
                "IE|EUR|Motor|400.0000|", "IE|EUR|Property|250.0000|300000.0000",
                "IN|INR|Motor|5000.0000|", "IN|INR|Property|10000.0000|5000000.0000",
                "UK|GBP|Motor|500.0000|", "UK|GBP|Property|250.0000|250000.0000",
                "US|USD|Motor|500.0000|", "US|USD|Property|1000.0000|350000.0000",
            ],
            await ListAsync(connection,
                "select market || '|' || currency || '|' || line || '|' || excess_amount || '|' || coalesce(sum_insured_amount::text, '') from policy.policies where policy_number like '%-000001' order by market, line"));

        foreach (var market in Markets)
        {
            var configured = defaults.Markets[new Domain.SharedKernel.MarketCode(market)].Currency.Code;
            Assert.Equal(0L, await TestDatabase.ScalarAsync(connection, null,
                "select count(*) from policy.policies where market = @m and currency <> @c", ("m", market), ("c", configured)));
        }

        // Base cover: inception today - 180 days, one year, no cancellation (FR-130, DOM-20; markets use the UTC rule).
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var inceptions = await ListAsync(connection, "select distinct inception_date::text || '|' || expiry_date::text || '|' || coalesce(cancellation_date::text, '') from policy.policies where policy_number like '%-000001'");
        var inception = Assert.Single(inceptions).Split('|');
        var start = DateOnly.Parse(inception[0], System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(today.DayNumber - start.DayNumber, 179, 181);
        Assert.Equal(start.AddYears(1).AddDays(-1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), inception[1]);
        Assert.Equal(string.Empty, inception[2]);
    }

    [Fact]
    public async Task Reseed_produces_the_same_ids_every_time()
    {
        await using var factory = new WorkbenchFactory(database);
        await factory.ReseedAsync();
        await using var connection = await database.OpenConnectionAsync();
        var first = await AllIdsAsync(connection);

        await factory.ReseedAsync();

        Assert.Equal(first, await AllIdsAsync(connection));
        Assert.Contains(SeedScenarioCatalogue.AdjusterA.Id.ToString(), first);
    }

    [Fact]
    public async Task Reseed_empties_the_idempotency_records()
    {
        await using var factory = new WorkbenchFactory(database);
        await factory.ReseedAsync();
        await using (var connection = await database.OpenConnectionAsync())
        {
            await TestDatabase.ExecuteAsync(connection, null,
                "insert into platform.idempotency_records (id, actor_id, idempotency_key, fingerprint_hash, response_status, created_at) values (@id, @actor, @key, 'hash', 200, now())",
                ("id", Guid.NewGuid()), ("actor", SeedScenarioCatalogue.AdjusterA.Id), ("key", "t304." + Guid.NewGuid().ToString("N")));
            Assert.Equal(1L, await CountAsync(connection, "platform.idempotency_records"));
        }

        await factory.ReseedAsync();

        await using var check = await database.OpenConnectionAsync();
        Assert.Equal(0L, await CountAsync(check, "platform.idempotency_records"));
        Assert.Equal(3L, await CountAsync(check, "identity.users"));
    }

    [Fact]
    public async Task Reseed_logs_ReseedCompleted_once_with_counts_only()
    {
        var logs = new CapturingLoggerProvider();
        await using var root = new WorkbenchFactory(database);
        await using var factory = WithLogs(root, logs);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ReseedCommand>().RunAsync(Cancellation);
        }

        var entry = Assert.Single(logs.Entries, e => e.EventId.Id == ReseedCompleted);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Equal("Reseed completed: 3 users, 13 policyholders, 13 policies, 12 repairers, 18 vendors, 31 claims", entry.Message);
        Assert.All(entry.State.Where(p => p.Key != "{OriginalFormat}"), p => Assert.IsType<int>(p.Value));
        Assert.DoesNotContain(logs.Entries, e => e.EventId.Id == SeedCompleted);
        AssertNoSecretOrName(factory, logs);
    }

    // ---- Seed-if-empty (step 4b) ---------------------------------------------------------------------------------

    [Fact]
    public async Task Seed_if_empty_seeds_an_empty_database_and_logs_SeedCompleted_once()
    {
        await EmptyAsync();
        var logs = new CapturingLoggerProvider();
        await using var root = new WorkbenchFactory(database);
        await using var factory = WithLogs(root, logs);

        bool seeded;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            seeded = await scope.ServiceProvider.GetRequiredService<DemoSeeder>().SeedIfEmptyAsync(Cancellation);
        }

        Assert.True(seeded);
        await using var connection = await database.OpenConnectionAsync();
        Assert.Equal(3L, await CountAsync(connection, "identity.users"));
        Assert.Equal(13L, await CountAsync(connection, "policy.policies"));
        var entry = Assert.Single(logs.Entries, e => e.EventId.Id == SeedCompleted);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Equal("Seed completed: 3 users, 13 policyholders, 13 policies, 12 repairers, 18 vendors, 31 claims", entry.Message);
        AssertNoSecretOrName(factory, logs);
    }

    [Fact]
    public async Task Seed_if_empty_leaves_a_non_empty_database_untouched()
    {
        await using var factory = new WorkbenchFactory(database);
        await factory.ReseedAsync();
        await using var connection = await database.OpenConnectionAsync();
        var before = await SnapshotAsync(connection);

        bool seeded;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            seeded = await scope.ServiceProvider.GetRequiredService<DemoSeeder>().SeedIfEmptyAsync(Cancellation);
        }

        Assert.False(seeded);
        Assert.Equal(before, await SnapshotAsync(connection));
    }

    [Fact]
    public async Task A_start_with_the_switch_on_seeds_an_empty_database_and_a_second_start_changes_nothing()
    {
        await EmptyAsync();
        await using (var root = new WorkbenchFactory(database))
        await using (var first = SeedOnStart(root))
        {
            using var client = first.CreateClient();
        }

        await using var connection = await database.OpenConnectionAsync();
        Assert.Equal(3L, await CountAsync(connection, "identity.users"));
        var before = await SnapshotAsync(connection);

        await using (var root = new WorkbenchFactory(database))
        await using (var second = SeedOnStart(root))
        {
            using var client = second.CreateClient();
        }

        Assert.Equal(before, await SnapshotAsync(connection));
    }

    [Fact]
    public async Task A_start_with_an_invalid_step_3_setting_fails_before_any_seed()
    {
        await EmptyAsync();
        await using var root = new WorkbenchFactory(database);
        await using var factory = SeedOnStart(root, ("Demo:Password", string.Empty));

        Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        await using var connection = await database.OpenConnectionAsync();
        Assert.Equal(0L, await CountAsync(connection, "identity.users"));
    }

    // ---- The reseed verb (child process) ------------------------------------------------------------------------

    [Fact]
    public async Task The_reseed_verb_empties_and_seeds_the_database_and_writes_the_completion_line()
    {
        await using (var factory = new WorkbenchFactory(database))
        {
            await factory.ReseedAsync();
        }

        await using (var connection = await database.OpenConnectionAsync())
        {
            await TestDatabase.ExecuteAsync(connection, null,
                "insert into platform.idempotency_records (id, actor_id, idempotency_key, fingerprint_hash, response_status, created_at) values (@id, @actor, @key, 'hash', 200, now())",
                ("id", Guid.NewGuid()), ("actor", SeedScenarioCatalogue.Manager.Id), ("key", "t304." + Guid.NewGuid().ToString("N")));
        }

        var result = await ApiProcessRunner.RunToExitAsync(new ApiProcessOptions
        {
            ConnectionString = database.ConnectionString,
            Arguments = [Program.ReseedVerb],
        });

        Assert.Equal(0, result.ExitCode);
        Assert.Contains(StartupText.Format(StartupMessageKeys.VerbReseedCompleted, ("claims", "31")), result.StandardOutput, StringComparison.Ordinal);
        Assert.Equal(1, CountOccurrences(result.StandardOutput, "[9002]"));
        Assert.Contains("Reseed completed: 3 users, 13 policyholders, 13 policies, 12 repairers, 18 vendors, 31 claims", result.StandardOutput, StringComparison.Ordinal);
        AssertNoSecret(result);

        await using var check = await database.OpenConnectionAsync();
        Assert.Equal(3L, await CountAsync(check, "identity.users"));
        Assert.Equal(0L, await CountAsync(check, "platform.idempotency_records"));
    }

    [Fact]
    public async Task The_reseed_verb_with_an_invalid_step_3_setting_truncates_nothing()
    {
        await using (var factory = new WorkbenchFactory(database))
        {
            await factory.ReseedAsync();
        }

        var result = await ApiProcessRunner.RunToExitAsync(new ApiProcessOptions
        {
            ConnectionString = database.ConnectionString,
            DemoPassword = null,
            Arguments = [Program.ReseedVerb],
        });

        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains(StartupText.Get(StartupMessageKeys.DemoPasswordMissing), result.StandardError, StringComparison.Ordinal);
        Assert.DoesNotContain(StartupText.Format(StartupMessageKeys.VerbReseedCompleted, ("claims", "31")), result.StandardOutput, StringComparison.Ordinal);
        AssertNoSecret(result);

        await using var connection = await database.OpenConnectionAsync();
        Assert.Equal(3L, await CountAsync(connection, "identity.users"));
        Assert.Equal(13L, await CountAsync(connection, "policy.policies"));
    }

    // ---- ReseedAsync ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task ReseedAsync_refuses_a_factory_without_the_test_database()
    {
        await using var factory = new WorkbenchFactory();

        await Assert.ThrowsAsync<InvalidOperationException>(factory.ReseedAsync);
    }

    // ---- Helpers ------------------------------------------------------------------------------------------------

    private static WebApplicationFactory<Program> WithLogs(WorkbenchFactory root, CapturingLoggerProvider logs) =>
        root.WithWebHostBuilder(b => b.ConfigureTestServices(services => services.AddLogging(logging => logging.AddProvider(logs))));

    private static WebApplicationFactory<Program> SeedOnStart(WorkbenchFactory root, params (string Key, string Value)[] extra) =>
        root.WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, configuration) =>
        {
            var settings = new Dictionary<string, string?> { [Program.SeedOnStartKey] = "true" };
            foreach (var (key, value) in extra)
            {
                settings[key] = value;
            }

            configuration.AddInMemoryCollection(settings);
        }));

    private async Task EmptyAsync()
    {
        await using var connection = await database.OpenConnectionAsync();
        await TestDatabase.ExecuteAsync(connection, null, ReseedCommand.TruncateSql);
    }

    private static async Task<long> CountAsync(NpgsqlConnection connection, string table) =>
        (long)(await TestDatabase.ScalarAsync(connection, null, "select count(*) from " + table))!;

    private static async Task<List<string>> ListAsync(NpgsqlConnection connection, string sql, params (string Name, object? Value)[] parameters)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        var values = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(Cancellation);
        while (await reader.ReadAsync(Cancellation))
        {
            values.Add(reader.GetString(0));
        }

        return values;
    }

    private static Task<List<string>> AllIdsAsync(NpgsqlConnection connection) =>
        ListAsync(connection,
            "select id::text from identity.users union all select id::text from policy.policyholders union all select id::text from policy.policies "
            + "union all select id::text from repairer_network.repairers union all select id::text from repairer_network.vendors order by 1");

    /// <summary>Every column of every seeded row, so any change (a new hash, a new date) is visible.</summary>
    private static Task<List<string>> SnapshotAsync(NpgsqlConnection connection) =>
        ListAsync(connection,
            "select t::text from identity.users t union all select t::text from policy.policyholders t union all select t::text from policy.policies t "
            + "union all select t::text from repairer_network.repairers t union all select t::text from repairer_network.vendors t order by 1");

    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        for (var at = text.IndexOf(value, StringComparison.Ordinal); at >= 0; at = text.IndexOf(value, at + value.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    private void AssertNoSecret(ApiProcessResult result)
    {
        var output = result.StandardOutput + result.StandardError;
        Assert.DoesNotContain(database.ConnectionString, output, StringComparison.Ordinal);
        var password = new NpgsqlConnectionStringBuilder(database.ConnectionString).Password;
        if (!string.IsNullOrEmpty(password))
        {
            Assert.DoesNotContain(password, output, StringComparison.Ordinal);
        }

        Assert.DoesNotContain(ApiProcessRunner.DummyDemoPassword, output, StringComparison.Ordinal);
    }

    private void AssertNoSecretOrName(WebApplicationFactory<Program> factory, CapturingLoggerProvider logs)
    {
        var demoPassword = factory.Services.GetRequiredService<IConfiguration>()["Demo:Password"];
        var password = new NpgsqlConnectionStringBuilder(database.ConnectionString).Password;
        foreach (var entry in logs.Entries.Where(e => e.EventId.Id is SeedCompleted or ReseedCompleted))
        {
            Assert.DoesNotContain(database.ConnectionString, entry.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("adjuster.a", entry.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("Adjuster A", entry.Message, StringComparison.Ordinal);
            if (!string.IsNullOrEmpty(demoPassword))
            {
                Assert.DoesNotContain(demoPassword, entry.Message, StringComparison.Ordinal);
            }

            if (!string.IsNullOrEmpty(password))
            {
                Assert.DoesNotContain(password, entry.Message, StringComparison.Ordinal);
            }
        }
    }
}
