namespace ProtectYou.Api.Common;

/// <summary>
/// <c>Cache-Control: no-store</c> on every response (Security "Other controls", "Transport and headers"; HLD-6.11;
/// NFR-04). Registered right after <see cref="SecurityHeadersMiddleware"/>, at the "security headers" position of
/// Security step 6 (HLD-6.16 "Middleware order after H54"), so error responses (500, 413 and later 401, 403, 429, 504)
/// carry it too.
/// </summary>
/// <remarks>
/// Set when the response starts, because the exception handler clears the headers of a failed response before it writes
/// its own body; it replaces any <c>Cache-Control</c> value set further in.
/// </remarks>
/// <param name="next">The rest of the pipeline.</param>
public sealed class NoStoreHeaderMiddleware(RequestDelegate next)
{
    /// <summary>The <c>Cache-Control</c> value of every response.</summary>
    public const string NoStore = "no-store";

    /// <summary>Registers the header for the response and runs the rest of the pipeline.</summary>
    /// <param name="context">The request.</param>
    /// <returns>A task that completes when the rest of the pipeline has.</returns>
    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        context.Response.OnStarting(
            static state =>
            {
                ((HttpResponse)state).Headers.CacheControl = NoStore;
                return Task.CompletedTask;
            },
            context.Response);
        return next(context);
    }
}
