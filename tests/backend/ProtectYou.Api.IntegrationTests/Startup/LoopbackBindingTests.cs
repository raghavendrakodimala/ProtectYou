using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using ProtectYou.Api.Common;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Startup;

/// <summary>
/// Loopback-only binding (Task T0.06; Security "Environments, binding and start-up checks" step 5, HLD-4, SEC-01,
/// ADR-0013). The in-memory test server binds no socket, so the start-up behaviour is proven against the real
/// Api process on Kestrel, where <c>IServerAddressesFeature</c> lists the addresses actually bound. The required
/// configuration is passed as environment variables with dummy values; no database is contacted at start-up.
/// </summary>
public sealed class LoopbackBindingTests
{
    private static readonly TimeSpan ProcessTimeout = TimeSpan.FromSeconds(60);

    // ---- Address classification ---------------------------------------------------------------------------

    [Theory]
    [InlineData("http://localhost:5080")]
    [InlineData("http://LOCALHOST:5080")]
    [InlineData("http://127.0.0.1:5080")]
    [InlineData("http://127.0.0.2:5080")]
    [InlineData("http://[::1]:5080")]
    [InlineData("https://localhost:5443")]
    public void Loopback_addresses_are_accepted(string address) =>
        Assert.True(LoopbackBindingCheck.IsLoopback(address));

    [Theory]
    [InlineData("http://0.0.0.0:5080")]
    [InlineData("http://*:5080")]
    [InlineData("http://+:5080")]
    [InlineData("http://[::]:5080")]
    [InlineData("http://192.168.1.10:5080")]
    [InlineData("http://claims.example:5080")]
    [InlineData("http://localhost.example:5080")]
    [InlineData("http://unix:/tmp/protectyou.sock")]
    [InlineData("http://pipe:/protectyou")]
    [InlineData("not an address")]
    [InlineData("")]
    public void Non_loopback_addresses_are_refused(string address) =>
        Assert.False(LoopbackBindingCheck.IsLoopback(address));

    // ---- The real process: a non-loopback binding stops the host with exit code 1 --------------------------

    public static TheoryData<string, bool> NonLoopbackBindings => new()
    {
        // URL template ({0} = free port), passed on the command line (true) or as an environment variable (false)
        { "http://0.0.0.0:{0}", false },
        { "http://*:{0}", false },
        { "http://0.0.0.0:{0}", true },
        { "http://*:{0}", true },
    };

    [Theory]
    [MemberData(nameof(NonLoopbackBindings))]
    public async Task Non_loopback_binding_stops_the_host_with_exit_code_1(string urlTemplate, bool onCommandLine)
    {
        var url = string.Format(System.Globalization.CultureInfo.InvariantCulture, urlTemplate, FreePort(IPAddress.Loopback));
        using var api = ApiProcess.Start(url, onCommandLine);

        var exited = await api.WaitForExitAsync(ProcessTimeout);

        Assert.True(exited, "The Api process kept running on a non-loopback address.");
        Assert.Equal(LoopbackBindingCheck.RefusedExitCode, api.ExitCode);
        Assert.Contains("Start-up refused: the host is bound to non-loopback address(es)", api.Output, StringComparison.Ordinal);
    }

    // ---- The real process: loopback bindings start and serve ----------------------------------------------

    [Theory]
    [InlineData("localhost")]
    [InlineData("127.0.0.1")]
    [InlineData("[::1]")]
    public async Task Loopback_binding_starts_and_serves(string host)
    {
        var port = FreePort(host == "[::1]" ? IPAddress.IPv6Loopback : IPAddress.Loopback);
        var url = $"http://{host}:{port}";
        using var api = ApiProcess.Start(url, onCommandLine: false);

        var started = await api.WaitForOutputAsync("Application started.", ProcessTimeout);
        Assert.True(started, $"The Api process did not start on {url}. Output:{Environment.NewLine}{api.Output}");

        using var client = new HttpClient();
        using var response = await client.GetAsync(new Uri($"{url}/api/does-not-exist"), TestContext.Current.CancellationToken);

        // The request reaches the anonymous /api fallback and gets 404, and the host is still running.
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.False(api.HasExited, $"The Api process stopped on {url}. Output:{Environment.NewLine}{api.Output}");
        Assert.DoesNotContain("Start-up refused", api.Output, StringComparison.Ordinal);
    }

    // ---- Helpers ------------------------------------------------------------------------------------------

    private static int FreePort(IPAddress address)
    {
        using var listener = new TcpListener(address, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    /// <summary>The built Api, run as <c>Development</c> with dummy start-up values and one overridden endpoint URL.</summary>
    private sealed class ApiProcess : IDisposable
    {
        private readonly Process process;
        private readonly string documentsRoot;
        private readonly StringBuilder output = new();
        private readonly Lock gate = new();
        private string? awaitedText;
        private TaskCompletionSource<bool>? awaited;

        private ApiProcess(Process process, string documentsRoot)
        {
            this.process = process;
            this.documentsRoot = documentsRoot;
        }

        public string Output
        {
            get
            {
                lock (gate)
                {
                    return output.ToString();
                }
            }
        }

        public bool HasExited => process.HasExited;

        public int ExitCode => process.ExitCode;

        public static ApiProcess Start(string url, bool onCommandLine)
        {
            var apiAssembly = typeof(Program).Assembly.Location;
            var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
            {
                WorkingDirectory = Path.GetDirectoryName(apiAssembly)!,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
            };
            start.ArgumentList.Add(apiAssembly);

            foreach (var name in new[] { "ASPNETCORE_ENVIRONMENT", "DOTNET_ENVIRONMENT", "ASPNETCORE_URLS", "DOTNET_URLS", "ASPNETCORE_HTTP_PORTS", "ASPNETCORE_HTTPS_PORTS" })
            {
                start.Environment.Remove(name);
            }

            start.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";
            start.Environment["ConnectionStrings__Workbench"] = ApiProcessRunner.DummyConnection;
            start.Environment["Demo__Password"] = "not-a-real-secret";

            // Seed-if-empty is off in every child (Security step 4b, R1-1): the dummy connection is never contacted.
            start.Environment["Seeding__SeedOnStart"] = "false";

            // A per-test document root, so no run creates the committed default root under %LOCALAPPDATA% (T3.01f part B).
            var documentsRoot = Path.Combine(Path.GetTempPath(), "protectyou-tests", Guid.NewGuid().ToString("N"));
            start.Environment["Documents__RootPath"] = documentsRoot;
            if (onCommandLine)
            {
                start.ArgumentList.Add($"--Kestrel:Endpoints:Http:Url={url}");
            }
            else
            {
                start.Environment["Kestrel__Endpoints__Http__Url"] = url;
            }

            var process = new Process { StartInfo = start, EnableRaisingEvents = true };
            var api = new ApiProcess(process, documentsRoot);
            process.OutputDataReceived += (_, e) => api.Append(e.Data);
            process.ErrorDataReceived += (_, e) => api.Append(e.Data);
            if (!process.Start())
            {
                throw new InvalidOperationException("The Api process did not start.");
            }

            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            return api;
        }

        public async Task<bool> WaitForExitAsync(TimeSpan timeout)
        {
            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            cancel.CancelAfter(timeout);
            try
            {
                await process.WaitForExitAsync(cancel.Token);
                return true;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }

        public async Task<bool> WaitForOutputAsync(string text, TimeSpan timeout)
        {
            Task<bool> seen;
            lock (gate)
            {
                if (output.ToString().Contains(text, StringComparison.Ordinal))
                {
                    return true;
                }

                awaitedText = text;
                awaited = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                seen = awaited.Task;
            }

            var exited = process.WaitForExitAsync(TestContext.Current.CancellationToken);
            var finished = await Task.WhenAny(seen, exited, Task.Delay(timeout, TestContext.Current.CancellationToken));
            return finished == seen && await seen;
        }

        public void Dispose()
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    process.WaitForExit(ProcessTimeout);
                }
            }
            catch (InvalidOperationException)
            {
                // The process has already exited.
            }

            process.Dispose();
            if (Directory.Exists(documentsRoot))
            {
                Directory.Delete(documentsRoot, recursive: true);
            }
        }

        private void Append(string? line)
        {
            if (line is null)
            {
                return;
            }

            lock (gate)
            {
                output.AppendLine(line);
                if (awaitedText is not null && line.Contains(awaitedText, StringComparison.Ordinal))
                {
                    awaited?.TrySetResult(true);
                }
            }
        }
    }
}
