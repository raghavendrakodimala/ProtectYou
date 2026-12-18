using Microsoft.AspNetCore.Http.Features;
using ProtectYou.Api.Claims;
using ProtectYou.Api.Common;
using ProtectYou.Api.Common.Limits;
using ProtectYou.Api.Documents;
using ProtectYou.Application.Caseload;
using ProtectYou.Application.Common;
using ProtectYou.Application.Communications;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.Communications;

/// <summary>
/// The repairer message endpoints (API contracts "Endpoint catalogue"; LLD-7 "Streaming upload"; SQ-09 note): E38 send a
/// message and E39 log a reply, each with up to <c>MaxDocumentsPerMessage</c> files, all-or-nothing.
/// </summary>
public static class MessageEndpoints
{
    /// <summary>The E38 route, relative to the <c>/api</c> group.</summary>
    public const string OutboundRoute = "/claims/" + RouteConstraints.ClaimNumber + "/messages/outbound";

    /// <summary>The E39 route, relative to the <c>/api</c> group.</summary>
    public const string InboundRoute = "/claims/" + RouteConstraints.ClaimNumber + "/messages/inbound";

    private const string SendCommand = "SendRepairerMessage";
    private const string LogCommand = "LogRepairerReply";
    private const int Utf8BytesPerCharacter = 4;

    /// <summary>
    /// The Kestrel body limit of E38 and E39, derived from configuration (SA-04, ADR-0005): the files at their size limit,
    /// the text at its length in UTF-8 bytes, plus the form overhead of E40.
    /// </summary>
    /// <param name="defaults">The business defaults.</param>
    /// <returns>The limit in bytes.</returns>
    public static long RequestLimit(BusinessDefaultsSnapshot defaults)
    {
        ArgumentNullException.ThrowIfNull(defaults);
        return (defaults.MaxDocumentsPerMessage * defaults.MaxDocumentBytes)
            + ((long)defaults.MessageText.Max * Utf8BytesPerCharacter)
            + DocumentEndpoints.FormOverheadBytes;
    }

    /// <summary>
    /// Maps E38 and E39 on the <c>/api</c> group: <c>AdjusterOnly</c>, rate-limit policy <c>uploads</c>, request-timeout
    /// policy <c>uploads</c>, and the 413 marker of a document upload.
    /// </summary>
    /// <param name="api">The <c>/api</c> route group.</param>
    /// <returns>The route group.</returns>
    public static RouteGroupBuilder MapMessageEndpoints(this RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);

        Map(api, OutboundRoute, SendAsync);
        Map(api, InboundRoute, LogAsync);
        return api;
    }

    /// <summary>E38: 201 <see cref="AppendResponse{T}"/> of <see cref="MessageDto"/>; see <see cref="Handle"/>.</summary>
    /// <param name="claimNumber">The route value.</param>
    /// <param name="context">The request.</param>
    /// <param name="useCase">The use case.</param>
    /// <param name="defaults">The business defaults.</param>
    /// <param name="mapper">The one <c>ProblemDetails</c> mapper.</param>
    /// <param name="loggers">The logger factory.</param>
    /// <param name="ct">The request's abort token.</param>
    /// <returns>The result.</returns>
    public static Task<IResult> SendAsync(
        string claimNumber,
        HttpContext context,
        SendRepairerMessage useCase,
        IBusinessDefaults defaults,
        ProblemDetailsMapper mapper,
        ILoggerFactory loggers,
        CancellationToken ct) =>
        Handle(claimNumber, context, useCase, defaults, mapper, loggers, SendCommand, ct);

    /// <summary>E39: 201 <see cref="AppendResponse{T}"/> of <see cref="MessageDto"/>; see <see cref="Handle"/>.</summary>
    /// <param name="claimNumber">The route value.</param>
    /// <param name="context">The request.</param>
    /// <param name="useCase">The use case.</param>
    /// <param name="defaults">The business defaults.</param>
    /// <param name="mapper">The one <c>ProblemDetails</c> mapper.</param>
    /// <param name="loggers">The logger factory.</param>
    /// <param name="ct">The request's abort token.</param>
    /// <returns>The result.</returns>
    public static Task<IResult> LogAsync(
        string claimNumber,
        HttpContext context,
        LogRepairerReply useCase,
        IBusinessDefaults defaults,
        ProblemDetailsMapper mapper,
        ILoggerFactory loggers,
        CancellationToken ct) =>
        Handle(claimNumber, context, useCase, defaults, mapper, loggers, LogCommand, ct);

    private static void Map(RouteGroupBuilder api, string route, Delegate handler) =>
        api.MapPost(route, handler)
            .Produces<AppendResponse<MessageDto>>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge)
            .ProducesProblem(StatusCodes.Status415UnsupportedMediaType)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .RequireAuthorization(AuthorizationPolicies.AdjusterOnly)
            .RequireRateLimiting(RateLimitPolicies.Uploads)
            .WithRequestTimeout(RequestTimeoutPolicies.Uploads)
            .WithMetadata(RequestTooLargeMapping.DocumentUpload);

    // 400 VALIDATION_FAILED (key, fields, order, count mismatch); 403; 404 CLAIM_NOT_FOUND; 413 DOCUMENT_TOO_LARGE; 415;
    // 422 RECIPIENT_NOT_ALLOWED, TEXT_LENGTH_INVALID, CLAIM_NUMBER_CONFIRMATION_REQUIRED, MESSAGE_DOCUMENT_LIMIT_EXCEEDED,
    // IDEMPOTENCY_KEY_REUSED. The use case is awaited here, never detached (SQ-09 "Cancellation boundary").
    private static async Task<IResult> Handle(
        string claimNumber,
        HttpContext context,
        RepairerMessageUseCase useCase,
        IBusinessDefaults defaults,
        ProblemDetailsMapper mapper,
        ILoggerFactory loggers,
        string commandName,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(claimNumber);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(useCase);
        ArgumentNullException.ThrowIfNull(defaults);
        ArgumentNullException.ThrowIfNull(mapper);
        ArgumentNullException.ThrowIfNull(loggers);

        var snapshot = defaults.Current;
        var number = ClaimNumber.Normalize(claimNumber);

        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } sizeLimit)
        {
            sizeLimit.MaxRequestBodySize = RequestLimit(snapshot);
        }

        var key = IdempotencyKeyBinder.Bind(context.Request.Headers);
        if (!key.IsSuccess)
        {
            return CommandEndpointSupport.Refuse(key.Error, context, mapper);
        }

        var parts = await MessageMultipartReader.ReadAsync(context.Request, snapshot, ct);
        if (!parts.IsSuccess)
        {
            return CommandEndpointSupport.Refuse(parts.Error, context, mapper);
        }

        var pattern = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText
            ?? throw new InvalidOperationException("E38 and E39 run only as routed endpoints.");
        var upload = parts.Value;
        CommandOutcome<AppendResult<MessageRow>> outcome;
        try
        {
            outcome = await useCase.ExecuteAsync(
                new RepairerMessageInput(
                    number,
                    key.Value,
                    context.Request.Method,
                    pattern,
                    upload.RepairerId,
                    upload.Text,
                    upload.ConfirmedClaimNumber,
                    upload.DocumentTypes,
                    upload.Files),
                ct);
        }
        catch (MalformedUploadException malformed)
        {
            return CommandEndpointSupport.Refuse(MultipartRequestReader.ValidationError(malformed.Field, malformed.Rule), context, mapper);
        }

        return CommandResults.Map(
            outcome.Project(result => AppendResponse<MessageDto>.From(result, MessageDto.From)),
            context,
            mapper,
            loggers.CreateLogger(typeof(MessageEndpoints)),
            commandName,
            new CommandEnvelope(number, key.Value, string.Empty, ExpectedVersion: null),
            _ => $"{ApiRouteGroup.Prefix}/claims/{number.Value}/messages");
    }
}
