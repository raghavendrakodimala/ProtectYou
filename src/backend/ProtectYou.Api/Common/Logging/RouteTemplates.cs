namespace ProtectYou.Api.Common.Logging;

/// <summary>
/// The one lookup of the route template that pipeline log events carry (LLD-2.11 "Error model as built (code audit
/// T3.02)", route template in logs; HLD-6.11): the endpoint's <c>RoutePattern.RawText</c>, never the raw path. Used by
/// <see cref="GlobalExceptionHandler"/>, <see cref="RequestTooLargeWriter"/> and, from T3.03, the request log.
/// </summary>
internal static class RouteTemplates
{
    /// <summary>The route template logged when no route endpoint was selected.</summary>
    public const string None = "(none)";

    /// <summary>The route template of <paramref name="endpoint"/>, else <see cref="None"/>.</summary>
    /// <param name="endpoint">The selected endpoint, if any.</param>
    /// <returns>The raw route pattern text, or <see cref="None"/>.</returns>
    public static string Of(Endpoint? endpoint) => (endpoint as RouteEndpoint)?.RoutePattern.RawText ?? None;
}
