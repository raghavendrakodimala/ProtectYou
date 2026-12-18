using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using ProtectYou.Api.Common.Logging;

namespace ProtectYou.Api.Common.Limits;

/// <summary>
/// The rate limiter's <c>OnRejected</c> (LLD-H54 H54-4 "<c>OnRejected</c>"; HLD-6.16; R8-5): answers 429 <c>RATE_LIMITED</c>
/// <c>ProblemDetails</c> through <see cref="ProblemDetailsMapper"/> with a <c>Retry-After</c> header, logs
/// <see cref="PipelineLog.RateLimited"/> (<c>Debug</c>) for every refusal and <see cref="PipelineLog.RateLimitedWarning"/>
/// (<c>Warning</c>) at most once per (policy, partition) per 10 s through <see cref="RateLimitWarningGate"/>. Nothing else runs.
/// </summary>
public static class RateLimitRejection
{
    private static readonly string LoggerCategory = typeof(RateLimitRejection).FullName!;

    /// <summary>The <c>Retry-After</c> value in whole seconds: at least 1, the ceiling of the lease's retry-after metadata.</summary>
    /// <param name="lease">The refused lease.</param>
    /// <returns>The seconds.</returns>
    public static int RetryAfterSeconds(RateLimitLease lease)
    {
        ArgumentNullException.ThrowIfNull(lease);

        return lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter)
            ? (int)Math.Max(1, Math.Ceiling(retryAfter.TotalSeconds))
            : 1;
    }

    /// <summary>Writes the refusal. Used as <c>RateLimiterOptions.OnRejected</c>.</summary>
    /// <param name="context">The refused request.</param>
    /// <param name="cancellationToken">The request token.</param>
    /// <returns>A task that completes when the body is written.</returns>
    public static async ValueTask OnRejectedAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        var http = context.HttpContext;
        var services = http.RequestServices;
        var endpoint = http.GetEndpoint();

        var policy = endpoint?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName ?? RateLimitPolicies.None;
        var partition = RateLimitPartitionKeys.For(http, policy);
        var routeTemplate = RouteTemplates.Of(endpoint);
        var userId = RateLimitPartitionKeys.UserId(http)?.ToString("D") ?? RequestLogMiddleware.Anonymous;

        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(LoggerCategory);
        PipelineLog.RateLimited(logger, routeTemplate, policy, userId);
        if (services.GetRequiredService<RateLimitWarningGate>().TryAcquire(policy, partition))
        {
            PipelineLog.RateLimitedWarning(logger, routeTemplate, policy, userId);
        }

        http.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        http.Response.Headers.RetryAfter = RetryAfterSeconds(context.Lease).ToString(CultureInfo.InvariantCulture);

        var problem = services.GetRequiredService<ProblemDetailsMapper>().ToProblem(ApiErrors.RateLimited(), http);
        await TypedResults.Problem(problem).ExecuteAsync(http);
    }
}
