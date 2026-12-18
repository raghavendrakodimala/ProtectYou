using System.Globalization;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;
using ProtectYou.Api.Common;
using ProtectYou.Api.Common.Limits;
using ProtectYou.Application.Caseload;
using ProtectYou.Application.Claims;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;

namespace ProtectYou.Api.Claims;

/// <summary>
/// The append endpoints (API contracts "Endpoint catalogue", "Conventions"; CP-1, CP-2, CP-9). T7.01 maps E37; T7.03,
/// T7.04 and T7.05 add E38 to E40 in this file. Appends take an <c>Idempotency-Key</c> and no <c>If-Match</c>, never bump
/// the claim version, never answer 412 and return 201 with <c>AppendResponse</c>, the item's <c>Location</c> and the
/// current <c>ETag</c>.
/// </summary>
public static class AppendEndpoints
{
    /// <summary>The E37 route.</summary>
    public const string NotesRoute = "/api/claims/" + RouteConstraints.ClaimNumber + "/notes";

    private const string FileNoteCommand = "AddFileNote";

    /// <summary>
    /// Maps E37 inside the <c>/api</c> route group (<see cref="ApiRouteGroup.Map"/>): <c>AdjusterOnly</c>, rate-limit policy
    /// <c>commands</c> (LLD-H54 H54-4), the group's default request timeout.
    /// </summary>
    /// <param name="api">The <c>/api</c> route group.</param>
    /// <returns>The route group.</returns>
    public static RouteGroupBuilder MapAppendEndpoints(this RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);

        api.MapPost(NotesRoute[ApiRouteGroup.Prefix.Length..], AddFileNoteAsync)
            .AsAdjusterCommand()
            .Produces<AppendResponse<FileNoteDto>>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
        return api;
    }

    /// <summary>
    /// E37: 201 <see cref="AppendResponse{T}"/> of <see cref="FileNoteDto"/> with <c>Location</c> and the unchanged claim
    /// version as <c>ETag</c> (a replay answers the stored 201 from the current state); 400 for a missing or invalid
    /// <c>Idempotency-Key</c> or a body that does not bind; 403 <c>ROLE_NOT_PERMITTED</c>; 404 <c>CLAIM_NOT_FOUND</c>;
    /// 422 <c>TEXT_LENGTH_INVALID</c> or <c>IDEMPOTENCY_KEY_REUSED</c>.
    /// </summary>
    /// <param name="claimNumber">The route value; normalized before use.</param>
    /// <param name="request">The bound body.</param>
    /// <param name="addFileNote">The use case.</param>
    /// <param name="jsonOptions">The app's JSON options (the fingerprint's body source, Amendment B).</param>
    /// <param name="mapper">The one <c>ProblemDetails</c> mapper.</param>
    /// <param name="loggers">The logger factory.</param>
    /// <param name="context">The request.</param>
    /// <param name="ct">The request's abort token.</param>
    /// <returns>The result.</returns>
    public static async Task<IResult> AddFileNoteAsync(
        string claimNumber,
        FileNoteRequest request,
        AddFileNote addFileNote,
        IOptions<JsonOptions> jsonOptions,
        ProblemDetailsMapper mapper,
        ILoggerFactory loggers,
        HttpContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(claimNumber);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(addFileNote);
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
        var outcome = await addFileNote.ExecuteAsync(envelope.Value, new NewFileNote(request.Text), ct);

        // CP-9: the Application result becomes the wire response; every other outcome passes through unchanged.
        var mapped = outcome.Project(result => AppendResponse<FileNoteDto>.From(result, FileNoteDto.From));

        return CommandResults.Map(
            mapped,
            context,
            mapper,
            loggers.CreateLogger(typeof(AppendEndpoints)),
            FileNoteCommand,
            envelope.Value,
            resource => string.Create(
                CultureInfo.InvariantCulture, $"{ApiRouteGroup.Prefix}/claims/{number.Value}/notes/{resource.Reference}"));
    }
}
