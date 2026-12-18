using Microsoft.AspNetCore.Http.Features;
using ProtectYou.Api.Claims;
using ProtectYou.Api.Common;
using ProtectYou.Api.Common.Limits;
using ProtectYou.Application.Caseload;
using ProtectYou.Application.Common;
using ProtectYou.Application.Documents;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.Documents;

/// <summary>
/// The document endpoints. T7.03 maps E40 attach a document (API contracts "Endpoint catalogue"; LLD-7 "Streaming
/// upload"; SQ-09; FR-73…FR-77).
/// </summary>
public static class DocumentEndpoints
{
    /// <summary>The route of E40, relative to the <c>/api</c> group.</summary>
    public const string AttachRoute = "/claims/" + RouteConstraints.ClaimNumber + "/documents";

    /// <summary>
    /// The room above <c>MaxDocumentBytes</c> that E40's Kestrel body limit leaves for the multipart framing: two text
    /// fields of at most <see cref="MultipartRequestReader.MaxFieldBytes"/> each, plus boundaries and part headers.
    /// </summary>
    public const long FormOverheadBytes = (2 * MultipartRequestReader.MaxFieldBytes) + (32 * 1024);

    /// <summary>The route of E16, relative to the <c>/api</c> group.</summary>
    public const string DownloadRoute = AttachRoute + "/{documentId:guid}/content";

    private const string CommandName = "AttachDocument";

    /// <summary>
    /// Maps E40 on the <c>/api</c> group: <c>AdjusterOnly</c>, rate-limit policy <c>uploads</c>, request-timeout policy
    /// <c>uploads</c> (the endpoint's own metadata wins over the group's <c>default</c>), the 413 marker of a document
    /// upload, and no antiforgery (bearer authentication; the body is read as a stream, never bound).
    /// </summary>
    /// <param name="api">The <c>/api</c> route group.</param>
    /// <returns>The route group.</returns>
    public static RouteGroupBuilder MapDocumentEndpoints(this RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);

        api.MapPost(AttachRoute, AttachAsync)
            .Produces<AppendResponse<DocumentDto>>(StatusCodes.Status201Created)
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

        api.MapGet(DownloadRoute, DownloadAsync)
            .Produces(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequireAuthorization(AuthorizationPolicies.Authenticated)
            .RequireRateLimiting(RateLimitPolicies.Reads)
            .WithRequestTimeout(RequestTimeoutPolicies.Download);
        return api;
    }

    /// <summary>
    /// E16: 200 file stream with the stored content type and <c>Content-Disposition: attachment</c> (framework-encoded,
    /// RFC 5987; SEC-08); 404 <c>CLAIM_NOT_FOUND</c> or <c>DOCUMENT_NOT_FOUND</c> (a document of another claim, SEC-09).
    /// <c>X-Content-Type-Options: nosniff</c> and <c>Cache-Control: no-store</c> come from the global middleware.
    /// </summary>
    /// <param name="claimNumber">The route value (constrained, normalized here).</param>
    /// <param name="documentId">The document id.</param>
    /// <param name="useCase">The use case.</param>
    /// <param name="mapper">The one <c>ProblemDetails</c> mapper.</param>
    /// <param name="context">The request.</param>
    /// <param name="ct">The request's abort token.</param>
    /// <returns>The result.</returns>
    public static async Task<IResult> DownloadAsync(
        string claimNumber,
        Guid documentId,
        GetDocumentContent useCase,
        ProblemDetailsMapper mapper,
        HttpContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(claimNumber);
        ArgumentNullException.ThrowIfNull(useCase);
        ArgumentNullException.ThrowIfNull(mapper);
        ArgumentNullException.ThrowIfNull(context);

        var result = await useCase.ExecuteAsync(ClaimNumber.Normalize(claimNumber), documentId, ct);
        if (!result.IsSuccess)
        {
            return CommandEndpointSupport.Refuse(result.Error, context, mapper);
        }

        var download = result.Value;
        return TypedResults.Stream(download.Content, contentType: download.ContentType, fileDownloadName: download.FileName);
    }

    /// <summary>
    /// E40: 201 <see cref="AppendResponse{T}"/> of <see cref="DocumentDto"/> (also a replay); 400 <c>VALIDATION_FAILED</c>
    /// (key, type, confirmation absent, no file, section order); 403; 404 <c>CLAIM_NOT_FOUND</c>; 413
    /// <c>DOCUMENT_TOO_LARGE</c>; 415 <c>DOCUMENT_TYPE_NOT_ALLOWED</c>; 422 <c>CLAIM_NUMBER_CONFIRMATION_REQUIRED</c> or
    /// <c>IDEMPOTENCY_KEY_REUSED</c>. The use case is awaited here, never detached, so the <c>uploads</c> permit is held
    /// until it ends (SQ-09 "Cancellation boundary").
    /// </summary>
    /// <param name="claimNumber">The route value (constrained, normalized here).</param>
    /// <param name="context">The request.</param>
    /// <param name="useCase">The use case.</param>
    /// <param name="defaults">The business defaults (size limit, configured types).</param>
    /// <param name="mapper">The one <c>ProblemDetails</c> mapper.</param>
    /// <param name="loggers">The logger factory.</param>
    /// <param name="ct">The request's abort token (the <c>uploads</c> time limit is linked to it).</param>
    /// <returns>The result.</returns>
    public static async Task<IResult> AttachAsync(
        string claimNumber,
        HttpContext context,
        AttachDocument useCase,
        IBusinessDefaults defaults,
        ProblemDetailsMapper mapper,
        ILoggerFactory loggers,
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

        // The Kestrel limit of E40: one file at most plus the multipart framing (LLD-7, SA-04); the use case's own
        // MaxDocumentBytes + 1 cut-off gives the same 413 for a body that fits under it.
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } sizeLimit)
        {
            sizeLimit.MaxRequestBodySize = snapshot.MaxDocumentBytes + FormOverheadBytes;
        }

        var key = IdempotencyKeyBinder.Bind(context.Request.Headers);
        if (!key.IsSuccess)
        {
            return CommandEndpointSupport.Refuse(key.Error, context, mapper);
        }

        var parts = await MultipartRequestReader.ReadAsync(context.Request, snapshot, ct);
        if (!parts.IsSuccess)
        {
            return CommandEndpointSupport.Refuse(parts.Error, context, mapper);
        }

        var pattern = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText
            ?? throw new InvalidOperationException("E40 runs only as a routed endpoint.");
        var upload = parts.Value;
        CommandOutcome<AppendResult<DocumentRow>> outcome;
        try
        {
            outcome = await useCase.ExecuteAsync(
                new AttachDocumentInput(
                    number,
                    key.Value,
                    context.Request.Method,
                    pattern,
                    upload.Type,
                    upload.ConfirmedClaimNumber,
                    upload.FileName,
                    upload.File),
                ct);
        }
        catch (MalformedUploadException malformed)
        {
            return CommandEndpointSupport.Refuse(MultipartRequestReader.ValidationError(malformed.Field, malformed.Rule), context, mapper);
        }

        return CommandResults.Map(
            outcome.Project(result => AppendResponse<DocumentDto>.From(result, DocumentDto.From)),
            context,
            mapper,
            loggers.CreateLogger(typeof(DocumentEndpoints)),
            CommandName,

            // The multipart fingerprint is computed inside the use case; the log needs only the claim number and no version.
            new CommandEnvelope(number, key.Value, string.Empty, ExpectedVersion: null),
            resource => $"{ApiRouteGroup.Prefix}/claims/{number.Value}/documents/{resource.Reference}/content");
    }
}
