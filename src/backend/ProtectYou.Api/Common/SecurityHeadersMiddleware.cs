namespace ProtectYou.Api.Common;

/// <summary>
/// Response security headers (Security "Other controls", "Transport and headers"; LD-20; BF-02, SEC-04). Sits right
/// after the empty-413 writer, inside the exception handler and request localization (Security step 6, HLD-6.16
/// "Middleware order after H54"), so every response the application writes carries the headers, including the 500 of
/// <see cref="GlobalExceptionHandler"/>, the 413 of <see cref="RequestTooLargeWriter"/>, and later the 401, 403, 429 and
/// 504.
/// </summary>
/// <remarks>
/// The headers are set when the response starts (<see cref="HttpResponse.OnStarting(Func{object, Task}, object)"/>),
/// because the exception handler clears the headers of a failed response before it writes its own body. Every response
/// gets <c>X-Content-Type-Options: nosniff</c>, <c>Referrer-Policy: no-referrer</c> and
/// <c>Cross-Origin-Opener-Policy: same-origin</c>. An HTML response (<c>index.html</c>, the SPA fallback included) gets
/// the LD-20 policy <see cref="HtmlContentSecurityPolicy"/>; every other response (API JSON and <c>ProblemDetails</c>)
/// gets <see cref="ApiContentSecurityPolicy"/>. No HSTS and no HTTPS redirection (SAR-1-04). <c>Cache-Control:
/// no-store</c> is set by <see cref="NoStoreHeaderMiddleware"/>.
/// </remarks>
/// <param name="next">The rest of the pipeline.</param>
public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    /// <summary>The LD-20 content security policy of every <c>index.html</c> response.</summary>
    public const string HtmlContentSecurityPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; font-src 'self'; img-src 'self' data:; "
        + "connect-src 'self'; object-src 'none'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'";

    /// <summary>The content security policy of API JSON responses (LD-20).</summary>
    public const string ApiContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'";

    /// <summary>The <c>Referrer-Policy</c> header name.</summary>
    public const string ReferrerPolicyHeader = "Referrer-Policy";

    /// <summary>The <c>Cross-Origin-Opener-Policy</c> header name.</summary>
    public const string CrossOriginOpenerPolicyHeader = "Cross-Origin-Opener-Policy";

    private const string HtmlMediaType = "text/html";

    /// <summary>Registers the headers for the response and runs the rest of the pipeline.</summary>
    /// <param name="context">The request.</param>
    /// <returns>A task that completes when the rest of the pipeline has.</returns>
    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        context.Response.OnStarting(
            static state =>
            {
                Apply((HttpResponse)state);
                return Task.CompletedTask;
            },
            context.Response);
        return next(context);
    }

    /// <summary>Sets the security headers on a response that is about to start.</summary>
    /// <param name="response">The response.</param>
    private static void Apply(HttpResponse response)
    {
        var headers = response.Headers;
        headers.XContentTypeOptions = "nosniff";
        headers[ReferrerPolicyHeader] = "no-referrer";
        headers[CrossOriginOpenerPolicyHeader] = "same-origin";
        headers.ContentSecurityPolicy = IsHtml(response.ContentType) ? HtmlContentSecurityPolicy : ApiContentSecurityPolicy;
    }

    private static bool IsHtml(string? contentType) =>
        contentType is not null && contentType.StartsWith(HtmlMediaType, StringComparison.OrdinalIgnoreCase);
}
