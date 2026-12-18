using ProtectYou.Api.Common.Logging;

namespace ProtectYou.Api.Common.Limits;

/// <summary>
/// The timeout response writer of every named request-timeout policy (LLD-H54 H54-4 "Timeouts"): logs
/// <see cref="PipelineLog.RequestTimedOut"/> (<c>Warning</c>, route template only) and writes 504 <c>REQUEST_TIMEOUT</c>
/// <c>ProblemDetails</c> through <see cref="ProblemDetailsMapper"/>. The framework calls it only when the response has not
/// started; the check is repeated here.
/// </summary>
public static class RequestTimeoutWriter
{
    private static readonly string LoggerCategory = typeof(RequestTimeoutWriter).FullName!;

    /// <summary>Writes the 504 body.</summary>
    /// <param name="context">The timed-out request.</param>
    /// <returns>A task that completes when the body is written.</returns>
    public static async Task WriteAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Response.HasStarted)
        {
            return;
        }

        var services = context.RequestServices;
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(LoggerCategory);
        PipelineLog.RequestTimedOut(logger, RouteTemplates.Of(context.GetEndpoint()));

        var problem = services.GetRequiredService<ProblemDetailsMapper>().ToProblem(ApiErrors.RequestTimeout(), context);
        await TypedResults.Problem(problem).ExecuteAsync(context);
    }
}
