using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using ProtectYou.Api.Common;
using ProtectYou.Api.Common.Text;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Seeding;

/// <summary>
/// Task T3.04: <see cref="ReseedGuard"/> (design.md Security step 4; HLD-4 "reseed guard"; SEC-02). The verb is allowed
/// only in <c>Development</c> or <c>Demo</c> and only when every database host is loopback; each refusal is its
/// <c>Reseed.*</c> resource text and never echoes the connection string. Needs no database: the child-process case uses
/// a non-loopback host that the guard refuses before any connection is opened.
/// </summary>
public sealed class ReseedGuardTests
{
    private const string Password = "not-a-real-secret";

    public static TheoryData<string> LoopbackConnections => new()
    {
        $"Host=localhost;Port=5432;Database=protectyou;Username=protectyou;Password={Password}",
        $"Host=127.0.0.1;Database=protectyou;Username=protectyou;Password={Password}",
        $"Host=::1;Database=protectyou;Username=protectyou;Password={Password}",
        $"Host=[::1]:5432;Database=protectyou;Username=protectyou;Password={Password}",
        $"Host=localhost:5432,127.0.0.1;Database=protectyou;Username=protectyou;Password={Password}",
        $"Server=LOCALHOST;Database=protectyou;Username=protectyou;Password={Password}",
    };

    public static TheoryData<string> NonLoopbackConnections => new()
    {
        $"Host=192.0.2.10;Database=protectyou;Username=protectyou;Password={Password}",
        $"Host=db.example.test;Database=protectyou;Username=protectyou;Password={Password}",
        $"Host=localhost,192.0.2.10;Database=protectyou;Username=protectyou;Password={Password}",
        $"Host=0.0.0.0;Database=protectyou;Username=protectyou;Password={Password}",
        $"Database=protectyou;Username=protectyou;Password={Password}",
        $"Host=;Database=protectyou;Username=protectyou;Password={Password}",
        "Host=localhost;Database=\"unterminated",
        string.Empty,
    };

    [Theory]
    [MemberData(nameof(LoopbackConnections))]
    public void A_loopback_host_is_allowed_in_Development_and_Demo(string connection)
    {
        Assert.True(ReseedGuard.IsAllowed(new StubEnvironment("Development"), connection, out var development));
        Assert.Null(development);
        Assert.True(ReseedGuard.IsAllowed(new StubEnvironment("Demo"), connection, out var demo));
        Assert.Null(demo);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void Any_other_environment_is_refused_with_the_resource_text(string environment)
    {
        var allowed = ReseedGuard.IsAllowed(new StubEnvironment(environment), $"Host=localhost;Password={Password}", out var refusal);

        Assert.False(allowed);
        Assert.Equal(StartupText.Format(StartupMessageKeys.ReseedEnvironmentRefused, ("environment", environment)), refusal);
        Assert.StartsWith("Reseed refused:", refusal, StringComparison.Ordinal);
        Assert.DoesNotContain(Password, refusal, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(NonLoopbackConnections))]
    public void A_non_loopback_missing_or_unparsable_host_is_refused_without_echoing_the_connection(string connection)
    {
        var allowed = ReseedGuard.IsAllowed(new StubEnvironment("Development"), connection, out var refusal);

        Assert.False(allowed);
        Assert.Equal(StartupText.Get(StartupMessageKeys.ReseedDatabaseHostNotLoopback), refusal);
        Assert.StartsWith("Reseed refused:", refusal, StringComparison.Ordinal);
        Assert.DoesNotContain(Password, refusal, StringComparison.Ordinal);
        Assert.DoesNotContain("192.0.2.10", refusal, StringComparison.Ordinal);
        Assert.DoesNotContain("example", refusal, StringComparison.Ordinal);
    }

    [Fact]
    public void A_missing_connection_string_is_refused()
    {
        Assert.False(ReseedGuard.IsAllowed(new StubEnvironment("Development"), null, out var refusal));
        Assert.Equal(StartupText.Get(StartupMessageKeys.ReseedDatabaseHostNotLoopback), refusal);
    }

    [Fact]
    public async Task The_reseed_verb_against_a_non_loopback_host_exits_1_with_the_refusal_and_no_echo()
    {
        const string connection = "Host=192.0.2.10;Port=5432;Database=protectyou;Username=protectyou;Password=" + Password;

        var result = await ApiProcessRunner.RunToExitAsync(new ApiProcessOptions
        {
            ConnectionString = connection,
            Arguments = [Program.ReseedVerb],
        });

        Assert.Equal(ReseedGuard.RefusedExitCode, result.ExitCode);
        Assert.Contains(StartupText.Get(StartupMessageKeys.ReseedDatabaseHostNotLoopback), result.StandardError, StringComparison.Ordinal);
        Assert.DoesNotContain(StartupText.Format(StartupMessageKeys.VerbReseedCompleted, ("claims", "31")), result.StandardOutput, StringComparison.Ordinal);
        Assert.DoesNotContain(Password, result.StandardOutput + result.StandardError, StringComparison.Ordinal);
        Assert.DoesNotContain("192.0.2.10", result.StandardOutput + result.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_reseed_verb_with_an_invalid_step_3_setting_fails_before_the_guard()
    {
        // A non-loopback host as well: if the guard ran first, its refusal would appear instead.
        var result = await ApiProcessRunner.RunToExitAsync(new ApiProcessOptions
        {
            ConnectionString = "Host=192.0.2.10;Database=protectyou;Username=protectyou;Password=" + Password,
            DemoPassword = null,
            Arguments = [Program.ReseedVerb],
        });

        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains(StartupText.Get(StartupMessageKeys.DemoPasswordMissing), result.StandardError, StringComparison.Ordinal);
        Assert.DoesNotContain(StartupText.Get(StartupMessageKeys.ReseedDatabaseHostNotLoopback), result.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public void Reseed_is_a_host_verb() =>
        Assert.Equal(Program.ReseedVerb, Program.HostVerb(["--contentRoot", "C:\\x", "reseed"]));

    private sealed class StubEnvironment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;

        public string ApplicationName { get; set; } = "ProtectYou.Api";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
