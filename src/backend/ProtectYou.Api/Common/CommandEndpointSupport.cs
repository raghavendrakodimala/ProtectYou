using System.Globalization;
using System.Text.Json;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.Common;

/// <summary>The request steps every claim command endpoint shares: the refusal path, envelope binding and body fingerprinting.</summary>
internal static class CommandEndpointSupport
{
    /// <summary>The one refusal path before the pipeline runs (body, key, <c>If-Match</c>).</summary>
    /// <param name="error">The refusal.</param>
    /// <param name="context">The request.</param>
    /// <param name="mapper">The error mapper.</param>
    /// <returns>The <c>ProblemDetails</c> result.</returns>
    internal static IResult Refuse(DomainError error, HttpContext context, ProblemDetailsMapper mapper) =>
        TypedResults.Problem(mapper.ToProblem(error, context));

    /// <summary>
    /// CP-2: binds the headers in the fixed order (key, then <c>If-Match</c> for a versioned command; the first refusal
    /// wins, T3.09 ruling 3) and computes the fingerprint from the route pattern, the route values and the body.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="number">The normalized claim number.</param>
    /// <param name="versioned">True for a versioned command (<c>If-Match</c> required).</param>
    /// <param name="jsonBody">The serialized bound body; empty when the command has none.</param>
    /// <param name="paymentNumber">The routed payment number of E34 to E36, or null.</param>
    /// <returns>The envelope, or the refusal.</returns>
    internal static Result<CommandEnvelope> BindEnvelope(
        HttpContext context, ClaimNumber number, bool versioned, ReadOnlySpan<byte> jsonBody = default, int? paymentNumber = null)
    {
        var key = IdempotencyKeyBinder.Bind(context.Request.Headers);
        if (!key.IsSuccess)
        {
            return Result<CommandEnvelope>.Failure(key.Error);
        }

        int? expected = null;
        if (versioned)
        {
            var match = IfMatchBinder.Bind(context.Request.Headers);
            if (!match.IsSuccess)
            {
                return Result<CommandEnvelope>.Failure(match.Error);
            }

            expected = match.Value;
        }

        var pattern = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText
            ?? throw new InvalidOperationException("A command endpoint is a route endpoint.");
        var routeValues = new Dictionary<string, string>(StringComparer.Ordinal) { ["claimNumber"] = number.Value };
        if (paymentNumber is { } payment)
        {
            routeValues["paymentNumber"] = payment.ToString(CultureInfo.InvariantCulture);
        }

        var fingerprint = RequestFingerprint.Compute(context.Request.Method, pattern, routeValues, jsonBody);
        return Result<CommandEnvelope>.Success(new CommandEnvelope(number, key.Value, fingerprint, expected));
    }

    /// <summary>The bound request body as the fingerprint's JSON bytes (the body, as the client's serializer wrote it).</summary>
    /// <param name="body">The bound body record.</param>
    /// <param name="options">The configured JSON options.</param>
    /// <returns>The UTF-8 JSON bytes.</returns>
    internal static byte[] BodyBytes(object body, JsonSerializerOptions options) =>
        JsonSerializer.SerializeToUtf8Bytes(body, body.GetType(), options);
}
