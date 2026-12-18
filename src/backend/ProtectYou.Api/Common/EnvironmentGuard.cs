using System.Diagnostics.CodeAnalysis;
using ProtectYou.Api.Common.Text;

namespace ProtectYou.Api.Common;

/// <summary>
/// Environment allow-list (Security "Environments, binding and start-up checks" step 1; HLD-4; SEC-02, SEC-22).
/// The host starts only as <c>Development</c> or <c>Demo</c>. The guard reads the resolved
/// <see cref="IHostEnvironment.EnvironmentName"/> (<c>builder.Environment</c>), never a raw variable, so the result
/// is the same whichever source set the name: <c>ASPNETCORE_ENVIRONMENT</c>, <c>DOTNET_ENVIRONMENT</c>,
/// <c>--environment</c> or <c>WebApplicationFactory</c>.
/// </summary>
public static class EnvironmentGuard
{
    /// <summary>Process exit code when start-up is refused.</summary>
    public const int RefusedExitCode = 1;

    /// <summary>The only environment names the host starts as.</summary>
    public static IReadOnlyList<string> AllowedEnvironments { get; } = [Environments.Development, "Demo"];

    /// <summary>
    /// Checks the resolved environment against the allow-list, with the same name comparison as
    /// <see cref="HostEnvironmentEnvExtensions.IsEnvironment"/>.
    /// </summary>
    /// <param name="environment">The resolved host environment (<c>builder.Environment</c>).</param>
    /// <param name="refusal">The start-up refusal message (from <c>Startup.EnvironmentRefused</c>) when the environment is not allowed; otherwise <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the host may start.</returns>
    public static bool IsAllowed(IHostEnvironment environment, [NotNullWhen(false)] out string? refusal)
    {
        ArgumentNullException.ThrowIfNull(environment);

        foreach (var allowed in AllowedEnvironments)
        {
            if (environment.IsEnvironment(allowed))
            {
                refusal = null;
                return true;
            }
        }

        refusal = StartupText.Format(
            StartupMessageKeys.EnvironmentRefused,
            ("environment", environment.EnvironmentName),
            ("allowedEnvironments", StartupText.JoinOr(AllowedEnvironments)));
        return false;
    }
}
