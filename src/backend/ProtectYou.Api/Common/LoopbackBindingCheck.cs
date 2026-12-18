using System.Net;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using ProtectYou.Api.Common.Text;

namespace ProtectYou.Api.Common;

/// <summary>
/// Loopback-only binding (Security "Environments, binding and start-up checks" step 5; HLD-4; SEC-01; ADR-0013).
/// Runs once the server has bound its addresses (<see cref="IHostedLifecycleService.StartedAsync"/>), reads
/// <see cref="IServerAddressesFeature"/> and stops the host with exit code 1 if any bound address is not loopback.
/// This catches a <c>Kestrel:Endpoints:&lt;name&gt;:Url</c> override (from appsettings, the
/// <c>Kestrel__Endpoints__Http__Url</c> environment variable or the <c>--Kestrel:Endpoints:Http:Url=</c> argument),
/// and any extra endpoint, bound to <c>*</c>, <c>+</c>, <c>0.0.0.0</c> or a real network interface. While
/// <c>Kestrel:Endpoints</c> is configured Kestrel ignores <c>ASPNETCORE_URLS</c> and <c>--urls</c>, and the Api has
/// no launch profile.
/// </summary>
/// <remarks>
/// The exit code is reported through <see cref="Environment.ExitCode"/>, which the entry point returns after the
/// host has stopped. The operator text (<c>Startup.NonLoopbackBinding</c>) goes to standard error, the same channel as
/// the environment guard; the log entry uses a constant developer template. A server without an address feature
/// (the in-memory test server) binds no socket, so there is nothing to check.
/// </remarks>
public sealed partial class LoopbackBindingCheck(
    IServer server,
    IHostApplicationLifetime lifetime,
    ILogger<LoopbackBindingCheck> logger) : IHostedLifecycleService
{
    /// <summary>Process exit code when a non-loopback address is bound.</summary>
    public const int RefusedExitCode = 1;

    /// <summary>
    /// True when a bound address is on the loopback interface: the host name <c>localhost</c> or a loopback IP
    /// address (<c>127.0.0.0/8</c>, <c>::1</c>). Wildcards (<c>*</c>, <c>+</c>), any-addresses (<c>0.0.0.0</c>,
    /// <c>[::]</c>), other host names, Unix sockets, named pipes and unparsable addresses are not loopback.
    /// </summary>
    /// <param name="address">A bound address as listed by <see cref="IServerAddressesFeature.Addresses"/>.</param>
    /// <returns><see langword="true"/> when the address is loopback.</returns>
    public static bool IsLoopback(string address)
    {
        if (string.IsNullOrWhiteSpace(address))
        {
            return false;
        }

        BindingAddress parsed;
        try
        {
            parsed = BindingAddress.Parse(address);
        }
        catch (FormatException)
        {
            return false;
        }

        if (parsed.IsUnixPipe || parsed.IsNamedPipe)
        {
            return false;
        }

        var host = parsed.Host;
        if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var ip = host.StartsWith('[') && host.EndsWith(']') ? host[1..^1] : host;
        return IPAddress.TryParse(ip, out var parsedIp) && IPAddress.IsLoopback(parsedIp);
    }

    /// <inheritdoc />
    public async Task StartedAsync(CancellationToken cancellationToken)
    {
        var addresses = server.Features.Get<IServerAddressesFeature>()?.Addresses;
        if (addresses is null)
        {
            return;
        }

        var refused = addresses.Where(address => !IsLoopback(address)).ToList();
        if (refused.Count == 0)
        {
            return;
        }

        var joined = StartupText.Join(refused);
        LogNonLoopbackBinding(logger, joined);
        // Not cancellable on purpose: the operator text must be written even if start-up is being cancelled.
        await Console.Error.WriteLineAsync(
            StartupText.Format(StartupMessageKeys.NonLoopbackBinding, ("addresses", joined)),
            CancellationToken.None);
        Environment.ExitCode = RefusedExitCode;
        lifetime.StopApplication();
    }

    /// <inheritdoc />
    public Task StartingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(
        EventId = 1,
        Level = LogLevel.Critical,
        Message = "Non-loopback binding refused: {Addresses}")]
    private static partial void LogNonLoopbackBinding(ILogger logger, string addresses);
}
