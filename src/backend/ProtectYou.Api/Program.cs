using System.Data.Common;
using System.Globalization;
using System.Resources;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Localization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Options;
using ProtectYou.Api.Approvals;
using ProtectYou.Api.Caseload;
using ProtectYou.Api.Claims;
using ProtectYou.Api.Communications;
using ProtectYou.Api.Common;
using ProtectYou.Api.Common.Limits;
using ProtectYou.Api.Common.Text;
using ProtectYou.Api.Dashboard;
using ProtectYou.Api.Documents;
using ProtectYou.Api.Reference;
using ProtectYou.Api.Identity;
using ProtectYou.Api.Resources;
using ProtectYou.Application.Approvals;
using ProtectYou.Application.Caseload;
using ProtectYou.Application.Claims;
using ProtectYou.Application.Common;
using ProtectYou.Application.Documents;
using ProtectYou.Application.Identity;
using ProtectYou.Application.Communications;
using ProtectYou.Application.Reference;
using ProtectYou.Domain.Communications;
using ProtectYou.Infrastructure.Caseload;
using ProtectYou.Infrastructure.Configuration;
using ProtectYou.Infrastructure.Documents;
using ProtectYou.Infrastructure.Identity;
using ProtectYou.Infrastructure.Logging;
using ProtectYou.Infrastructure.Payments;
using ProtectYou.Infrastructure.Persistence;
using ProtectYou.Infrastructure.Seeding;
using ProtectYou.Infrastructure.Text;

// Composition root (LLD-1). Order follows Security "Environments, binding and start-up checks" (SEC-01, SEC-02; HLD-4).
// No HTTPS redirection and no HSTS in any environment (Other controls "Transport and headers", SAR-1-04).
// Host verbs (LLD-1): no command starts the API; "migrate" applies the migrations and exits; "reseed" empties the
// database and seeds the demo data again, then exits. Verbs take the same path as a normal start up to step 4
// (Security "Environments, binding and start-up checks").
var verb = Program.HostVerb(args);
var builder = WebApplication.CreateBuilder(args);

// Demo under `dotnet run` needs the runtime manifest, or the gzip endpoints of MapStaticAssets 404.
if (builder.Environment.IsEnvironment(Program.DemoEnvironment))
{
    builder.WebHost.UseStaticWebAssets();
}

// Step 1: environment allow-list on the resolved name (SEC-02, SEC-22).
if (!EnvironmentGuard.IsAllowed(builder.Environment, out var refusal))
{
    await Console.Error.WriteLineAsync(refusal);
    return EnvironmentGuard.RefusedExitCode;
}

// An unknown host verb is refused once the environment is allowed (LLD-2.11 Verb.Unknown, standard error, exit code 1).
if (verb is not null && verb != Program.MigrateVerb && verb != Program.ReseedVerb)
{
    await Console.Error.WriteLineAsync(StartupText.Format(StartupMessageKeys.VerbUnknown, ("verb", verb)));
    return Program.UnknownVerbExitCode;
}

// Step 2: user-secrets loaded explicitly in both environments, then environment variables
// (ConnectionStrings__Workbench, Demo__Password), so environment variables win.
builder.Configuration.AddUserSecrets<Program>(optional: true);
builder.Configuration.AddEnvironmentVariables();

// Application logs (HLD-6.16 item 3, LLD-H54 H54-5): Microsoft.Extensions.Logging only, the simple console formatter,
// one line per entry, UTC ISO 8601 timestamps, scopes on, and the Activity trace and span ids in every entry's scope, so
// every line of a request carries the traceId of its ProblemDetails. The JSON formatter is chosen only through
// Logging:Console:FormatterName.
builder.Logging.ClearProviders();
builder.Logging.Configure(options => options.ActivityTrackingOptions = ActivityTrackingOptions.TraceId | ActivityTrackingOptions.SpanId);
builder.Logging.AddSimpleConsole(options =>
{
    options.SingleLine = true;
    options.UseUtcTimestamp = true;
    options.IncludeScopes = true;
    options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ ";
});
builder.Services.PostConfigure<ConsoleLoggerOptions>(options =>
{
    if (builder.Configuration["Logging:Console:FormatterName"] is { Length: > 0 } formatterName)
    {
        options.FormatterName = formatterName;
    }
});

// Step 2b: supported languages (LD-29, LLD-2.11 "Culture wiring"), checked before the host is built against every
// resource family: the Api families present plus Infrastructure's. A refusal goes to standard error with exit code 1.
ResourceManager[] families =
[
    new ResourceManager(typeof(StartupMessages)),
    new ResourceManager(typeof(ErrorMessages)),
    new ResourceManager(typeof(DisplayText)),
    .. InfrastructureResources.All,
];
if (!SupportedLanguagesCheck.TryLoad(builder.Configuration, families, out var languages, out var languageRefusal))
{
    await Console.Error.WriteLineAsync(languageRefusal);
    return SupportedLanguagesCheck.RefusedExitCode;
}

// Only Program turns the checked list into the Infrastructure TextLanguages (R7.1-1). The same list configures request
// localization, the Api's only source of the default language: UI culture only, formats stay invariant.
builder.Services.AddSingleton(new TextLanguages(languages));
builder.Services.Configure<RequestLocalizationOptions>(options =>
{
    options.DefaultRequestCulture = new RequestCulture(culture: CultureInfo.InvariantCulture, uiCulture: languages[0]);
    options.SupportedCultures = [CultureInfo.InvariantCulture];
    options.SupportedUICultures = [.. languages];
    options.FallBackToParentUICultures = true;
    options.RequestCultureProviders = [new AcceptLanguageHeaderRequestCultureProvider()];
    options.ApplyCurrentCultureToResponseHeaders = false;
});

// Step 3: fail fast. Options validation on start; never a built-in default. Messages never echo the values.
// The messages are read here, at registration time, from the neutral start-up resources (H52, LLD-2.11).
builder.Services.AddOptions<Program.StartupSettings>()
    .Configure<IConfiguration>((settings, configuration) =>
    {
        settings.WorkbenchConnection = configuration.GetConnectionString(Program.WorkbenchConnectionName);
        settings.DemoPassword = configuration["Demo:Password"];
    })
    .Validate(
        settings => !string.IsNullOrWhiteSpace(settings.WorkbenchConnection),
        StartupText.Get(StartupMessageKeys.ConnectionStringMissing))
    .Validate(
        settings => string.IsNullOrWhiteSpace(settings.WorkbenchConnection) || Program.IsValidWithoutErrorDetail(settings.WorkbenchConnection),
        StartupText.Get(StartupMessageKeys.ConnectionStringInvalid))
    .Validate(
        settings => !string.IsNullOrWhiteSpace(settings.DemoPassword),
        StartupText.Get(StartupMessageKeys.DemoPasswordMissing))
    .ValidateOnStart();

// Step 3 (continued): business defaults (LLD-4, HLD-6.6, ADR-0012) and the document root (LLD-7, SEC-06), validated
// on start by the Infrastructure validators, whose messages come from ConfigurationMessages (H52, LLD-2.11).
builder.Services.AddOptions<BusinessDefaultsOptions>()
    .Bind(builder.Configuration.GetSection(BusinessDefaultsOptions.SectionName))
    .ValidateOnStart();
builder.Services.AddSingleton<IValidateOptions<BusinessDefaultsOptions>, BusinessDefaultsValidator>();
// Configured-code labels (LD-27, LLD-2.11): the label check runs after BusinessDefaultsValidator, in the default language.
builder.Services.AddSingleton<ReferenceLabels>();
builder.Services.AddSingleton<IValidateOptions<BusinessDefaultsOptions>, ReferenceLabelsValidator>();
builder.Services.AddSingleton<IBusinessDefaults, BusinessDefaultsProvider>();

// User-displayed Api text (H52, LLD-2.11): ErrorMessages in the request UI culture, default language from
// RequestLocalizationOptions.
builder.Services.AddSingleton<ApiText>();

// Error model (LLD-2.7, LLD-2.11, HLD-6.2, SEC-11): one mapper for every producer; the problem-details service runs the
// validation rewriter (and the W3C traceId) on every body; GlobalExceptionHandler writes the fixed 500 and a propagated 413.
builder.Services.AddSingleton<ProblemDetailsMapper>();
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = ValidationProblemRewriter.Customize);
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
// A body that does not bind is answered, never thrown, in every environment (Security "Error bodies").
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);

// API conventions: JSON camelCase and enums as strings (JsonStringEnumConverter); on input, defined names only, never a
// number ("Enums on input").
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
});

// Security "Input limits" (TA-15): Kestrel MaxRequestBodySize 1 MB by default; the upload endpoints raise their own.
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = Program.DefaultMaxRequestBodyBytes);

builder.Services.AddOptions<DocumentsOptions>()
    .Bind(builder.Configuration.GetSection(DocumentsOptions.SectionName))
    .PostConfigure(options => options.RootPath = Environment.ExpandEnvironmentVariables(options.RootPath))
    .ValidateOnStart();
builder.Services.AddSingleton<IValidateOptions<DocumentsOptions>, DocumentRootValidator>();

// Document store and orphan sweep (LLD-7, HLD-6.10, ADR-0005): the local-disk store is stateless apart from its root;
// the sweeper reads document rows, so it is scoped.
builder.Services.AddSingleton<IDocumentStore, LocalDiskDocumentStore>();
builder.Services.AddScoped<OrphanFileSweeper>();

// Persistence (LLD-1, HLD-9.1): the one WorkbenchDbContext, not pooled (LLD-H54 H54-2). The connection string is
// read when a context is first built, from the validated ConnectionStrings:Workbench (step 3), never echoed.
builder.Services.AddDbContext<WorkbenchDbContext>((services, options) =>
    options.UseNpgsql(services.GetRequiredService<IConfiguration>().GetConnectionString(Program.WorkbenchConnectionName)));

// Claim store and unit of work (CP-4, CP-7, CP-8): scoped, on the request's context. The simulated bank's references
// are stateless (FR-64).
builder.Services.AddScoped<IClaimStore, EfClaimStore>();
builder.Services.AddScoped<IUnitOfWork, EfUnitOfWork>();

// Use cases and read queries (claims, documents, messages, caseload, dashboard, approvals): scoped, on the request's context.
Program.AddWorkbenchUseCases(builder.Services);
builder.Services.AddSingleton<IPaymentReferenceGenerator, BankTransferSimulator>();

// Password verification and the demo seed (Security "Authentication" IPasswordVerifier; step 4 and 4b; HLD-6.12).
builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IPasswordVerifier, PlatformPasswordVerifier>();
builder.Services.AddScoped<DemoSeeder>();
builder.Services.AddScoped<StressSeeder>();
builder.Services.AddScoped<ReseedCommand>();

// Letters (LLD-2.9, CP-7, SQ-02, H52): the Domain content rules, the wording from LetterTemplates in the default language
// (ResxLetterRenderer, the ILetterRenderer port), and LetterWriter on the request's unit of work (TA-H10).
builder.Services.AddSingleton<ILetterComposer, LetterComposer>();
builder.Services.AddSingleton<ILetterRenderer, ResxLetterRenderer>();
builder.Services.AddScoped<LetterWriter>();

// Idempotency records (CP-3, CP-7, CP-8, LD-05; T3.09 blocker ruling item 2): one store per scope serves the
// Application port and the start-up cleanup of step 4b.
builder.Services.AddScoped<EfIdempotencyStore>();
builder.Services.AddScoped<IIdempotencyStore>(services => services.GetRequiredService<EfIdempotencyStore>());

// Authentication and the current actor (Security "Authentication"; T3.05 blocker ruling 2-5; CP-1, SEC-10, LD-07,
// ADR-0002). Exactly one scheme, the built-in bearer token, as the default; its expiry is Auth:TokenLifetime and its clock
// the DI TimeProvider registered above. No policy names a scheme: the fallback and default policies require an
// authenticated user only. Every 401 is written by ProblemAuthorizationResultHandler. CurrentActorFromPrincipal is one
// scoped instance serving ICurrentActor and the SEC-10 claims transformation (Add, not TryAdd, over the framework's
// no-op transformation).
builder.Services.AddAuthentication(BearerTokenDefaults.AuthenticationScheme).AddBearerToken();
builder.Services.AddOptions<BearerTokenOptions>(BearerTokenDefaults.AuthenticationScheme)
    .Configure<TimeProvider, IConfiguration>((options, time, configuration) =>
    {
        options.BearerTokenExpiration = configuration.GetValue<TimeSpan>(BusinessDefaultsValidator.TokenLifetimeKey);
        options.TimeProvider = time;
    });
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
// Role policies (T3.06; Security "Authorization policies"): Authenticated, AdjusterOnly, ManagerOnly; no scheme named.
builder.Services.Configure<AuthorizationOptions>(AuthorizationPolicies.Register);
builder.Services.AddSingleton<IAuthorizationMiddlewareResultHandler, ProblemAuthorizationResultHandler>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<CurrentActorFromPrincipal>();
builder.Services.AddScoped<ICurrentActor>(services => services.GetRequiredService<CurrentActorFromPrincipal>());
builder.Services.AddScoped<IClaimsTransformation>(services => services.GetRequiredService<CurrentActorFromPrincipal>());
builder.Services.AddScoped<IUserDirectory, EfUserDirectory>();
builder.Services.AddSingleton<ITokenIssuer, BearerTokenIssuer>();
builder.Services.AddScoped<SignIn>();
builder.Services.AddScoped<GetCurrentUser>();

// Step 5: loopback-only binding (SEC-01). Kestrel:Endpoints:Http:Url and AllowedHosts come from appsettings.json;
// host filtering is the framework's AllowedHosts filter. The check stops the host with exit code 1.
builder.Services.AddHostedService<LoopbackBindingCheck>();

// OpenAPI document (HLD-6.13, SEC-07): generated at run time by the built-in generator, mapped in Development only.
if (builder.Environment.IsDevelopment())
{
    builder.Services.AddOpenApi();
}

// Rate limiting and request timeouts (HLD-6.16 items 1 and 4, LLD-H54 H54-4): typed options with ValidateOnStart,
// the five named rate-limit policies, the global cap, OnRejected, and the three named timeout policies (no default policy).
builder.Services.AddApiLimits();

var app = builder.Build();

// Host verb migrate (Migration plan, HLD-4 step 3): fail fast as a normal start would, apply the pending migrations,
// log the counts, write the completion line and exit. The app never migrates on a normal start.
// Host verbs (the unknown verb was refused above, so a verb here is migrate or reseed). migrate: fail fast as a normal start
// would, apply the pending migrations, log the counts, write the completion line and exit; the app never migrates on a
// normal start. reseed (Security step 4, FR-131): the step-3 checks, then ReseedGuard, then the truncate and the seed.
if (verb is not null)
{
    try
    {
        return verb == Program.MigrateVerb ? await Program.MigrateAsync(app) : await Program.ReseedAsync(app);
    }
    finally
    {
        await app.DisposeAsync();
    }
}

// Step 4b: seed-if-empty, normal start only (Security step 4b). The step-3 checks run first, so an invalid configuration
// ends the start before any database access; the seed runs only when Seeding:SeedOnStart is true (the test hosts set it
// to false). The LD-05 start-up cleanup (T3.09) follows the seed call in this block and scope, whether or not it seeded;
// with the switch off it does not run, so a switched-off host never contacts the database (T3.09 blocker ruling item 0).
// The orphan sweep (T7.02) is last, after the purge, in the same scope: seed, purge, sweep (T7.02 sweep placement ruling).
// CancellationToken.None is deliberate: this runs before the host starts, and a seed or purge must not stop half-way.
await app.Services.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(CancellationToken.None);
if (app.Configuration.GetValue<bool>(Program.SeedOnStartKey))
{
    await using var seedScope = app.Services.CreateAsyncScope();
    await seedScope.ServiceProvider.GetRequiredService<DemoSeeder>().SeedIfEmptyAsync(CancellationToken.None);
    await seedScope.ServiceProvider.GetRequiredService<EfIdempotencyStore>().PurgeExpiredAsync(CancellationToken.None);
    await seedScope.ServiceProvider.GetRequiredService<OrphanFileSweeper>().SweepAsync(CancellationToken.None);
}

// Step 6 (LD-30 D2): the framework's host filtering wraps the whole app; then the exception handler, the first middleware
// Program adds (T0.05 decision c), then request localization (UI culture only, Accept-Language only), then the writer of
// the empty 413 that body binding leaves (HLD-6.16 "Middleware order after H54", OQ-T3.02-1; acts on 413 only).
app.UseExceptionHandler();
app.UseRequestLocalization();
app.UseStatusCodePages(RequestTooLargeWriter.WriteAsync);

// Security headers (LD-20 CSP, nosniff, Referrer-Policy, COOP, then no-store), set when each response starts, so error
// responses written further out carry them too. Then the request log (SEC-12), outside authentication, authorization,
// the request timeouts and the rate limiter, so every 401, 403, 429, 504 and 499 is logged once.
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseMiddleware<NoStoreHeaderMiddleware>();
app.UseMiddleware<RequestLogMiddleware>();

// Static assets come next in the order: MapStaticAssets endpoints (below), no middleware. Then authentication (with the
// SEC-10 claims transformation) and authorization (Security step 6, CP-1).
app.UseAuthentication();
app.UseAuthorization();

// Request timeouts, then the rate limiter, right after authorization (HLD-6.16 "Middleware order after H54"),
// so 401 and 403 always win over 429, and a 429 or 504 still carries the security headers, no-store and the request language.
app.UseRequestTimeouts();
app.UseRateLimiter();

// Non-API endpoints (Security "Non-API endpoints", SEC-03): the OpenAPI document in Development only; static assets
// in Demo, and in Development when the built SPA is present; the SPA fallback to index.html in Demo. All anonymous.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous().DisableRateLimiting();
}

var isDemo = app.Environment.IsEnvironment(Program.DemoEnvironment);
if (isDemo || (app.Environment.IsDevelopment() && app.Environment.WebRootFileProvider.GetFileInfo(Program.SpaIndexFile).Exists))
{
    // Mapped inside a group so the group conventions also reach the Development-only {**path:file} fallback endpoint that
    // MapStaticAssets adds, which its own convention builder does not cover (RATE-COVERAGE, H54-7).
    var staticAssets = app.MapGroup(string.Empty).AllowAnonymous().DisableRateLimiting();
    staticAssets.MapStaticAssets();
}

if (isDemo)
{
    app.MapFallbackToFile(Program.SpaIndexFile).AllowAnonymous().DisableRateLimiting();
}

// The /api route group (R8-11): every /api endpoint is mapped inside it, with the default request timeout and the
// 429 and 504 problem responses; module groups nest inside it. API endpoint groups (API contracts "Endpoint
// catalogue"): Identity E01 (anonymous) and E02. The /api fallback (SEC-03): unknown /api paths get 404 ProblemDetails,
// never index.html; more specific than the SPA fallback, so it always wins under /api; policy not-found.
var api = ApiRouteGroup.Map(app);
api.MapIdentityEndpoints();
api.MapClaimCommandEndpoints();
api.MapAppendEndpoints();
api.MapDocumentEndpoints();
api.MapMessageEndpoints();
api.MapClaimantEmailEndpoints();
api.MapReferenceEndpoints();
api.MapCaseloadEndpoints();
api.MapDashboardEndpoints();
api.MapClaimReadEndpoints();
api.MapHistoryEndpoints();
api.MapApprovalEndpoints();
api.MapApiFallback();

await app.RunAsync();
return Environment.ExitCode;

/// <summary>Entry point; public and partial so that <c>WebApplicationFactory&lt;Program&gt;</c> can host it.</summary>
public partial class Program
{
    /// <summary>The name of the database connection string in <c>ConnectionStrings</c> (<c>ConnectionStrings__Workbench</c> as an environment variable).</summary>
    public const string WorkbenchConnectionName = "Workbench";

    /// <summary>The default request body limit, 1 MB (Security "Input limits", TA-15).</summary>
    public const long DefaultMaxRequestBodyBytes = 1024 * 1024;

    /// <summary>The environment that serves the built SPA (Security "Non-API endpoints").</summary>
    public const string DemoEnvironment = "Demo";

    /// <summary>The SPA's entry file in the web root, served by the SPA fallback (Security "Non-API endpoints").</summary>
    public const string SpaIndexFile = "index.html";

    /// <summary>The host verb that applies the migrations and exits (LLD-1, Migration plan).</summary>
    public const string MigrateVerb = "migrate";

    /// <summary>The host verb that empties the database and seeds the demo data again (LLD-1, Security step 4).</summary>
    public const string ReseedVerb = "reseed";

    /// <summary>The switch of seed-if-empty on a normal start (Security step 4b); a missing key reads as false.</summary>
    public const string SeedOnStartKey = "Seeding:SeedOnStart";

    /// <summary>Exit code of an unknown host verb (LLD-2.11 <c>Verb.Unknown</c>).</summary>
    public const int UnknownVerbExitCode = 1;

    /// <summary>
    /// The host verb: the first argument that is neither a configuration option (<c>--key value</c>, <c>--key=value</c>,
    /// also with <c>-</c> or <c>/</c>, as the command-line configuration provider reads them) nor an option's value;
    /// null when there is none, which starts the API.
    /// </summary>
    /// <param name="args">The command-line arguments.</param>
    /// <returns>The verb, or null.</returns>
    public static string? HostVerb(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);

        for (var i = 0; i < args.Count; i++)
        {
            var argument = args[i];
            if (argument.StartsWith('-') || argument.StartsWith('/'))
            {
                if (!argument.Contains('=', StringComparison.Ordinal))
                {
                    i++;
                }

                continue;
            }

            return argument;
        }

        return null;
    }

    /// <summary>
    /// Runs the host verb <c>migrate</c>: the start-up validations of step 3 (the same <c>ValidateOnStart</c> checks a
    /// normal start runs; a failure throws), then every pending migration, then <see cref="PersistenceLog.MigrationsApplied"/>
    /// once with counts only and <c>Verb.MigrateCompleted</c> on standard output.
    /// </summary>
    /// <param name="app">The built, not started, application.</param>
    /// <returns>The exit code, 0.</returns>
    private static async Task<int> MigrateAsync(WebApplication app)
    {
        // Resolved as required, so the step-3 checks can never be skipped silently (migrate verb rulings, item 2).
        await app.Services.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(CancellationToken.None);

        await using var scope = app.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>().Database;
        var applied = (await database.GetPendingMigrationsAsync()).Count();
        await database.MigrateAsync();
        var total = (await database.GetAppliedMigrationsAsync()).Count();

        var logger = scope.ServiceProvider.GetRequiredService<ILogger<WorkbenchDbContext>>();
        PersistenceLog.MigrationsApplied(logger, applied, total);
        await Console.Out.WriteLineAsync(StartupText.Get(StartupMessageKeys.VerbMigrateCompleted));
        return 0;
    }

    /// <summary>
    /// Runs the host verb <c>reseed</c> (Security step 4 "reseed and the table list"): the step-3 validations (a failure
    /// throws before any truncate), then <see cref="ReseedGuard"/> (a refusal goes to standard error with exit code 1),
    /// then <see cref="ReseedCommand"/>, then <c>Verb.ReseedCompleted</c> on standard output.
    /// </summary>
    /// <param name="app">The built, not started, application.</param>
    /// <returns>The exit code.</returns>
    private static async Task<int> ReseedAsync(WebApplication app)
    {
        // --dataset d2 adds the stress dataset (T8.10); any other value is refused before anything is touched.
        var dataset = app.Configuration["dataset"];
        var stress = string.Equals(dataset, ReseedCommand.DatasetD2, StringComparison.OrdinalIgnoreCase);
        if (dataset is not null && !stress)
        {
            await Console.Error.WriteLineAsync(
                StartupText.Format(StartupMessageKeys.VerbUnknownDataset, ("dataset", dataset), ("allowedDatasets", ReseedCommand.DatasetD2)));
            return Program.UnknownVerbExitCode;
        }

        await app.Services.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(CancellationToken.None);

        if (!ReseedGuard.IsAllowed(app.Environment, app.Configuration.GetConnectionString(Program.WorkbenchConnectionName), out var refusal))
        {
            await Console.Error.WriteLineAsync(refusal);
            return ReseedGuard.RefusedExitCode;
        }

        await using var scope = app.Services.CreateAsyncScope();
        var counts = await scope.ServiceProvider.GetRequiredService<ReseedCommand>().RunAsync(stress, CancellationToken.None);
        await Console.Out.WriteLineAsync(
            StartupText.Format(StartupMessageKeys.VerbReseedCompleted, ("claims", counts.Claims.ToString(CultureInfo.InvariantCulture))));
        return 0;
    }

    /// <summary>
    /// Registers the scoped use cases and read queries, each on the request's context. Here, not in a separate Api type,
    /// because only <c>Program</c> may reference Infrastructure (HLD-5.3).
    /// </summary>
    /// <param name="services">The service collection.</param>
    private static void AddWorkbenchUseCases(IServiceCollection services)
    {
        services.AddScoped<IReadSnapshot, EfReadSnapshot>();
        services.AddScoped<IClaimReadModel, EfClaimReadModel>();
        services.AddScoped<ClaimSummaryAssembler>();
        services.AddScoped<GetClaimSummary>();
        services.AddScoped<EfFlagFactsQuery>();
        services.AddScoped<IFlagFactsQuery>(sp => sp.GetRequiredService<EfFlagFactsQuery>());
        services.AddScoped<IReferenceData, EfReferenceData>();
        services.AddScoped<GetReferenceData>();
        services.AddScoped<IHistoryQueries, EfHistoryQueries>();
        services.AddScoped<IVersionChangeReader, EfVersionChangeReader>();
        services.AddScoped<DocumentFiling>();
        services.AddScoped<PreviewPayment>();
        services.AddScoped<RequestPayment>();
        services.AddScoped<CommandPipeline>();
        services.AddScoped<PickUpClaim>();
        services.AddScoped<AskForInformation>();
        services.AddScoped<RecordInformationReceived>();
        services.AddScoped<SetFollowUpDate>();
        services.AddScoped<ApproveClaim>();
        services.AddScoped<MoveBackToAssessment>();
        services.AddScoped<PreviewReserve>();
        services.AddScoped<SetReserve>();
        services.AddScoped<SendPayment>();
        services.AddScoped<SimulateBankRejection>();
        services.AddScoped<CancelPayment>();
        services.AddScoped<CloseClaim>();
        services.AddScoped<ReopenClaim>();
        services.AddScoped<TakeOverClaim>();
        services.AddScoped<AddFileNote>();
        services.AddScoped<AttachDocument>();
        services.AddScoped<GetDocumentContent>();
        services.AddScoped<SendRepairerMessage>();
        services.AddScoped<LogRepairerReply>();
        services.AddScoped<SendClaimantEmail>();
        services.AddScoped<ICaseloadQueries, EfCaseloadQueries>();
        services.AddScoped<IDashboardQueries, EfDashboardQueries>();
        services.AddScoped<IApprovalQueueQueries, EfApprovalQueueQueries>();
        services.AddScoped<ApprovePayment>();
        services.AddScoped<RejectPayment>();
    }

    /// <summary>Configuration values that must be present at start-up (Security "Environments" step 3).</summary>
    private sealed class StartupSettings
    {
        public string? WorkbenchConnection { get; set; }

        public string? DemoPassword { get; set; }
    }

    /// <summary>True when the connection string parses and has no Include Error Detail keyword in any spelling (SEC-11).</summary>
    private static bool IsValidWithoutErrorDetail(string connectionString)
    {
        var parsed = new DbConnectionStringBuilder();
        try
        {
            parsed.ConnectionString = connectionString;
        }
        catch (ArgumentException)
        {
            return false;
        }

        foreach (string key in parsed.Keys)
        {
            var compact = string.Concat(key.Where(c => !char.IsWhiteSpace(c)));
            if (compact.Equals("IncludeErrorDetail", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }
}
