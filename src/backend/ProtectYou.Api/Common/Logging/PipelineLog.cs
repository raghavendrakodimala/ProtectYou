namespace ProtectYou.Api.Common.Logging;

/// <summary>
/// Source-generated log events of the request pipeline, event ids 1000–1999 (HLD-6.16, LLD-H54 H54-5 "Log classes").
/// T3.01d added <see cref="TextResourceMissing"/> (1004); T3.02 adds <see cref="UnhandledException"/> (1001) and
/// <see cref="RequestTooLarge"/> (1006); T3.03 adds <see cref="RequestCompleted"/> (1000); T3.02a adds the other
/// events. Arguments are closed-set values only (keys, codes, placeholder names, route templates, methods, statuses,
/// durations, user ids, trace ids), never request values, argument values or filled text (S54-03, HLD-6.11).
/// </summary>
internal static partial class PipelineLog
{
    /// <summary>
    /// The request line written by <c>RequestLogMiddleware</c> once per request (Security "Logging", SEC-12; HLD-6.16
    /// item 3; LLD-H54 H54-5, R8-4). The level is chosen by the middleware from the status: <c>Debug</c> for 429,
    /// <c>Information</c> for every other status. The trace id comes from the entry's scope (<c>TraceId</c>).
    /// </summary>
    /// <param name="logger">The logger of the request log.</param>
    /// <param name="level">The level chosen from the status.</param>
    /// <param name="method">The HTTP method, from a closed set.</param>
    /// <param name="routeTemplate">The route template of the endpoint, never the raw path or query.</param>
    /// <param name="status">The response status (499 when the client aborted before a response started).</param>
    /// <param name="durationMs">The duration in whole milliseconds.</param>
    /// <param name="userId">The signed-in user id, or <c>(anonymous)</c>.</param>
    [LoggerMessage(
        EventId = 1000,
        Message = "{Method} {RouteTemplate} responded {Status} in {DurationMs} ms for user {UserId}")]
    public static partial void RequestCompleted(
        ILogger logger, LogLevel level, string method, string routeTemplate, int status, long durationMs, string userId);

    /// <summary>
    /// A text resource entry is missing or could not be filled; the <c>INTERNAL_ERROR</c> texts were used instead
    /// (LLD-2.11 "Resolution, fallback and logging"). A defect, so <c>Error</c>.
    /// </summary>
    /// <param name="logger">The logger of the text resolver.</param>
    /// <param name="key">The resource key.</param>
    /// <param name="code">The error code the text belongs to.</param>
    /// <param name="placeholders">The argument (placeholder) names supplied, comma-separated; never values.</param>
    [LoggerMessage(
        EventId = 1004,
        Level = LogLevel.Error,
        Message = "Text resource {Key} for code {Code} is missing or could not be filled (placeholders: {Placeholders}); the INTERNAL_ERROR text was used")]
    public static partial void TextResourceMissing(ILogger logger, string key, string code, string placeholders);

    /// <summary>
    /// An exception reached <c>GlobalExceptionHandler</c>; the fixed 500 <c>INTERNAL_ERROR</c> was written (HLD-6.16
    /// item 2, LLD-H54 H54-5). Logged once, by the handler only; never the request body or the exception's <c>Data</c>.
    /// </summary>
    /// <param name="logger">The logger of the exception handler.</param>
    /// <param name="exception">The unhandled exception (type, message and stack go to the log only).</param>
    /// <param name="routeTemplate">The route template of the endpoint, never the raw path.</param>
    /// <param name="traceId">The W3C trace id, the same value as the <c>traceId</c> of the response body.</param>
    [LoggerMessage(
        EventId = 1001,
        Level = LogLevel.Error,
        Message = "Unhandled exception on route {RouteTemplate}, trace {TraceId}; answered with INTERNAL_ERROR")]
    public static partial void UnhandledException(ILogger logger, Exception exception, string routeTemplate, string traceId);

    /// <summary>
    /// The request body was above the server limit (Kestrel's 413 <c>BadHttpRequestException</c>); a 413
    /// <c>ProblemDetails</c> was written (LLD-H54 H54-5, R8-9). Not a defect, so <c>Warning</c>; route template only.
    /// </summary>
    /// <param name="logger">The logger of the exception handler.</param>
    /// <param name="routeTemplate">The route template of the endpoint, never the raw path.</param>
    [LoggerMessage(
        EventId = 1006,
        Level = LogLevel.Warning,
        Message = "Request body above the size limit on route {RouteTemplate}; answered with 413")]
    public static partial void RequestTooLarge(ILogger logger, string routeTemplate);

    /// <summary>
    /// The rate limiter refused a request with 429 (HLD-6.16 item 3, LLD-H54 H54-5; R8-4 option (a)). Written for every
    /// refusal at <c>Debug</c>; <see cref="RateLimitedWarning"/> reports the throttled <c>Warning</c>. The limiter does not
    /// say which limiter refused, so the policy is the endpoint's (R8-5).
    /// </summary>
    /// <param name="logger">The logger of the rejection handler.</param>
    /// <param name="routeTemplate">The route template of the endpoint, never the raw path.</param>
    /// <param name="policy">The endpoint's policy name, or <c>none</c>.</param>
    /// <param name="userId">The signed-in user id, or <c>(anonymous)</c>.</param>
    [LoggerMessage(
        EventId = 1002,
        Level = LogLevel.Debug,
        Message = "Rate limit refused a request on route {RouteTemplate}, endpoint policy {Policy} (the global cap may have refused), user {UserId}")]
    public static partial void RateLimited(ILogger logger, string routeTemplate, string policy, string userId);

    /// <summary>
    /// A request was refused with 429; at most once per (policy, partition) per 10 s (S54-09, gated by
    /// <c>RateLimitWarningGate</c>), so a flood is one visible line, not thousands.
    /// </summary>
    /// <param name="logger">The logger of the rejection handler.</param>
    /// <param name="routeTemplate">The route template of the endpoint, never the raw path.</param>
    /// <param name="policy">The endpoint's policy name, or <c>none</c>.</param>
    /// <param name="userId">The signed-in user id, or <c>(anonymous)</c>.</param>
    [LoggerMessage(
        EventId = 1005,
        Level = LogLevel.Warning,
        Message = "Requests are being refused with 429 on route {RouteTemplate}, endpoint policy {Policy} (the global cap may have refused), user {UserId}")]
    public static partial void RateLimitedWarning(ILogger logger, string routeTemplate, string policy, string userId);

    /// <summary>
    /// The request time limit expired before the response started; a 504 <c>ProblemDetails</c> was written (HLD-6.16
    /// item 4, LLD-H54 H54-4). Route template only.
    /// </summary>
    /// <param name="logger">The logger of the timeout writer.</param>
    /// <param name="routeTemplate">The route template of the endpoint, never the raw path.</param>
    [LoggerMessage(
        EventId = 1003,
        Level = LogLevel.Warning,
        Message = "Request time limit expired on route {RouteTemplate}; answered with 504")]
    public static partial void RequestTimedOut(ILogger logger, string routeTemplate);
}
