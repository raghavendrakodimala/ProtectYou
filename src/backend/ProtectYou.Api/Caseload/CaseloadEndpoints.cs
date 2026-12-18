using Microsoft.AspNetCore.Http.HttpResults;
using ProtectYou.Api.Common;
using ProtectYou.Api.Common.Limits;
using ProtectYou.Application.Caseload;
using ProtectYou.Application.Common;

namespace ProtectYou.Api.Caseload;

/// <summary>
/// The caseload lists (API contracts "Endpoint catalogue" E06 to E10; FR-08…FR-17): "My open claims" (E06) and
/// "Unassigned" (E07), Adjuster only (403 <c>ROLE_NOT_PERMITTED</c> for a Manager, from the authorization handler); E08 to E10
/// are open to both roles. Each handler checks its query string first, calls <see cref="ICaseloadQueries"/> and maps
/// the read page with the DTOs' <c>From(...)</c>.
/// </summary>
public static class CaseloadEndpoints
{
    private const string MineSegment = "/mine";
    private const string UnassignedSegment = "/unassigned";
    private const string OpenSegment = "/open";
    private const string OpenSummarySegment = "/open/summary";
    private const string ClosedSegment = "/closed";

    /// <summary>Maps E06 to E10 onto the <c>/api</c> route group with the <c>reads</c> rate-limit policy (H54).</summary>
    /// <param name="api">The <c>/api</c> route group.</param>
    /// <returns>The <c>/caseload</c> group.</returns>
    public static RouteGroupBuilder MapCaseloadEndpoints(this RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);

        var caseload = api.MapGroup("/caseload").RequireRateLimiting(RateLimitPolicies.Reads);
        caseload.MapGet(MineSegment, GetMineAsync).RequireAuthorization(AuthorizationPolicies.AdjusterOnly);
        caseload.MapGet(UnassignedSegment, GetUnassignedAsync).RequireAuthorization(AuthorizationPolicies.AdjusterOnly);
        caseload.MapGet(OpenSegment, GetOpenAsync).RequireAuthorization(AuthorizationPolicies.Authenticated);
        caseload.MapGet(OpenSummarySegment, GetOpenSummaryAsync).RequireAuthorization(AuthorizationPolicies.Authenticated);
        caseload.MapGet(ClosedSegment, GetClosedAsync).RequireAuthorization(AuthorizationPolicies.Authenticated);
        return caseload;
    }

    /// <summary>E06: 200 <c>PageDto&lt;CaseloadRowDto&gt;</c>; 400 <c>VALIDATION_FAILED</c> for a bad <c>status</c>, <c>market</c>, <c>page</c> or <c>pageSize</c>.</summary>
    /// <param name="status">The <c>status</c> query value.</param>
    /// <param name="market">The <c>market</c> query value.</param>
    /// <param name="page">The <c>page</c> query value.</param>
    /// <param name="pageSize">The <c>pageSize</c> query value.</param>
    /// <param name="actor">The signed-in adjuster.</param>
    /// <param name="queries">The list queries.</param>
    /// <param name="defaults">The configured defaults (markets, currency minor units).</param>
    /// <param name="mapper">The one <c>ProblemDetails</c> mapper.</param>
    /// <param name="context">The request.</param>
    /// <param name="ct">The request's abort token.</param>
    /// <returns>The result.</returns>
    public static async Task<Results<Ok<PageDto<CaseloadRowDto>>, ProblemHttpResult>> GetMineAsync(
        string? status,
        string? market,
        string? page,
        string? pageSize,
        ICurrentActor actor,
        ICaseloadQueries queries,
        IBusinessDefaults defaults,
        ProblemDetailsMapper mapper,
        HttpContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(queries);
        ArgumentNullException.ThrowIfNull(defaults);
        ArgumentNullException.ThrowIfNull(mapper);
        ArgumentNullException.ThrowIfNull(context);

        List<FieldError> errors = [];
        var parsedStatus = CaseloadQueryParser.Status(status, errors);
        var parsedMarket = CaseloadQueryParser.Market(market, defaults.Current, errors);
        var (pageNumber, size) = CaseloadQueryParser.Paging(page, pageSize, errors);
        if (errors.Count > 0)
        {
            return TypedResults.Problem(mapper.ToProblem(ApiErrors.ValidationFailed(errors), context));
        }

        var result = await queries.GetMineAsync(
            actor.Actor.UserId,
            new CaseloadFilter(parsedStatus, parsedMarket, pageNumber, size),
            ct);
        var currencies = defaults.Current.Currencies;
        return TypedResults.Ok(PageDto<CaseloadRowDto>.From(result, row => CaseloadRowDto.From(row, currencies), currencies));
    }

    /// <summary>E07: 200 <c>PageDto&lt;CaseloadRowDto&gt;</c>; 400 <c>VALIDATION_FAILED</c> for a bad <c>market</c>, <c>page</c> or <c>pageSize</c>.</summary>
    /// <param name="market">The <c>market</c> query value.</param>
    /// <param name="page">The <c>page</c> query value.</param>
    /// <param name="pageSize">The <c>pageSize</c> query value.</param>
    /// <param name="queries">The list queries.</param>
    /// <param name="defaults">The configured defaults (markets, currency minor units).</param>
    /// <param name="mapper">The one <c>ProblemDetails</c> mapper.</param>
    /// <param name="context">The request.</param>
    /// <param name="ct">The request's abort token.</param>
    /// <returns>The result.</returns>
    public static async Task<Results<Ok<PageDto<CaseloadRowDto>>, ProblemHttpResult>> GetUnassignedAsync(
        string? market,
        string? page,
        string? pageSize,
        ICaseloadQueries queries,
        IBusinessDefaults defaults,
        ProblemDetailsMapper mapper,
        HttpContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(queries);
        ArgumentNullException.ThrowIfNull(defaults);
        ArgumentNullException.ThrowIfNull(mapper);
        ArgumentNullException.ThrowIfNull(context);

        List<FieldError> errors = [];
        var parsedMarket = CaseloadQueryParser.Market(market, defaults.Current, errors);
        var (pageNumber, size) = CaseloadQueryParser.Paging(page, pageSize, errors);
        if (errors.Count > 0)
        {
            return TypedResults.Problem(mapper.ToProblem(ApiErrors.ValidationFailed(errors), context));
        }

        var result = await queries.GetUnassignedAsync(new UnassignedFilter(parsedMarket, pageNumber, size), ct);
        var currencies = defaults.Current.Currencies;
        return TypedResults.Ok(PageDto<CaseloadRowDto>.From(result, row => CaseloadRowDto.From(row, currencies), currencies));
    }

    /// <summary>E08: 200 <c>PageDto&lt;OpenClaimRowDto&gt;</c> for either role; 400 <c>VALIDATION_FAILED</c> for a bad <c>status</c>, <c>market</c>, <c>assigneeId</c>, <c>page</c> or <c>pageSize</c>.</summary>
    /// <param name="status">The <c>status</c> query value.</param>
    /// <param name="market">The <c>market</c> query value.</param>
    /// <param name="assigneeId">The <c>assigneeId</c> query value.</param>
    /// <param name="page">The <c>page</c> query value.</param>
    /// <param name="pageSize">The <c>pageSize</c> query value.</param>
    /// <param name="queries">The list queries.</param>
    /// <param name="defaults">The configured defaults (markets, currency minor units).</param>
    /// <param name="mapper">The one <c>ProblemDetails</c> mapper.</param>
    /// <param name="context">The request.</param>
    /// <param name="ct">The request's abort token.</param>
    /// <returns>The result.</returns>
    public static async Task<Results<Ok<PageDto<OpenClaimRowDto>>, ProblemHttpResult>> GetOpenAsync(
        string? status,
        string? market,
        string? assigneeId,
        string? page,
        string? pageSize,
        ICaseloadQueries queries,
        IBusinessDefaults defaults,
        ProblemDetailsMapper mapper,
        HttpContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(queries);
        ArgumentNullException.ThrowIfNull(defaults);
        ArgumentNullException.ThrowIfNull(mapper);
        ArgumentNullException.ThrowIfNull(context);

        List<FieldError> errors = [];
        var parsedStatus = CaseloadQueryParser.Status(status, errors);
        var parsedMarket = CaseloadQueryParser.Market(market, defaults.Current, errors);
        var parsedAssignee = CaseloadQueryParser.Assignee(assigneeId, errors);
        var (pageNumber, size) = CaseloadQueryParser.Paging(page, pageSize, errors);
        if (errors.Count > 0)
        {
            return TypedResults.Problem(mapper.ToProblem(ApiErrors.ValidationFailed(errors), context));
        }

        var result = await queries.GetOpenAsync(
            new OpenClaimsFilter(parsedStatus, parsedMarket, parsedAssignee, pageNumber, size),
            ct);
        var currencies = defaults.Current.Currencies;
        return TypedResults.Ok(PageDto<OpenClaimRowDto>.From(result, row => OpenClaimRowDto.From(row, currencies), currencies));
    }

    /// <summary>E09: 200 <see cref="OpenSummaryDto"/> for either role; 400 <c>VALIDATION_FAILED</c> for a bad <c>status</c>, <c>market</c> or <c>assigneeId</c>.</summary>
    /// <param name="status">The <c>status</c> query value.</param>
    /// <param name="market">The <c>market</c> query value.</param>
    /// <param name="assigneeId">The <c>assigneeId</c> query value.</param>
    /// <param name="queries">The list queries.</param>
    /// <param name="defaults">The configured defaults (markets, currency minor units).</param>
    /// <param name="mapper">The one <c>ProblemDetails</c> mapper.</param>
    /// <param name="context">The request.</param>
    /// <param name="ct">The request's abort token.</param>
    /// <returns>The result.</returns>
    public static async Task<Results<Ok<OpenSummaryDto>, ProblemHttpResult>> GetOpenSummaryAsync(
        string? status,
        string? market,
        string? assigneeId,
        ICaseloadQueries queries,
        IBusinessDefaults defaults,
        ProblemDetailsMapper mapper,
        HttpContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(queries);
        ArgumentNullException.ThrowIfNull(defaults);
        ArgumentNullException.ThrowIfNull(mapper);
        ArgumentNullException.ThrowIfNull(context);

        List<FieldError> errors = [];
        var parsedStatus = CaseloadQueryParser.Status(status, errors);
        var parsedMarket = CaseloadQueryParser.Market(market, defaults.Current, errors);
        var parsedAssignee = CaseloadQueryParser.Assignee(assigneeId, errors);
        if (errors.Count > 0)
        {
            return TypedResults.Problem(mapper.ToProblem(ApiErrors.ValidationFailed(errors), context));
        }

        var result = await queries.GetOpenSummaryAsync(new OpenSummaryFilter(parsedStatus, parsedMarket, parsedAssignee), ct);
        return TypedResults.Ok(OpenSummaryDto.From(result, defaults.Current.Currencies));
    }

    /// <summary>E10: 200 <c>PageDto&lt;ClosedClaimRowDto&gt;</c> (no totals) for either role; 400 <c>VALIDATION_FAILED</c> for a bad <c>market</c>, <c>page</c> or <c>pageSize</c>.</summary>
    /// <param name="market">The <c>market</c> query value.</param>
    /// <param name="page">The <c>page</c> query value.</param>
    /// <param name="pageSize">The <c>pageSize</c> query value.</param>
    /// <param name="queries">The list queries.</param>
    /// <param name="defaults">The configured defaults (markets, currency minor units).</param>
    /// <param name="mapper">The one <c>ProblemDetails</c> mapper.</param>
    /// <param name="context">The request.</param>
    /// <param name="ct">The request's abort token.</param>
    /// <returns>The result.</returns>
    public static async Task<Results<Ok<PageDto<ClosedClaimRowDto>>, ProblemHttpResult>> GetClosedAsync(
        string? market,
        string? page,
        string? pageSize,
        ICaseloadQueries queries,
        IBusinessDefaults defaults,
        ProblemDetailsMapper mapper,
        HttpContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(queries);
        ArgumentNullException.ThrowIfNull(defaults);
        ArgumentNullException.ThrowIfNull(mapper);
        ArgumentNullException.ThrowIfNull(context);

        List<FieldError> errors = [];
        var parsedMarket = CaseloadQueryParser.Market(market, defaults.Current, errors);
        var (pageNumber, size) = CaseloadQueryParser.Paging(page, pageSize, errors);
        if (errors.Count > 0)
        {
            return TypedResults.Problem(mapper.ToProblem(ApiErrors.ValidationFailed(errors), context));
        }

        var result = await queries.GetClosedAsync(new ClosedClaimsFilter(parsedMarket, pageNumber, size), ct);
        var currencies = defaults.Current.Currencies;
        return TypedResults.Ok(PageDto<ClosedClaimRowDto>.From(result, row => ClosedClaimRowDto.From(row, currencies), currencies));
    }
}
