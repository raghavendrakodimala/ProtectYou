using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ProtectYou.Api.Common.Text;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Infrastructure.Persistence;

namespace ProtectYou.Api.IntegrationTests.Migrations;

/// <summary>
/// Task T1.08: the host verb <c>migrate</c> (LLD-1, Migration plan "migrate verb and fixture rulings", LLD-2.11), its
/// argument parsing, the <see cref="TestDatabase"/> connection checks and the factory's resolved-connection guard
/// (Security "Environments" step 4, Q-01).
/// </summary>
/// <remarks>
/// The verb runs as a child process (<see cref="ApiProcessRunner"/>), because <c>WebApplicationFactory</c> stops the
/// entry point at <c>Build()</c>. The checked test connection reaches the child only through its environment
/// (<c>ConnectionStrings__Workbench</c>), never on the command line or in a file, and output assertions check texts,
/// never the value. These tests run in the serial <see cref="TestDatabase.Collection"/>, under the advisory lock.
/// </remarks>
[Collection(TestDatabase.Collection)]
public sealed class MigrateVerbTests(TestDatabase database)
{
    private const string AppendOnlyTriggers = "20261217053334_0002_AppendOnlyTriggers";
    private const string PolicySumInsuredCurrency = "20261217060259_0002a_PolicySumInsuredCurrency";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    // ---- Host verb migrate --------------------------------------------------------------------------------------

    [Fact]
    public async Task Migrate_as_Demo_applies_the_migrations_and_writes_the_completion_line()
    {
        var result = await RunMigrateAsync("Demo");

        Assert.Equal(0, result.ExitCode);
        Assert.Contains(StartupText.Get(StartupMessageKeys.VerbMigrateCompleted), result.StandardOutput, StringComparison.Ordinal);
        Assert.Equal(1, CountOccurrences(result.StandardOutput, "[9000]"));
        Assert.Contains("Migrations applied: 0 in this run, 5 in the database", result.StandardOutput, StringComparison.Ordinal);
        AssertNoSecret(result);
    }

    [Fact]
    public async Task Migrate_as_Development_applies_the_migrations()
    {
        var result = await RunMigrateAsync("Development");

        Assert.Equal(0, result.ExitCode);
        Assert.Contains(StartupText.Get(StartupMessageKeys.VerbMigrateCompleted), result.StandardOutput, StringComparison.Ordinal);
        AssertNoSecret(result);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public async Task Migrate_is_refused_under_any_other_environment(string environment)
    {
        var result = await RunMigrateAsync(environment);

        Assert.Equal(1, result.ExitCode);
        Assert.Contains(
            StartupText.Format(StartupMessageKeys.EnvironmentRefused, ("environment", environment), ("allowedEnvironments", "Development or Demo")),
            result.StandardError,
            StringComparison.Ordinal);
        Assert.DoesNotContain(StartupText.Get(StartupMessageKeys.VerbMigrateCompleted), result.StandardOutput, StringComparison.Ordinal);
        AssertNoSecret(result);
    }

    [Fact]
    public async Task Migrate_with_a_failing_step_3_check_applies_no_migration()
    {
        // Bring protectyou_test to 0002 from an empty database (allowed on protectyou_test under the lock): reset first,
        // so rows left by earlier tests (for example S2 payment states) cannot break a Down step's restored check
        // constraint, whatever the test order.
        await using var context = database.CreateContext();
        await using (var connection = await database.OpenConnectionAsync())
        {
            await TestDatabase.EnsureServerDatabaseAsync(connection);
            await using var reset = new NpgsqlCommand(TestDatabase.ResetSql, connection);
            await reset.ExecuteNonQueryAsync(Cancellation);
        }

        try
        {
            await context.GetService<IMigrator>().MigrateAsync(AppendOnlyTriggers, Cancellation);
            var before = (await context.Database.GetAppliedMigrationsAsync(Cancellation)).ToList();
            Assert.DoesNotContain(PolicySumInsuredCurrency, before);

            var result = await ApiProcessRunner.RunToExitAsync(new ApiProcessOptions
            {
                AspNetCoreEnvironment = "Demo",
                ConnectionString = database.ConnectionString,
                DemoPassword = null,
                Arguments = [Program.MigrateVerb],
            });

            Assert.NotEqual(0, result.ExitCode);
            Assert.DoesNotContain(StartupText.Get(StartupMessageKeys.VerbMigrateCompleted), result.StandardOutput, StringComparison.Ordinal);
            Assert.Contains(StartupText.Get(StartupMessageKeys.DemoPasswordMissing), result.StandardError, StringComparison.Ordinal);
            Assert.Equal(before, await context.Database.GetAppliedMigrationsAsync(Cancellation));
            AssertNoSecret(result);
        }
        finally
        {
            await context.Database.MigrateAsync(Cancellation);
        }
    }

    [Fact]
    public async Task An_unknown_verb_is_refused_with_exit_code_1()
    {
        var result = await ApiProcessRunner.RunToExitAsync(new ApiProcessOptions { Arguments = ["frobnicate"] });

        Assert.Equal(Program.UnknownVerbExitCode, result.ExitCode);
        Assert.Equal(StartupText.Format(StartupMessageKeys.VerbUnknown, ("verb", "frobnicate")), result.StandardError.Trim());
    }

    [Theory]
    [InlineData(new string[0], null)]
    [InlineData(new[] { "migrate" }, "migrate")]
    [InlineData(new[] { "--contentRoot", "C:\\x", "migrate" }, "migrate")]
    [InlineData(new[] { "--Kestrel:Endpoints:Http:Url=http://localhost:5081", "migrate" }, "migrate")]
    [InlineData(new[] { "--environment", "Demo" }, null)]
    [InlineData(new[] { "/key", "value", "other" }, "other")]
    public void The_host_verb_is_the_first_argument_that_is_not_an_option(string[] args, string? expected) =>
        Assert.Equal(expected, Program.HostVerb(args));

    // ---- The fixture's connection checks (Security "Environments" step 4, Q-01) ------------------------------

    [Fact]
    public void The_fixture_sets_the_test_database_on_the_app_connection()
    {
        var derived = new NpgsqlConnectionStringBuilder(
            TestDatabase.Derive("Host=localhost;Port=5432;Database=protectyou;Username=protectyou;Password=dummy"));

        Assert.Equal(TestDatabase.DatabaseName, derived.Database);
        Assert.Equal("localhost", derived.Host);
    }

    [Fact]
    public void Deriving_the_test_connection_is_idempotent()
    {
        var once = TestDatabase.Derive("Host=127.0.0.1;Database=protectyou_test;Username=protectyou;Password=dummy");

        Assert.Equal(once, TestDatabase.Derive(once));
    }

    [Theory]
    [InlineData("Host=db.example.com;Database=protectyou;Username=protectyou;Password=dummy")]
    [InlineData("Host=10.0.0.5;Database=protectyou_test;Username=protectyou;Password=dummy")]
    [InlineData("Host=localhost,db.example.com;Database=protectyou_test;Username=protectyou;Password=dummy")]
    [InlineData("Database=protectyou_test;Username=protectyou;Password=dummy")]
    public void The_fixture_refuses_a_host_that_is_not_loopback(string appConnection) =>
        Assert.Throws<InvalidOperationException>(() => TestDatabase.Derive(appConnection));

    [Theory]
    [InlineData("Host=localhost;Database=protectyou;Username=protectyou;Password=dummy")]
    [InlineData("Host=::1;Database=postgres;Username=protectyou;Password=dummy")]
    [InlineData("Host=localhost;Username=protectyou;Password=dummy")]
    [InlineData("not a connection string")]
    public void The_fixture_refuses_any_database_but_protectyou_test(string connection) =>
        Assert.Throws<InvalidOperationException>(() => TestDatabase.EnsureTestTarget(connection));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void The_fixture_refuses_a_missing_app_connection(string? appConnection) =>
        Assert.Throws<InvalidOperationException>(() => TestDatabase.Derive(appConnection));

    [Fact]
    public async Task The_fixture_holds_the_advisory_lock_while_it_is_alive()
    {
        // Code audit T1.08 D2 (Task T1.08a): a second session cannot take the run lock while the fixture holds it.
        await using var connection = await database.OpenConnectionAsync();
        var acquired = (bool?)await TestDatabase.ScalarAsync(
            connection, null, "SELECT pg_try_advisory_lock(@key)", ("key", TestDatabase.AdvisoryLockKey));
        try
        {
            Assert.False(acquired);
        }
        finally
        {
            if (acquired == true)
            {
                // Never leave a stray session lock on a pooled connection.
                await TestDatabase.ScalarAsync(connection, null, "SELECT pg_advisory_unlock(@key)", ("key", TestDatabase.AdvisoryLockKey));
            }
        }
    }

    // ---- The factory's resolved-connection guard ------------------------------------------------------------

    [Fact]
    public async Task The_factory_host_uses_the_test_database()
    {
        await using var factory = new WorkbenchFactory(database);

        var resolved = factory.Services.GetRequiredService<IConfiguration>().GetConnectionString("Workbench");
        Assert.Equal(TestDatabase.DatabaseName, new NpgsqlConnectionStringBuilder(resolved).Database);

        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>();
        Assert.Equal(TestDatabase.DatabaseName, context.Database.GetDbConnection().Database);
        Assert.True(await context.Database.CanConnectAsync(Cancellation));
    }

    [Theory]
    [InlineData("Host=127.0.0.1;Port=1;Database=protectyou;Username=protectyou;Password=dummy")]
    [InlineData("Host=db.example.com;Port=1;Database=protectyou_test;Username=protectyou;Password=dummy")]
    public async Task A_derived_factory_that_overrides_the_connection_is_refused(string connection)
    {
        await using var factory = new WorkbenchFactory(database).WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Workbench"] = connection })));

        var refusal = Assert.Throws<InvalidOperationException>(() => factory.Services);
        Assert.DoesNotContain("Password", refusal.Message, StringComparison.OrdinalIgnoreCase);
    }

    // ---- Helpers ----------------------------------------------------------------------------------------------

    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        for (var at = text.IndexOf(value, StringComparison.Ordinal); at >= 0; at = text.IndexOf(value, at + value.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    private Task<ApiProcessResult> RunMigrateAsync(string environment) =>
        ApiProcessRunner.RunToExitAsync(new ApiProcessOptions
        {
            AspNetCoreEnvironment = environment,
            ConnectionString = database.ConnectionString,
            Arguments = [Program.MigrateVerb],
        });

    /// <summary>Neither output stream carries the password (checked without printing it).</summary>
    private void AssertNoSecret(ApiProcessResult result)
    {
        var password = new NpgsqlConnectionStringBuilder(database.ConnectionString).Password;
        if (!string.IsNullOrEmpty(password))
        {
            Assert.False(result.StandardOutput.Contains(password, StringComparison.Ordinal), "The password appears on standard output.");
            Assert.False(result.StandardError.Contains(password, StringComparison.Ordinal), "The password appears on standard error.");
        }
    }
}
