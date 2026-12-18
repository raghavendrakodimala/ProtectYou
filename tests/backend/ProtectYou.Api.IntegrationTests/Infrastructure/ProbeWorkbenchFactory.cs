using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Security.Claims;
using Microsoft.AspNetCore.RateLimiting;
using ProtectYou.Api.Common;
using ProtectYou.Api.Common.Limits;
using ProtectYou.Domain.Claims;

namespace ProtectYou.Api.IntegrationTests.Infrastructure;

/// <summary>
/// Test-only <see cref="WorkbenchFactory"/> variant with probe endpoints (Task T3.02; TA-07, TB-05; LLD-H54 H54-7).
/// A test <see cref="IStartupFilter"/>, active in <c>Development</c> only, adds a small probe routing step in front of
/// the application's pipeline: it selects a probe endpoint for <c>/probe/*</c> and then hands the request to the
/// application's own pipeline, whose exception handler, request localization (and, once added, authentication,
/// authorization, timeouts and rate limiter) run as for any endpoint, and whose endpoint middleware executes the probe.
/// So the throwing probe's 500 comes from the app's <c>GlobalExceptionHandler</c>, never from the probe set-up.
/// The probes are never in the application's <c>EndpointDataSource</c> (not in AUTH-COVERAGE or RATE-COVERAGE).
/// </summary>
/// <remarks>
/// Probes: <c>GET /probe/throw</c> throws; <c>GET /probe/record</c> returns a record with a PascalCase property and an
/// enumeration; <c>POST /probe/json</c> binds a JSON body and validates its DataAnnotations (rule tokens as
/// <c>ErrorMessage</c>), answering a failure with the framework's <see cref="HttpValidationProblemDetails"/>;
/// <c>GET /probe/slow</c> awaits <see cref="SlowProbeDelay"/> while honouring the request token, with no rate-limit
/// policy and no timeout (QH54-06; T3.02a attaches its policy and timeout); <c>GET /probe/empty-404</c> returns 404
/// with no body (T3.02b: the 413 writer leaves other empty responses alone). T3.02a adds the <c>reads</c> policy and the
/// <c>default</c> timeout to <c>/probe/slow</c> and the <c>commands</c> policy and <c>default</c> timeout to
/// <c>POST /probe/adjuster</c>, and adds <c>GET /probe/gate</c> (<c>reads</c>, <c>default</c>; signals
/// <see cref="GateEntered"/>, then awaits <see cref="ReleaseGate"/> while honouring the request token) and
/// <c>GET /probe/sign-in</c> (<c>sign-in</c>, anonymous). A request header <see cref="ProbeUserHeader"/> signs an
/// anonymous probe request in as that user (the <c>sub</c> claim) in front of the app's pipeline, so the per-user
/// partitions can be tested without a database. The factory also supplies the two required
/// start-up values, captures every log entry in <see cref="Logs"/>, and records each finished request (status and
/// path) in <see cref="Completed"/> after the application's pipeline has returned.
/// </remarks>
public sealed class ProbeWorkbenchFactory : WorkbenchFactory
{
    private readonly bool hasDatabase;

    /// <summary>A factory with no database (unreachable dummy connection).</summary>
    public ProbeWorkbenchFactory()
    {
    }

    /// <summary>A factory on the integration-test database (T3.06 role probes need the user directory, SEC-10).</summary>
    /// <param name="database">The collection's database.</param>
    public ProbeWorkbenchFactory(TestDatabase database)
        : base(database)
    {
        hasDatabase = true;
    }

    /// <summary>The message of the throwing probe; it names SQL, a schema and a constraint, none of which may leak.</summary>
    public const string ThrowMessage =
        "Probe failure: SELECT password_hash FROM platform.users violates constraint pk_users_secret";

    /// <summary>The captured log entries of the host.</summary>
    public CapturingLoggerProvider Logs { get; } = new();

    /// <summary>The delay of <c>GET /probe/slow</c>.</summary>
    public TimeSpan SlowProbeDelay { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>The request header that signs a probe request in as a user (test host only); the value is a GUID.</summary>
    public const string ProbeUserHeader = "X-Probe-User";

    private readonly TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Signalled each time a request reaches <c>GET /probe/gate</c> (T3.02a).</summary>
    public SemaphoreSlim GateEntered { get; } = new(0);

    /// <summary>Lets every held and future <c>GET /probe/gate</c> request finish (T3.02a).</summary>
    public void ReleaseGate() => gate.TrySetResult();

    /// <summary>Finished requests, in completion order, recorded once the application's pipeline has returned.</summary>
    public ConcurrentQueue<CompletedRequest> Completed { get; } = new();

    /// <summary>Signalled each time a request has finished (see <see cref="Completed"/>).</summary>
    public SemaphoreSlim RequestFinished { get; } = new(0);

    /// <summary>True when the host runs on Kestrel (see <see cref="OnKestrel"/>).</summary>
    public bool KestrelServer { get; private set; }

    /// <summary>
    /// Runs the host on a real Kestrel server bound to <c>http://127.0.0.1:0</c> (a free loopback port) instead of the
    /// in-memory test server, for the tests that need Kestrel's own limits (the in-memory server enforces no
    /// <c>MaxRequestBodySize</c>). Call before the first client is created.
    /// </summary>
    /// <returns>This factory.</returns>
    public ProbeWorkbenchFactory OnKestrel()
    {
        KestrelServer = true;
        UseKestrel(0);
        return this;
    }

    /// <inheritdoc />
    /// <remarks>
    /// On Kestrel the client sends <c>Expect: 100-continue</c>, so a body that Kestrel refuses (413) is not uploaded
    /// before the answer arrives. Otherwise the client may still be sending when Kestrel closes the connection after its
    /// 413, and the operating system's reset can discard the response before the test reads it (T3.02b).
    /// </remarks>
    protected override void ConfigureClient(HttpClient client)
    {
        ArgumentNullException.ThrowIfNull(client);

        base.ConfigureClient(client);
        if (KestrelServer)
        {
            client.DefaultRequestHeaders.ExpectContinue = true;
        }
    }

    /// <inheritdoc />
    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        RequestFinished.Dispose();
        GateEntered.Dispose();
    }

    /// <inheritdoc />
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        base.ConfigureWebHost(builder);
        var settings = new Dictionary<string, string?> { ["Demo:Password"] = "demo" };
        if (!hasDatabase)
        {
            settings["ConnectionStrings:Workbench"] = ApiProcessRunner.DummyConnection;
        }

        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(settings));
        if (KestrelServer)
        {
            builder.UseSetting("Kestrel:Endpoints:Http:Url", "http://127.0.0.1:0");
        }

        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<ILoggerProvider>(Logs);
            services.AddSingleton<IStartupFilter>(provider =>
                new ProbeStartupFilter(this, provider.GetRequiredService<IWebHostEnvironment>()));
        });
    }

    /// <summary>A finished request as seen after the application's pipeline returned.</summary>
    /// <param name="Path">The request path.</param>
    /// <param name="Status">The response status.</param>
    public sealed record CompletedRequest(string Path, int Status);

    private sealed class ProbeStartupFilter(ProbeWorkbenchFactory factory, IWebHostEnvironment environment) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            if (environment.IsDevelopment())
            {
                var probes = BuildProbes(app);
                app.Use(async (context, nextMiddleware) =>
                {
                    try
                    {
                        if (Guid.TryParse(context.Request.Headers[ProbeUserHeader], out var probeUser))
                        {
                            context.User = new ClaimsPrincipal(new ClaimsIdentity(
                                [new System.Security.Claims.Claim(RequestLogMiddleware.SubjectClaim, probeUser.ToString("D"))], "probe"));
                        }

                        if (context.GetEndpoint() is null && Match(probes, context.Request) is { } probe)
                        {
                            context.SetEndpoint(probe);
                        }

                        await nextMiddleware(context);
                    }
                    finally
                    {
                        factory.Completed.Enqueue(new CompletedRequest(context.Request.Path, context.Response.StatusCode));
                        factory.RequestFinished.Release();
                    }
                });
            }

            next(app);
        };

        private IReadOnlyList<RouteEndpoint> BuildProbes(IApplicationBuilder app)
        {
            // The probes are anonymous (T3.05): they exercise the pipeline's error paths, not the fallback authorization
            // policy, which would otherwise answer them with 401 before they run.
            var routes = new ProbeRouteBuilder(app);
            routes.MapGet("/probe/throw", ThrowingProbe).AllowAnonymous();
            routes.MapGet("/probe/record", () => TypedResults.Ok(new ProbeRecord("Value", ClaimStatus.InAssessment))).AllowAnonymous();
            routes.MapPost("/probe/json", (ProbeBody body) => ValidateProbe(body)).AllowAnonymous();
            routes.MapGet("/probe/slow", async (HttpContext context) =>
            {
                await Task.Delay(factory.SlowProbeDelay, context.RequestAborted);
                return TypedResults.Ok();
            }).AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Reads).WithRequestTimeout(RequestTimeoutPolicies.Default);
            routes.MapGet("/probe/gate", async (HttpContext context) =>
            {
                factory.GateEntered.Release();
                await factory.gate.Task.WaitAsync(context.RequestAborted);
                return TypedResults.Ok();
            }).AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Reads).WithRequestTimeout(RequestTimeoutPolicies.Default);
            routes.MapGet("/probe/sign-in", () => TypedResults.Ok()).AllowAnonymous()
                .RequireRateLimiting(RateLimitPolicies.SignIn).WithRequestTimeout(RequestTimeoutPolicies.Default);
            // Role probes (T3.06): not anonymous; the app's own authorization middleware and result handler answer them.
            routes.MapPost("/probe/adjuster", () => TypedResults.Ok()).RequireAuthorization(AuthorizationPolicies.AdjusterOnly)
                .RequireRateLimiting(RateLimitPolicies.Commands).WithRequestTimeout(RequestTimeoutPolicies.Default);
            routes.MapGet("/probe/manager", () => TypedResults.Ok()).RequireAuthorization(AuthorizationPolicies.ManagerOnly);
            routes.MapGet("/probe/empty-404", () => Results.StatusCode(StatusCodes.Status404NotFound)).AllowAnonymous();

            return [.. routes.DataSources.SelectMany(source => source.Endpoints).OfType<RouteEndpoint>()];
        }

        private static IResult ThrowingProbe() => throw new InvalidOperationException(ThrowMessage);

        private static IResult ValidateProbe(ProbeBody body)
        {
            var results = new List<ValidationResult>();
            if (Validator.TryValidateObject(body, new ValidationContext(body), results, validateAllProperties: true))
            {
                return TypedResults.Ok(body);
            }

            var errors = results
                .SelectMany(r => r.MemberNames.Select(member => (Field: char.ToLowerInvariant(member[0]) + member[1..], Token: r.ErrorMessage!)))
                .GroupBy(e => e.Field)
                .ToDictionary(g => g.Key, g => g.Select(e => e.Token).ToArray());
            return TypedResults.Problem(new HttpValidationProblemDetails(errors) { Status = StatusCodes.Status400BadRequest });
        }

        private static RouteEndpoint? Match(IReadOnlyList<RouteEndpoint> probes, HttpRequest request) =>
            probes.FirstOrDefault(p =>
                string.Equals(p.RoutePattern.RawText, request.Path.Value, StringComparison.OrdinalIgnoreCase)
                && (p.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods.Contains(request.Method, StringComparer.OrdinalIgnoreCase) ?? true));
    }

    /// <summary>A route builder that only collects the probe endpoints (never the application's data source).</summary>
    private sealed class ProbeRouteBuilder(IApplicationBuilder app) : IEndpointRouteBuilder
    {
        public IServiceProvider ServiceProvider => app.ApplicationServices;

        public ICollection<EndpointDataSource> DataSources { get; } = [];

        public IApplicationBuilder CreateApplicationBuilder() => app.New();
    }
}

/// <summary>The record probe's response: a PascalCase property and an enumeration.</summary>
/// <param name="PascalName">A PascalCase property (expected on the wire as <c>pascalName</c>).</param>
/// <param name="Status">An enumeration (expected on the wire as its name).</param>
public sealed record ProbeRecord(string PascalName, ClaimStatus Status);

/// <summary>The JSON probe's body, validated with DataAnnotations whose messages are rule tokens.</summary>
public sealed record ProbeBody
{
    /// <summary>A required date (field-specific message <c>VALIDATION_FAILED.Field.followUpDate.Required</c>).</summary>
    [Required(ErrorMessage = ValidationRules.Required)]
    public string? FollowUpDate { get; init; }

    /// <summary>A short text (generic message <c>VALIDATION_FAILED.Field.TooLong</c>).</summary>
    [MaxLength(5, ErrorMessage = ValidationRules.TooLong)]
    public string? Note { get; init; }

    /// <summary>A value with an unknown token (read as <c>Invalid</c>).</summary>
    [RegularExpression("^[0-9]+$", ErrorMessage = "NotARealToken")]
    public string? Digits { get; init; }

    /// <summary>A large payload, for the request-size test.</summary>
    public string? Padding { get; init; }

    /// <summary>An optional enumeration, for the "Enums on input" cases (names only, never a number).</summary>
    public ClaimStatus? Status { get; init; }
}

/// <summary>A logger provider that records every entry of the host (category, level, event id, message, exception, state).</summary>
public sealed class CapturingLoggerProvider : ILoggerProvider
{
    /// <summary>The recorded entries, in order.</summary>
    public ConcurrentQueue<LogEntry> Entries { get; } = new();

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) => new EntryLogger(this, categoryName);

    /// <inheritdoc />
    public void Dispose()
    {
    }

    /// <summary>One recorded entry.</summary>
    /// <param name="Category">The logger category.</param>
    /// <param name="Level">The level.</param>
    /// <param name="EventId">The event id.</param>
    /// <param name="Message">The formatted message.</param>
    /// <param name="Exception">The exception, if any.</param>
    /// <param name="State">The structured values.</param>
    public sealed record LogEntry(
        string Category,
        LogLevel Level,
        EventId EventId,
        string Message,
        Exception? Exception,
        IReadOnlyList<KeyValuePair<string, object?>> State);

    private sealed class EntryLogger(CapturingLoggerProvider provider, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var values = state as IReadOnlyList<KeyValuePair<string, object?>> ?? [];
            provider.Entries.Enqueue(new LogEntry(category, logLevel, eventId, formatter(state, exception), exception, [.. values]));
        }
    }
}
