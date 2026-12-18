using System.Diagnostics;
using ProtectYou.Api.Common.Logging;

namespace ProtectYou.Api.Common;

/// <summary>
/// The design's own request log (Security "Logging", FR-128, DOM-45, SEC-12; HLD-6.11; HLD-6.16 item 3; LLD-H54 H54-5):
/// one <see cref="PipelineLog.RequestCompleted"/> line per request with method, route template, status, duration and user
/// id; the trace id is in the entry's scope (<c>ActivityTrackingOptions.TraceId</c>), the same id as the
/// <c>ProblemDetails</c> <c>traceId</c> (LOG-3). <c>UseHttpLogging</c> is not used.
/// </summary>
/// <remarks>
/// <para>
/// Position (Security step 6, HLD-6.16): after the security headers and before static assets, authentication,
/// authorization, the request timeouts and the rate limiter, so every 401, 403, 429, 504 and 499 is logged once; inside
/// the exception handler and the empty-413 writer. The level is <c>Debug</c> for a 429 and <c>Information</c> for every
/// other status (R8-4 option (a)).
/// </para>
/// <para>
/// Status: 499 when the client aborted before a response started. An exception that passes through is answered by the
/// exception handler further out, after this line is written, so the line records the status that handler writes:
/// 413 for Kestrel's request-size <see cref="BadHttpRequestException"/>, 500 for anything else (the mapping of
/// <see cref="GlobalExceptionHandler"/>); the exception is rethrown unchanged.
/// </para>
/// <para>
/// Values (S54-03): the method from a closed set (else <see cref="OtherMethod"/>), the route template through
/// <see cref="RouteTemplates.Of"/> (never the raw path or query), and the user id from the <c>sub</c> claim of an
/// authenticated principal only when it is a GUID (else <see cref="Anonymous"/>). Never headers, bodies or tokens.
/// </para>
/// </remarks>
/// <param name="next">The rest of the pipeline.</param>
/// <param name="logger">The logger of the request line.</param>
public sealed class RequestLogMiddleware(RequestDelegate next, ILogger<RequestLogMiddleware> logger)
{
    /// <summary>The status logged when the client aborted before a response started.</summary>
    public const int ClientClosedRequest = 499;

    /// <summary>The user id logged for a request without an authenticated user.</summary>
    public const string Anonymous = "(anonymous)";

    /// <summary>The method logged for a method outside the standard set.</summary>
    public const string OtherMethod = "(other)";

    /// <summary>The claim that carries the user id (Security "Authentication": <c>sub</c> = user id).</summary>
    public const string SubjectClaim = "sub";

    /// <summary>Runs the rest of the pipeline and writes the request line.</summary>
    /// <param name="context">The request.</param>
    /// <returns>A task that completes when the rest of the pipeline has and the line is written.</returns>
    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var started = Stopwatch.GetTimestamp();
        try
        {
            await next(context);
        }
        catch (Exception exception)
        {
            Write(context, started, StatusAfter(context, exception));
            throw;
        }

        Write(context, started, StatusAfter(context, exception: null));
    }

    /// <summary>The level of the request line: <c>Debug</c> for 429, <c>Information</c> otherwise (R8-4).</summary>
    /// <param name="status">The logged status.</param>
    /// <returns>The level.</returns>
    public static LogLevel LevelFor(int status) =>
        status == StatusCodes.Status429TooManyRequests ? LogLevel.Debug : LogLevel.Information;

    /// <summary>The method as logged: the canonical name of a standard method, else <see cref="OtherMethod"/>.</summary>
    /// <param name="method">The request method.</param>
    /// <returns>A value from a closed set.</returns>
    public static string MethodOf(string method) => HttpMethods.GetCanonicalizedValue(method) switch
    {
        var m when HttpMethods.IsGet(m) => HttpMethods.Get,
        var m when HttpMethods.IsHead(m) => HttpMethods.Head,
        var m when HttpMethods.IsPost(m) => HttpMethods.Post,
        var m when HttpMethods.IsPut(m) => HttpMethods.Put,
        var m when HttpMethods.IsPatch(m) => HttpMethods.Patch,
        var m when HttpMethods.IsDelete(m) => HttpMethods.Delete,
        var m when HttpMethods.IsOptions(m) => HttpMethods.Options,
        var m when HttpMethods.IsTrace(m) => HttpMethods.Trace,
        var m when HttpMethods.IsConnect(m) => HttpMethods.Connect,
        _ => OtherMethod,
    };

    private static int StatusAfter(HttpContext context, Exception? exception)
    {
        var response = context.Response;
        if (context.RequestAborted.IsCancellationRequested && !response.HasStarted)
        {
            return ClientClosedRequest;
        }

        if (exception is null || response.HasStarted)
        {
            return response.StatusCode;
        }

        return exception is BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge }
            ? StatusCodes.Status413PayloadTooLarge
            : StatusCodes.Status500InternalServerError;
    }

    private static string UserIdOf(HttpContext context) =>
        context.User.Identity?.IsAuthenticated == true
            && Guid.TryParse(context.User.FindFirst(SubjectClaim)?.Value, out var userId)
            ? userId.ToString("D")
            : Anonymous;

    private void Write(HttpContext context, long started, int status)
    {
        var level = LevelFor(status);
        if (!logger.IsEnabled(level))
        {
            return;
        }

        var method = MethodOf(context.Request.Method);
        var routeTemplate = RouteTemplates.Of(context.GetEndpoint());
        var durationMs = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        var userId = UserIdOf(context);
        PipelineLog.RequestCompleted(logger, level, method, routeTemplate, status, durationMs, userId);
    }
}
