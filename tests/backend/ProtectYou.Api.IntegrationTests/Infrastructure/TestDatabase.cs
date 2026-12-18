using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;
using ProtectYou.Infrastructure.Persistence;

namespace ProtectYou.Api.IntegrationTests.Infrastructure;

/// <summary>
/// The integration-test database <c>protectyou_test</c> (HLD-8.3: real local PostgreSQL, migrated once per run, run
/// serially; design.md Security "Environments, binding and start-up checks" step 4, Q-01; Task T1.08).
/// </summary>
/// <remarks>
/// The connection is derived from <c>ConnectionStrings:Workbench</c> read from the app's own sources (the Api project's
/// user-secrets, then environment variables, as <c>Program</c> step 2 reads them): <c>Database</c> is set to
/// <c>protectyou_test</c> with <see cref="NpgsqlConnectionStringBuilder"/> (idempotent in CI, where the value already
/// names it), then the fixture refuses any host that is not loopback and any database other than
/// <c>protectyou_test</c>. <see cref="WorkbenchFactory"/> hands the result to the host with
/// its in-memory app configuration and checks what the host resolved. No new configuration key. The connection string is
/// a secret: it never appears in an exception message, an assertion or a log line.
/// <para>
/// One run at a time per machine (RK-5, parallel worktrees): <see cref="InitializeAsync"/> takes
/// <c>pg_advisory_lock(<see cref="AdvisoryLockKey"/>)</c> on a dedicated connection and holds it until
/// <see cref="DisposeAsync"/>; under the lock it checks that the server's <c>current_database()</c> is
/// <c>protectyou_test</c>, drops the eight schemas and the migrations history, and migrates to the latest migration.
/// </para>
/// </remarks>
public sealed class TestDatabase : IAsyncLifetime
{
    /// <summary>The constant key of the cross-process advisory lock that serializes test runs on this machine.</summary>
    public const long AdvisoryLockKey = 0x5052_4F54_4543_5459; // "PROTECTY"

    /// <summary>Constant reset SQL: the eight schemas the migrations create, and the migrations history.</summary>
    internal const string ResetSql =
        "DROP SCHEMA IF EXISTS \"identity\", \"policy\", \"repairer_network\", \"claims\", \"documents\", \"communications\", \"audit\", \"platform\" CASCADE; "
        + "DROP TABLE IF EXISTS public.\"__EFMigrationsHistory\";";

    /// <summary>The name of the serial test collection that shares this fixture.</summary>
    public const string Collection = "Test database";

    /// <summary>The only database the integration tests may touch.</summary>
    public const string DatabaseName = "protectyou_test";

    private static readonly string[] LoopbackHosts = ["localhost", "127.0.0.1", "::1"];

    private NpgsqlConnection? lockConnection;

    /// <summary>Derives and checks the connection; nothing is contacted until <see cref="InitializeAsync"/>.</summary>
    public TestDatabase()
    {
        var configuration = new ConfigurationBuilder()
            .AddUserSecrets<Program>(optional: true)
            .AddEnvironmentVariables()
            .Build();
        ConnectionString = Derive(configuration.GetConnectionString("Workbench"));
    }

    /// <summary>The checked <c>protectyou_test</c> connection string (a secret: never print it).</summary>
    public string ConnectionString { get; }

    /// <summary>
    /// Sets <c>Database</c> to <c>protectyou_test</c> on the app's connection string, then checks the result with
    /// <see cref="EnsureTestTarget"/>.
    /// </summary>
    /// <param name="appConnectionString">The app's <c>ConnectionStrings:Workbench</c>.</param>
    /// <returns>The derived connection string.</returns>
    /// <exception cref="InvalidOperationException">The value is missing or does not parse, or the check refuses it.</exception>
    public static string Derive(string? appConnectionString)
    {
        if (string.IsNullOrWhiteSpace(appConnectionString))
        {
            throw new InvalidOperationException(
                "ConnectionStrings:Workbench is not set in the Api user-secrets or the environment; the integration tests derive the protectyou_test connection from it.");
        }

        NpgsqlConnectionStringBuilder builder;
        try
        {
            builder = new NpgsqlConnectionStringBuilder(appConnectionString) { Database = DatabaseName };
        }
        catch (ArgumentException)
        {
            // The parser's message may quote the value, so it is not passed on.
            throw new InvalidOperationException("ConnectionStrings:Workbench is not a valid PostgreSQL connection string.");
        }

        EnsureTestTarget(builder.ConnectionString);
        return builder.ConnectionString;
    }

    /// <summary>
    /// Refuses a connection whose host is not loopback (<c>localhost</c>, <c>127.0.0.1</c>, <c>::1</c>; every host when
    /// several are listed) or whose database is not <c>protectyou_test</c>.
    /// </summary>
    /// <param name="connectionString">The connection string to check.</param>
    /// <exception cref="InvalidOperationException">The host or the database is refused.</exception>
    public static void EnsureTestTarget(string connectionString)
    {
        NpgsqlConnectionStringBuilder builder;
        try
        {
            builder = new NpgsqlConnectionStringBuilder(connectionString);
        }
        catch (ArgumentException)
        {
            // The parser's message may quote the value, so it is not passed on.
            throw new InvalidOperationException("The integration-test connection string is not a valid PostgreSQL connection string.");
        }

        var hosts = (builder.Host ?? string.Empty).Split(',', StringSplitOptions.TrimEntries);
        if (hosts.Any(host => !LoopbackHosts.Contains(host.Trim('[', ']'), StringComparer.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException("The integration-test database host must be loopback (localhost, 127.0.0.1 or ::1).");
        }

        if (!string.Equals(builder.Database, DatabaseName, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"The integration tests may use only the database {DatabaseName}.");
        }
    }

    /// <summary>
    /// Refuses to go on unless the server says the connection is on <c>protectyou_test</c> (checked before any drop).
    /// </summary>
    /// <param name="connection">An open connection.</param>
    /// <returns>A task that completes when the check passed.</returns>
    /// <exception cref="InvalidOperationException">The server reports another database.</exception>
    public static async Task EnsureServerDatabaseAsync(NpgsqlConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);

        await using var command = new NpgsqlCommand("SELECT current_database()", connection);
        var name = await command.ExecuteScalarAsync(TestContext.Current.CancellationToken) as string;
        if (!string.Equals(name, DatabaseName, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"The server is not on {DatabaseName}; nothing is dropped.");
        }
    }

    /// <summary>
    /// Takes the advisory lock, then resets and migrates <c>protectyou_test</c> once per run (HLD-8.3, RK-5).
    /// </summary>
    /// <returns>A task that completes when the database is at the latest migration.</returns>
    public async ValueTask InitializeAsync()
    {
        var cancellation = TestContext.Current.CancellationToken;
        lockConnection = await OpenConnectionAsync();

        await using (var take = new NpgsqlCommand("SELECT pg_advisory_lock(@key)", lockConnection))
        {
            take.Parameters.AddWithValue("key", AdvisoryLockKey);
            await take.ExecuteNonQueryAsync(cancellation);
        }

        await EnsureServerDatabaseAsync(lockConnection);
        await using (var reset = new NpgsqlCommand(ResetSql, lockConnection))
        {
            await reset.ExecuteNonQueryAsync(cancellation);
        }

        await using var context = CreateContext();
        await context.Database.MigrateAsync(cancellation);
    }

    /// <summary>Closes the lock connection, which releases the advisory lock.</summary>
    /// <returns>A task that completes when the connection is closed.</returns>
    public async ValueTask DisposeAsync()
    {
        if (lockConnection is not null)
        {
            await lockConnection.DisposeAsync();
            lockConnection = null;
        }
    }

    /// <summary>A context on its own connection to <c>protectyou_test</c>.</summary>
    /// <returns>The context; the caller disposes it.</returns>
    public WorkbenchDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<WorkbenchDbContext>().UseNpgsql(ConnectionString).Options);

    /// <summary>
    /// A context on <paramref name="connection"/>, enlisted in <paramref name="transaction"/>, so several contexts and
    /// raw commands share one transaction that the test rolls back (nothing is left behind).
    /// </summary>
    /// <param name="connection">An open connection from <see cref="OpenConnectionAsync"/>.</param>
    /// <param name="transaction">The test's transaction on that connection.</param>
    /// <returns>The context; the caller disposes it (the connection stays open).</returns>
    public static WorkbenchDbContext CreateContext(NpgsqlConnection connection, NpgsqlTransaction transaction)
    {
        var context = new WorkbenchDbContext(new DbContextOptionsBuilder<WorkbenchDbContext>().UseNpgsql(connection).Options);
        context.Database.UseTransaction(transaction);
        return context;
    }

    /// <summary>Runs constant SQL with named parameters and returns its first value (<see cref="DBNull"/> as null).</summary>
    /// <param name="connection">An open connection.</param>
    /// <param name="transaction">The transaction to enlist in, or null.</param>
    /// <param name="sql">Constant SQL.</param>
    /// <param name="parameters">Named parameter values.</param>
    /// <returns>The first column of the first row, or null.</returns>
    public static async Task<object?> ScalarAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, string sql, params (string Name, object? Value)[] parameters)
    {
        await using var command = Command(connection, transaction, sql, parameters);
        var value = await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
        return value is DBNull ? null : value;
    }

    /// <summary>Runs constant SQL with named parameters.</summary>
    /// <param name="connection">An open connection.</param>
    /// <param name="transaction">The transaction to enlist in, or null.</param>
    /// <param name="sql">Constant SQL.</param>
    /// <param name="parameters">Named parameter values.</param>
    /// <returns>The number of rows affected.</returns>
    public static async Task<int> ExecuteAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, string sql, params (string Name, object? Value)[] parameters)
    {
        await using var command = Command(connection, transaction, sql, parameters);
        return await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Opens a connection to <c>protectyou_test</c>.</summary>
    /// <returns>The open connection; the caller disposes it.</returns>
    public async Task<NpgsqlConnection> OpenConnectionAsync()
    {
        var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        return connection;
    }

    private static NpgsqlCommand Command(NpgsqlConnection connection, NpgsqlTransaction? transaction, string sql, (string Name, object? Value)[] parameters)
    {
        var command = new NpgsqlCommand(sql, connection, transaction);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        return command;
    }
}

/// <summary>
/// The serial collection of every test that uses <c>protectyou_test</c> (HLD-8.3 "run serially"): its classes share one
/// <see cref="TestDatabase"/> and never run in parallel with each other or with any other collection.
/// </summary>
[CollectionDefinition(TestDatabase.Collection, DisableParallelization = true)]
public sealed class TestDatabaseCollection : ICollectionFixture<TestDatabase>;
