using System.Globalization;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;
using ProtectYou.Api.Claims;
using ProtectYou.Api.Common;
using ProtectYou.Api.Common.Limits;
using ProtectYou.Application.Caseload;
using ProtectYou.Application.Common;
using ProtectYou.Application.Communications;
using ProtectYou.Domain.Claims;

namespace ProtectYou.Api.Communications;

/// <summary>
/// The claimant email endpoint (S3; API contracts "Endpoint catalogue" E45; US-68, FR-142, FR-143). An append: it takes an
/// <c>Idempotency-Key</c> and no <c>If-Match</c>, never bumps the claim version, never answers 412 and returns 201 with
/// <c>AppendResponse</c>, the item's <c>Location</c> and the current <c>ETag</c>.
/// </summary>
public static class ClaimantEmailEndpoints
{
    /// <summary>The E45 route, relative to the <c>/api</c> group.</summary>
    public const string Route = "/claims/" + RouteConstraints.ClaimNumber + "/claimant-emails";

    private const string Command = "SendClaimantEmail";

    /// <summary>
    /// Maps E45 inside the <c>/api</c> route group (<see cref="ApiRouteGroup.Map"/>): <c>AdjusterOnly</c>, rate-limit policy
    /// <c>commands</c> (LLD-H54 H54-4), the group's default request timeout.
    /// </summary>
    /// <param name="api">The <c>/api</c> route group.</param>
    /// <returns>The route group.</returns>
    public static RouteGroupBuilder MapClaimantEmailEndpoints(this RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);

        api.MapPost(Route, SendAsync)
            .AsAdjusterCommand()
            .Produces<AppendResponse<MessageDto>>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        return api;
    }

    /// <summary>
    /// E45: 201 <see cref="AppendResponse{T}"/> of <see cref="MessageDto"/> with <c>Location</c> and the unchanged claim
    /// version as <c>ETag</c> (a replay answers the stored 201 from the current state); 400 for a missing or invalid
    /// <c>Idempotency-Key</c> or a body that does not bind; 403 <c>ROLE_NOT_PERMITTED</c>; 404 <c>CLAIM_NOT_FOUND</c>;
    /// 422 <c>TEXT_LENGTH_INVALID</c> (field <c>subject</c> or <c>text</c>) or <c>IDEMPOTENCY_KEY_REUSED</c>.
    /// </summary>
    /// <param name="claimNumber">The route value; normalized before use.</param>
    /// <param name="request">The bound body.</param>
    /// <param name="sendClaimantEmail">The use case.</param>
    /// <param name="jsonOptions">The app's JSON options (the fingerprint's body source, Amendment B).</param>
    /// <param name="mapper">The one <c>ProblemDetails</c> mapper.</param>
    /// <param name="loggers">The logger factory.</param>
    /// <param name="context">The request.</param>
    /// <param name="ct">The request's abort token.</param>
    /// <returns>The result.</returns>
    public static async Task<IResult> SendAsync(
        string claimNumber,
        ClaimantEmailRequest request,
        SendClaimantEmail sendClaimantEmail,
        IOptions<JsonOptions> jsonOptions,
        ProblemDetailsMapper mapper,
        ILoggerFactory loggers,
        HttpContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(claimNumber);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(sendClaimantEmail);
        ArgumentNullException.ThrowIfNull(jsonOptions);
        ArgumentNullException.ThrowIfNull(mapper);
        ArgumentNullException.ThrowIfNull(loggers);
        ArgumentNullException.ThrowIfNull(context);

        // CP-2: the framework bound the body; then the Idempotency-Key. An append takes no If-Match.
        var envelope = CommandEndpointSupport.BindEnvelope(
            context, ClaimNumber.Normalize(claimNumber), versioned: false,
            CommandEndpointSupport.BodyBytes(request, jsonOptions.Value.SerializerOptions));
        if (!envelope.IsSuccess)
        {
            return CommandEndpointSupport.Refuse(envelope.Error, context, mapper);
        }

        var number = envelope.Value.ClaimNumber;
        var outcome = await sendClaimantEmail.ExecuteAsync(envelope.Value, new NewClaimantEmail(request.Subject, request.Text), ct);

        // CP-9: the Application result becomes the wire response; every other outcome passes through unchanged.
        var mapped = outcome.Project(result => AppendResponse<MessageDto>.From(result, MessageDto.From));

        return CommandResults.Map(
            mapped,
            context,
            mapper,
            loggers.CreateLogger(typeof(ClaimantEmailEndpoints)),
            Command,
            envelope.Value,
            resource => string.Create(
                CultureInfo.InvariantCulture, $"{ApiRouteGroup.Prefix}/claims/{number.Value}/claimant-emails/{resource.Reference}"));
    }
}
