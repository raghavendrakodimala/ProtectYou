using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ProtectYou.Api.IntegrationTests.Infrastructure;

/// <summary>
/// Runs the built Api as a separate process until it exits, for every test that expects start-up to be refused
/// (Task T3.01f; design.md "Refused-start tests run the real process", F-1; LD-30 D1). <c>Program</c> is unchanged:
/// it keeps <c>await app.RunAsync();</c>, so a refused start disposes the host and flushes the console logger, and the
/// runtime writes the unhandled <c>OptionsValidationException</c> to standard error. No in-memory host is involved,
/// so the <c>WebApplicationFactory</c> races on refused starts cannot occur.
/// </summary>
/// <remarks>
/// Each run uses its own content root under the temporary folder holding copies of the committed
/// <c>appsettings.json</c> (optionally edited) and <c>appsettings.Development.json</c>, passed with
/// <c>--contentRoot</c>, and its own document root (<c>protectyou-tests/&lt;guid&gt;</c>) unless the test gives one.
/// Both folders are deleted after the run. Values are passed as environment variables, which come after user-secrets
/// (Security step 2), so a blank value hides any user-secret on the machine. Only dummy values are used, except in the
/// <c>migrate</c> tests of the <see cref="TestDatabase"/> collection, which pass the checked test connection in the child's
/// environment only (design.md Migration plan, "migrate verb and fixture rulings" item 2).
/// </remarks>
public static class ApiProcessRunner
{
    /// <summary>
    /// A dummy, unreachable connection string (port 1 on loopback; design.md Security "Environments" step 4, R1-3): an
    /// accidental connection fails fast and never waits on a locked test run. No database is contacted by a refused start.
    /// </summary>
    public const string DummyConnection = "Host=127.0.0.1;Port=1;Database=protectyou_test;Username=protectyou;Password=not-a-real-secret";

    /// <summary>A dummy demo password.</summary>
    public const string DummyDemoPassword = "demo-secret-value";

    private const string ValidationLinePrefix = "Unhandled exception. Microsoft.Extensions.Options.OptionsValidationException: ";
    private const string FailureSeparator = "; Start-up refused:";

    private static readonly TimeSpan ProcessTimeout = TimeSpan.FromSeconds(60);
    private static readonly JsonDocumentOptions JsonOptions = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <summary>Runs the Api with <paramref name="options"/> and waits for it to exit (at most 60 s, then the process tree is killed).</summary>
    /// <param name="options">The run's configuration.</param>
    /// <returns>The exit code, both output streams and the options validation message split into its failures.</returns>
    public static async Task<ApiProcessResult> RunToExitAsync(ApiProcessOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var testsRoot = Path.Combine(Path.GetTempPath(), "protectyou-tests");
        var contentRoot = Path.Combine(testsRoot, "content-" + Guid.NewGuid().ToString("N"));
        var defaultDocumentsRoot = Path.Combine(testsRoot, Guid.NewGuid().ToString("N"));
        var cancellation = TestContext.Current.CancellationToken;
        try
        {
            await WriteContentRootAsync(contentRoot, options.EditAppSettings, cancellation);

            var apiAssembly = typeof(Program).Assembly.Location;
            var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
            {
                WorkingDirectory = Path.GetDirectoryName(apiAssembly)!,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
            };
            start.ArgumentList.Add(apiAssembly);
            start.ArgumentList.Add("--contentRoot");
            start.ArgumentList.Add(contentRoot);
            if (options.WebRoot is not null)
            {
                start.ArgumentList.Add("--webroot");
                start.ArgumentList.Add(options.WebRoot);
            }

            foreach (var argument in options.Arguments)
            {
                start.ArgumentList.Add(argument);
            }

            start.Environment.Remove("ASPNETCORE_ENVIRONMENT");
            start.Environment.Remove("DOTNET_ENVIRONMENT");
            SetIfNotNull(start, "ASPNETCORE_ENVIRONMENT", options.AspNetCoreEnvironment);
            SetIfNotNull(start, "DOTNET_ENVIRONMENT", options.DotnetEnvironment);

            // A null or blank secret is passed as an empty variable, which overrides any user-secret on the machine.
            start.Environment["ConnectionStrings__Workbench"] = options.ConnectionString ?? string.Empty;
            start.Environment["Demo__Password"] = options.DemoPassword ?? string.Empty;
            start.Environment["Documents__RootPath"] = options.DocumentsRootPath ?? defaultDocumentsRoot;
            // Seed-if-empty is off in every child (Security step 4b, R1-1).
            start.Environment["Seeding__SeedOnStart"] = "false";
            start.Environment.Remove("Auth__TokenLifetime");
            SetIfNotNull(start, "Auth__TokenLifetime", options.TokenLifetime);

            using var process = CrashReporting.StartWithoutErrorReporting(start);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            timeout.CancelAfter(ProcessTimeout);

            var standardError = process.StandardError.ReadToEndAsync(timeout.Token);
            var standardOutput = process.StandardOutput.ReadToEndAsync(timeout.Token);
            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                throw new TimeoutException("The Api process kept running: start-up was not refused.");
            }

            var error = await standardError;
            var validationMessage = ValidationMessageOf(error);
            return new ApiProcessResult(
                process.ExitCode,
                await standardOutput,
                error,
                validationMessage,
                validationMessage is null ? [] : SplitFailures(validationMessage));
        }
        finally
        {
            DeleteIfExists(contentRoot);
            DeleteIfExists(defaultDocumentsRoot);
        }
    }

    private static async Task WriteContentRootAsync(string contentRoot, Action<JsonNode>? edit, CancellationToken cancellation)
    {
        Directory.CreateDirectory(contentRoot);
        var source = Path.Combine(TestSupport.RepositoryRoot(), "src", "backend", "ProtectYou.Api");

        var settings = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(source, "appsettings.json"), cancellation), documentOptions: JsonOptions)!;
        edit?.Invoke(settings);
        await File.WriteAllTextAsync(Path.Combine(contentRoot, "appsettings.json"), settings.ToJsonString(), cancellation);

        File.Copy(Path.Combine(source, "appsettings.Development.json"), Path.Combine(contentRoot, "appsettings.Development.json"));
    }

    private static string? ValidationMessageOf(string standardError)
    {
        foreach (var line in standardError.Split('\n'))
        {
            var start = line.IndexOf(ValidationLinePrefix, StringComparison.Ordinal);
            if (start >= 0)
            {
                return line[(start + ValidationLinePrefix.Length)..].TrimEnd('\r');
            }
        }

        return null;
    }

    /// <summary>Splits the joined message before each <c>; Start-up refused:</c> (every configuration message starts with it).</summary>
    private static string[] SplitFailures(string message)
    {
        var failures = new List<string>();
        var from = 0;
        for (var at = message.IndexOf(FailureSeparator, StringComparison.Ordinal); at >= 0; at = message.IndexOf(FailureSeparator, from, StringComparison.Ordinal))
        {
            failures.Add(message[from..at]);
            from = at + 2;
        }

        failures.Add(message[from..]);
        return [.. failures];
    }

    private static void SetIfNotNull(ProcessStartInfo start, string name, string? value)
    {
        if (value is not null)
        {
            start.Environment[name] = value;
        }
    }

    private static void DeleteIfExists(string folder) => TestFolders.DeleteTolerantly(folder);

    /// <summary>
    /// A refused start ends with an unhandled exception. On Windows that starts Windows Error Reporting for the child,
    /// which took from several seconds to over a minute per process and made runs time out. A child inherits the
    /// process error mode at creation, and other code in the test process changes that mode while tests run, so the
    /// runner adds <c>SEM_FAILCRITICALERRORS</c> and <c>SEM_NOGPFAULTERRORBOX</c> (as interactive shells set them)
    /// right before each start, under one lock. The exit code and both output streams are unchanged. Test process
    /// only; never in the Api.
    /// </summary>
    private static class CrashReporting
    {
        private const uint FailCriticalErrors = 0x0001;
        private const uint NoGpFaultErrorBox = 0x0002;
        private static readonly Lock Gate = new();

        public static Process StartWithoutErrorReporting(ProcessStartInfo start)
        {
            lock (Gate)
            {
                if (OperatingSystem.IsWindows())
                {
                    _ = SetErrorMode(GetErrorMode() | FailCriticalErrors | NoGpFaultErrorBox);
                }

                return Process.Start(start) ?? throw new InvalidOperationException("The Api process did not start.");
            }
        }

        [DllImport("kernel32.dll")]
        private static extern uint GetErrorMode();

        [DllImport("kernel32.dll")]
        private static extern uint SetErrorMode(uint mode);
    }
}

/// <summary>The configuration of one <see cref="ApiProcessRunner"/> run. Defaults give a valid start-up configuration.</summary>
public sealed record ApiProcessOptions
{
    /// <summary>Edits the copy of the committed <c>appsettings.json</c>.</summary>
    public Action<JsonNode>? EditAppSettings { get; init; }

    /// <summary><c>ConnectionStrings__Workbench</c>; null is passed as an empty value.</summary>
    public string? ConnectionString { get; init; } = ApiProcessRunner.DummyConnection;

    /// <summary><c>Demo__Password</c>; null is passed as an empty value.</summary>
    public string? DemoPassword { get; init; } = ApiProcessRunner.DummyDemoPassword;

    /// <summary><c>Documents__RootPath</c>; null means a per-run folder under <c>protectyou-tests</c>, deleted afterwards.</summary>
    public string? DocumentsRootPath { get; init; }

    /// <summary><c>Auth__TokenLifetime</c>; null keeps the value of <c>appsettings.json</c>.</summary>
    public string? TokenLifetime { get; init; }

    /// <summary>Passed as <c>--webroot</c> when set.</summary>
    public string? WebRoot { get; init; }

    /// <summary><c>ASPNETCORE_ENVIRONMENT</c>; null leaves it unset.</summary>
    public string? AspNetCoreEnvironment { get; init; } = "Development";

    /// <summary><c>DOTNET_ENVIRONMENT</c>; null leaves it unset.</summary>
    public string? DotnetEnvironment { get; init; }

    /// <summary>Extra command-line arguments.</summary>
    public IReadOnlyList<string> Arguments { get; init; } = [];
}

/// <summary>The outcome of one <see cref="ApiProcessRunner"/> run.</summary>
/// <param name="ExitCode">The process exit code.</param>
/// <param name="StandardOutput">Everything written to standard output.</param>
/// <param name="StandardError">Everything written to standard error.</param>
/// <param name="ValidationMessage">The rest of the <c>Unhandled exception. …OptionsValidationException: </c> line, or null.</param>
/// <param name="Failures">The validation message split before each <c>; Start-up refused:</c>.</param>
public sealed record ApiProcessResult(int ExitCode, string StandardOutput, string StandardError, string? ValidationMessage, IReadOnlyList<string> Failures);
