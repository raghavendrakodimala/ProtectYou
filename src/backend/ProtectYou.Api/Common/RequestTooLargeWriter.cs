using Microsoft.AspNetCore.Diagnostics;
using ProtectYou.Api.Common.Logging;

namespace ProtectYou.Api.Common;

/// <summary>
/// Writes the 413 <c>ProblemDetails</c> that minimal-API body binding leaves empty (LLD-2.11 "Empty 413 from body
/// binding", OQ-T3.02-1; HLD-6.16 "Middleware order after H54"; SEC-11). Registered as
/// <c>app.UseStatusCodePages(RequestTooLargeWriter.WriteAsync)</c> right after <c>UseRequestLocalization</c>, so the body
/// is in the request language and inside the exception handler.
/// </summary>
/// <remarks>
/// The framework calls it only for a 400–599 response that has not started and has no body and no content type. It acts
/// only on 413; for every other status it returns without writing, so other empty responses stay empty. For a 413 it
/// logs <see cref="PipelineLog.RequestTooLarge"/> (1006, <c>Warning</c>, route template only) and writes
/// <see cref="ProblemDetailsMapper.ToProblem"/> of <see cref="RequestTooLargeMapping.ErrorFor"/> through
/// <c>TypedResults.Problem(...).ExecuteAsync</c>, the same path as <see cref="GlobalExceptionHandler"/>. No framework text
/// is written.
/// </remarks>
public static class RequestTooLargeWriter
{
    /// <summary>The logger category of the writer's 1006 entry.</summary>
    private static readonly string LoggerCategory = typeof(RequestTooLargeWriter).FullName!;

    /// <summary>Writes the 413 body, or nothing for any other status.</summary>
    /// <param name="context">The status-code-pages context.</param>
    /// <returns>A task that completes when the body is written.</returns>
    public static async Task WriteAsync(StatusCodeContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var httpContext = context.HttpContext;
        if (httpContext.Response.StatusCode != StatusCodes.Status413PayloadTooLarge)
        {
            return;
        }

        var services = httpContext.RequestServices;
        var endpoint = httpContext.GetEndpoint();
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(LoggerCategory);
        PipelineLog.RequestTooLarge(logger, RouteTemplates.Of(endpoint));

        var problem = services.GetRequiredService<ProblemDetailsMapper>().ToProblem(RequestTooLargeMapping.ErrorFor(endpoint), httpContext);
        await TypedResults.Problem(problem).ExecuteAsync(httpContext);
    }
}
