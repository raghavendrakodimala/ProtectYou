using System.Globalization;
using Microsoft.AspNetCore.Http.HttpResults;
using ProtectYou.Api.Common;
using ProtectYou.Api.Common.Limits;
using ProtectYou.Api.Common.Text;
using ProtectYou.Application.Caseload;
using ProtectYou.Application.Claims;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.Claims;

/// <summary>The claim read endpoints (API contracts "Endpoint catalogue"): E11, and the detail lists E15 and E17 to E20 (T5.07).</summary>
public static class ClaimReadEndpoints
{
    /// <summary>The E11 route.</summary>
    public const string ClaimRoute = ApiRouteGroup.Prefix + "/claims/" + RouteConstraints.ClaimNumber;

    /// <summary>The E15 route.</summary>
    public const string DocumentsRoute = ClaimRoute + "/documents";

    /// <summary>The E17 route.</summary>
    public const string MessagesRoute = ClaimRoute + "/messages";

    /// <summary>The E18 route.</summary>
    public const string NotesRoute = ClaimRoute + "/notes";

    /// <summary>The E19 route.</summary>
    public const string LettersRoute = ClaimRoute + "/letters";

    /// <summary>The E20 route.</summary>
    public const string LetterRoute = LettersRoute + "/{letterId:guid}";

    /// <summary>Maps E11 and E15, E17 to E20 inside the <c>/api</c> route group (T3.02a) with policy <c>reads</c> (H54-4).</summary>
    /// <param name="api">The <c>/api</c> route group.</param>
    /// <returns>The route group.</returns>
    public static RouteGroupBuilder MapClaimReadEndpoints(this RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);

        api.MapGet(ClaimRoute[ApiRouteGroup.Prefix.Length..], GetClaimAsync)
            .RequireAuthorization(AuthorizationPolicies.Authenticated)
            .RequireRateLimiting(RateLimitPolicies.Reads);
        MapRead(api, DocumentsRoute, GetDocumentsAsync);
        MapRead(api, MessagesRoute, GetMessagesAsync);
        MapRead(api, NotesRoute, GetNotesAsync);
        MapRead(api, LettersRoute, GetLettersAsync);
        MapRead(api, LetterRoute, GetLetterAsync);
        return api;
    }

    private static void MapRead(RouteGroupBuilder api, string route, Delegate handler) =>
        api.MapGet(route[ApiRouteGroup.Prefix.Length..], handler)
            .RequireAuthorization(AuthorizationPolicies.Authenticated)
            .RequireRateLimiting(RateLimitPolicies.Reads);

    /// <summary>
    /// E11: 200 <see cref="ClaimSummaryDto"/> with <c>ETag: "{version}"</c>; 401 without a token; 404
    /// <c>CLAIM_NOT_FOUND</c> naming the number (LD-01). Both roles may read.
    /// </summary>
    /// <param name="claimNumber">The claim number from the route (any case).</param>
    /// <param name="useCase">The use case.</param>
    /// <param name="mapper">The one <c>ProblemDetails</c> mapper.</param>
    /// <param name="text">The display-text resolver.</param>
    /// <param name="defaults">The business defaults (minor units).</param>
    /// <param name="context">The request.</param>
    /// <param name="ct">The request's abort token.</param>
    /// <returns>The result.</returns>
    public static async Task<Results<Ok<ClaimSummaryDto>, ProblemHttpResult>> GetClaimAsync(
        string claimNumber,
        GetClaimSummary useCase,
        ProblemDetailsMapper mapper,
        ApiText text,
        IBusinessDefaults defaults,
        HttpContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(claimNumber);
        ArgumentNullException.ThrowIfNull(useCase);
        ArgumentNullException.ThrowIfNull(mapper);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(defaults);
        ArgumentNullException.ThrowIfNull(context);

        var result = await useCase.ExecuteAsync(ClaimNumber.Normalize(claimNumber), ct);
        if (!result.IsSuccess)
        {
            return TypedResults.Problem(mapper.ToProblem(result.Error, context));
        }

        var dto = ClaimSummaryDto.From(result.Value, defaults.Current.Currencies, text, text.RequestCulture(context));
        context.Response.Headers.ETag = "\"" + dto.Version.ToString(CultureInfo.InvariantCulture) + "\"";
        return TypedResults.Ok(dto);
    }

    /// <summary>E15: 200 <see cref="DocumentDto"/> array, newest first; 404 <c>CLAIM_NOT_FOUND</c>.</summary>
    /// <param name="claimNumber">The claim number.</param>
    /// <param name="claims">The claim read model.</param>
    /// <param name="mapper">The one <c>ProblemDetails</c> mapper.</param>
    /// <param name="context">The request.</param>
    /// <param name="ct">The request's abort token.</param>
    /// <returns>The result.</returns>
    public static Task<Results<Ok<IReadOnlyList<DocumentDto>>, ProblemHttpResult>> GetDocumentsAsync(
        string claimNumber, IClaimReadModel claims, ProblemDetailsMapper mapper, HttpContext context, CancellationToken ct) =>
        ListAsync(claimNumber, claims, mapper, context, async id => (IReadOnlyList<DocumentDto>)[.. (await claims.GetDocumentsAsync(id, ct)).Select(DocumentDto.From)], ct);

    /// <summary>E17: 200 <see cref="MessageThreadDto"/> array, threads by latest message newest first; 404 <c>CLAIM_NOT_FOUND</c>.</summary>
    /// <param name="claimNumber">The claim number.</param>
    /// <param name="claims">The claim read model.</param>
    /// <param name="mapper">The one <c>ProblemDetails</c> mapper.</param>
    /// <param name="context">The request.</param>
    /// <param name="ct">The request's abort token.</param>
    /// <returns>The result.</returns>
    public static Task<Results<Ok<IReadOnlyList<MessageThreadDto>>, ProblemHttpResult>> GetMessagesAsync(
        string claimNumber, IClaimReadModel claims, ProblemDetailsMapper mapper, HttpContext context, CancellationToken ct) =>
        ListAsync(claimNumber, claims, mapper, context, async id => (IReadOnlyList<MessageThreadDto>)[.. (await claims.GetMessageThreadsAsync(id, ct)).Select(MessageThreadDto.From)], ct);

    /// <summary>E18: 200 <see cref="FileNoteDto"/> array, newest first; 404 <c>CLAIM_NOT_FOUND</c>.</summary>
    /// <param name="claimNumber">The claim number.</param>
    /// <param name="claims">The claim read model.</param>
    /// <param name="mapper">The one <c>ProblemDetails</c> mapper.</param>
    /// <param name="context">The request.</param>
    /// <param name="ct">The request's abort token.</param>
    /// <returns>The result.</returns>
    public static Task<Results<Ok<IReadOnlyList<FileNoteDto>>, ProblemHttpResult>> GetNotesAsync(
        string claimNumber, IClaimReadModel claims, ProblemDetailsMapper mapper, HttpContext context, CancellationToken ct) =>
        ListAsync(claimNumber, claims, mapper, context, async id => (IReadOnlyList<FileNoteDto>)[.. (await claims.GetFileNotesAsync(id, ct)).Select(FileNoteDto.From)], ct);

    /// <summary>E19: 200 <see cref="LetterSummaryDto"/> array, newest first; 404 <c>CLAIM_NOT_FOUND</c>.</summary>
    /// <param name="claimNumber">The claim number.</param>
    /// <param name="claims">The claim read model.</param>
    /// <param name="mapper">The one <c>ProblemDetails</c> mapper.</param>
    /// <param name="context">The request.</param>
    /// <param name="ct">The request's abort token.</param>
    /// <returns>The result.</returns>
    public static Task<Results<Ok<IReadOnlyList<LetterSummaryDto>>, ProblemHttpResult>> GetLettersAsync(
        string claimNumber, IClaimReadModel claims, ProblemDetailsMapper mapper, HttpContext context, CancellationToken ct) =>
        ListAsync(claimNumber, claims, mapper, context, async id => (IReadOnlyList<LetterSummaryDto>)[.. (await claims.GetLettersAsync(id, ct)).Select(LetterSummaryDto.From)], ct);

    /// <summary>E20: 200 <see cref="LetterDto"/>; 404 <c>CLAIM_NOT_FOUND</c>, or <c>LETTER_NOT_FOUND</c> for a letter of another claim.</summary>
    /// <param name="claimNumber">The claim number.</param>
    /// <param name="letterId">The letter id.</param>
    /// <param name="claims">The claim read model.</param>
    /// <param name="mapper">The one <c>ProblemDetails</c> mapper.</param>
    /// <param name="context">The request.</param>
    /// <param name="ct">The request's abort token.</param>
    /// <returns>The result.</returns>
    public static async Task<Results<Ok<LetterDto>, ProblemHttpResult>> GetLetterAsync(
        string claimNumber, Guid letterId, IClaimReadModel claims, ProblemDetailsMapper mapper, HttpContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(claims);
        ArgumentNullException.ThrowIfNull(mapper);
        ArgumentNullException.ThrowIfNull(context);

        var number = ClaimNumber.Normalize(claimNumber);
        var claimId = await claims.FindClaimIdAsync(number, ct);
        if (claimId is null)
        {
            return TypedResults.Problem(mapper.ToProblem(DomainErrors.ClaimNotFound(number), context));
        }

        var letter = await claims.GetLetterAsync(claimId.Value, letterId, ct);
        return letter is null
            ? TypedResults.Problem(mapper.ToProblem(DomainErrors.LetterNotFound(), context))
            : TypedResults.Ok(LetterDto.From(letter));
    }

    private static async Task<Results<Ok<IReadOnlyList<T>>, ProblemHttpResult>> ListAsync<T>(
        string claimNumber,
        IClaimReadModel claims,
        ProblemDetailsMapper mapper,
        HttpContext context,
        Func<Guid, Task<IReadOnlyList<T>>> read,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(claims);
        ArgumentNullException.ThrowIfNull(mapper);
        ArgumentNullException.ThrowIfNull(context);

        var number = ClaimNumber.Normalize(claimNumber);
        var claimId = await claims.FindClaimIdAsync(number, ct);
        return claimId is null
            ? TypedResults.Problem(mapper.ToProblem(DomainErrors.ClaimNotFound(number), context))
            : TypedResults.Ok(await read(claimId.Value));
    }
}
