using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using ProtectYou.Api.Common.Text;

namespace ProtectYou.Api.Common;

/// <summary>
/// Guard of the <c>reseed</c> host verb (design.md Security step 4; HLD-4 "reseed guard"; SEC-02). The verb runs only
/// when the resolved environment is allowed (<c>Development</c> or <c>Demo</c>, as <see cref="EnvironmentGuard"/>) and
/// every host of <c>ConnectionStrings:Workbench</c> is <c>localhost</c>, <c>127.0.0.1</c> or <c>::1</c>. Refusals are
/// <c>Reseed.EnvironmentRefused</c> and <c>Reseed.DatabaseHostNotLoopback</c> read through <see cref="StartupText"/>;
/// the connection string is never echoed. BCL types only (no Infrastructure type, R7.1-1).
/// </summary>
public static class ReseedGuard
{
    /// <summary>Process exit code when the verb is refused.</summary>
    public const int RefusedExitCode = 1;

    private static readonly string[] LoopbackHosts = ["localhost", "127.0.0.1", "::1"];

    // The PostgreSQL connection-string keywords that name the host (the provider's keyword and its alias).
    private static readonly string[] HostKeys = ["Host", "Server"];

    /// <summary>Checks the environment, then the database host.</summary>
    /// <param name="environment">The resolved host environment.</param>
    /// <param name="connectionString">The resolved <c>ConnectionStrings:Workbench</c>.</param>
    /// <param name="refusal">The operator text when the verb is refused; otherwise <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the verb may run.</returns>
    public static bool IsAllowed(IHostEnvironment environment, string? connectionString, [NotNullWhen(false)] out string? refusal)
    {
        ArgumentNullException.ThrowIfNull(environment);

        if (!EnvironmentGuard.AllowedEnvironments.Any(environment.IsEnvironment))
        {
            refusal = StartupText.Format(StartupMessageKeys.ReseedEnvironmentRefused, ("environment", environment.EnvironmentName));
            return false;
        }

        if (!HostsAreLoopback(connectionString))
        {
            refusal = StartupText.Get(StartupMessageKeys.ReseedDatabaseHostNotLoopback);
            return false;
        }

        refusal = null;
        return true;
    }

    /// <summary>
    /// True when the connection string parses and names at least one host, and every listed host (comma-separated, an
    /// optional <c>:port</c> or <c>[ipv6]:port</c> removed) is loopback.
    /// </summary>
    private static bool HostsAreLoopback(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return false;
        }

        var parsed = new DbConnectionStringBuilder();
        try
        {
            parsed.ConnectionString = connectionString;
        }
        catch (ArgumentException)
        {
            return false;
        }

        var hostValues = HostKeys
            .Where(parsed.ContainsKey)
            .Select(key => Convert.ToString(parsed[key], System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty)
            .ToList();
        if (hostValues.Count == 0)
        {
            return false;
        }

        var hosts = hostValues.SelectMany(value => value.Split(',', StringSplitOptions.TrimEntries)).ToList();
        return hosts.Count > 0 && hosts.All(host => LoopbackHosts.Contains(HostName(host), StringComparer.OrdinalIgnoreCase));
    }

    private static string HostName(string host)
    {
        if (host.StartsWith('['))
        {
            var end = host.IndexOf(']', StringComparison.Ordinal);
            return end < 0 ? host : host[1..end];
        }

        // One colon is a port; several colons are a bare IPv6 address.
        var colon = host.IndexOf(':', StringComparison.Ordinal);
        return colon >= 0 && colon == host.LastIndexOf(':') ? host[..colon] : host;
    }
}
