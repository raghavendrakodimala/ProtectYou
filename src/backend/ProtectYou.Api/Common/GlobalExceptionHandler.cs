using Microsoft.AspNetCore.Diagnostics;
using ProtectYou.Api.Common.Logging;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.Common;

/// <summary>
/// The application's one <see cref="IExceptionHandler"/> (HLD-5.6, HLD-6.2, HLD-6.16 item 2, LLD-H54 H54-5, CP-9;
/// SEC-11). <c>UseExceptionHandler</c> is the first middleware <c>Program</c> adds (Security step 6), so every exception
/// thrown inside the application's pipeline ends here.
/// </summary>
/// <remarks>
/// <para>
/// Kestrel's request-size <see cref="BadHttpRequestException"/> (status 413) that propagates (an endpoint that reads its
/// own body) becomes the 413 chosen by <see cref="RequestTooLargeMapping.ErrorFor"/> (<c>REQUEST_TOO_LARGE</c> today) and
/// logs <see cref="PipelineLog.RequestTooLarge"/> (1006, <c>Warning</c>, route template only; SAR-2-05, R8-9); the empty
/// 413 of minimal-API body binding is written by <see cref="RequestTooLargeWriter"/> through the same mapping. Every other
/// exception becomes the fixed 500 <c>INTERNAL_ERROR</c> and logs <see cref="PipelineLog.UnhandledException"/> (1001,
/// <c>Error</c>) once, with the exception, the route template and the trace id; never the request body.
/// </para>
/// <para>
/// The body is written through <see cref="ProblemDetailsMapper"/> and the problem-details service in the request's UI
/// culture (read from <c>IRequestCultureFeature</c>, which stays on the context although this handler runs outside
/// request localization; LD-24): <c>type</c>, <c>title</c>, <c>status</c>, <c>code</c>, a fixed <c>detail</c> and
/// <c>traceId</c>, in every environment, never an exception type, message, stack, SQL or constraint name. The handler
/// always reports the exception as handled, so the framework neither logs it again (the default
/// <c>SuppressDiagnosticsCallback</c>) nor reaches the developer exception page (T0.05 decision c). Client aborts never
/// reach it: the framework's exception middleware answers them itself (499, logged at <c>Debug</c>).
/// </para>
/// </remarks>
/// <param name="mapper">The one <c>ProblemDetails</c> mapper.</param>
/// <param name="logger">The logger for the two pipeline events.</param>
public sealed class GlobalExceptionHandler(ProblemDetailsMapper mapper, ILogger<GlobalExceptionHandler> logger)
    : IExceptionHandler
{
    /// <inheritdoc />
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(exception);

        // The exception middleware clears the endpoint from the context before it calls the handlers.
        var endpoint = httpContext.Features.Get<IExceptionHandlerFeature>()?.Endpoint ?? httpContext.GetEndpoint();
        var routeTemplate = RouteTemplates.Of(endpoint);

        DomainError error;
        if (exception is BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge })
        {
            error = RequestTooLargeMapping.ErrorFor(endpoint);
            PipelineLog.RequestTooLarge(logger, routeTemplate);
        }
        else
        {
            error = ApiErrors.InternalError();
            PipelineLog.UnhandledException(logger, exception, routeTemplate, ProblemDetailsMapper.TraceId(httpContext));
        }

        var problem = mapper.ToProblem(error, httpContext);
        await TypedResults.Problem(problem).ExecuteAsync(httpContext);
        return true;
    }
}
