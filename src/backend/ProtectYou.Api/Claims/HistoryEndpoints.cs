using System.Globalization;
using Microsoft.AspNetCore.Http.HttpResults;
using ProtectYou.Api.Common;
using ProtectYou.Api.Common.Text;
using ProtectYou.Api.Common.Limits;
using ProtectYou.Application.Caseload;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.Claims;

/// <summary>
/// E12 history, E13 reserve movements and E14 payments of one claim (API contracts "Endpoint catalogue"; LLD-6 "History"
/// and "Claim ledgers"; T5.06). Mapped inside the <c>/api</c> route group (<see cref="ApiRouteGroup.Map"/>, T3.02a) with
/// the <c>reads</c> rate-limit policy and the group's default request timeout.
/// </summary>
public static class HistoryEndpoints
{
    /// <summary>The E12 route.</summary>
    public const string HistoryRoute = "/api/claims/" + RouteConstraints.ClaimNumber + "/history";

    /// <summary>The E13 route.</summary>
    public const string ReserveMovementsRoute = "/api/claims/" + RouteConstraints.ClaimNumber + "/reserve-movements";

    /// <summary>The E14 route.</summary>
    public const string PaymentsRoute = "/api/claims/" + RouteConstraints.ClaimNumber + "/payments";

    private const int DefaultLimit = 50;
    private const int MaxLimit = 50;
    private const string NewestName = "newest";
    private const string OldestName = "oldest";

    /// <summary>Maps E12 to E14.</summary>
    /// <param name="api">The <c>/api</c> route group.</param>
    /// <returns>The route group.</returns>
    public static RouteGroupBuilder MapHistoryEndpoints(this RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);

        api.MapGet(HistoryRoute[ApiRouteGroup.Prefix.Length..], GetHistoryAsync).RequireAuthorization(AuthorizationPolicies.Authenticated).RequireRateLimiting(RateLimitPolicies.Reads);
        api.MapGet(ReserveMovementsRoute[ApiRouteGroup.Prefix.Length..], GetReserveMovementsAsync).RequireAuthorization(AuthorizationPolicies.Authenticated).RequireRateLimiting(RateLimitPolicies.Reads);
        api.MapGet(PaymentsRoute[ApiRouteGroup.Prefix.Length..], GetPaymentsAsync).RequireAuthorization(AuthorizationPolicies.Authenticated).RequireRateLimiting(RateLimitPolicies.Reads);
        return api;
    }

    /// <summary>
    /// E12: 200 <see cref="HistoryPageDto"/>; 400 <c>VALIDATION_FAILED</c> for an unknown <c>order</c> (a number included),
    /// a <c>limit</c> outside 1 to 50, or a bad <c>cursor</c> (including one issued for the other order), before any query
    /// runs (SAR-4-02); 404 <c>CLAIM_NOT_FOUND</c>.
    /// </summary>
    /// <param name="claimNumber">The claim number.</param>
    /// <param name="order">The order, <c>newest</c> (default) or <c>oldest</c>.</param>
    /// <param name="cursor">The keyset cursor, or null for the first page.</param>
    /// <param name="limit">The page size, 1 to 50 (default 50).</param>
    /// <param name="claims">The claim read model (id lookup).</param>
    /// <param name="queries">The history reads.</param>
    /// <param name="mapper">The one <c>ProblemDetails</c> mapper.</param>
    /// <param name="context">The request.</param>
    /// <param name="ct">The request's abort token.</param>
    /// <returns>The result.</returns>
    public static async Task<Results<Ok<HistoryPageDto>, ProblemHttpResult>> GetHistoryAsync(
        string claimNumber,
        string? order,
        string? cursor,
        string? limit,
        IClaimReadModel claims,
        IHistoryQueries queries,
        ProblemDetailsMapper mapper,
        HttpContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(claims);
        ArgumentNullException.ThrowIfNull(queries);
        ArgumentNullException.ThrowIfNull(mapper);
        ArgumentNullException.ThrowIfNull(context);

        List<FieldError> invalid = [];
        var historyOrder = HistoryOrder.Newest;
        var orderValid = true;
        if (order is not null)
        {
            switch (order)
            {
                case NewestName:
                    break;
                case OldestName:
                    historyOrder = HistoryOrder.Oldest;
                    break;
                default:
                    orderValid = false;
                    invalid.Add(new FieldError("order", ValidationRules.Invalid));
                    break;
            }
        }

        var pageSize = DefaultLimit;
        if (limit is not null
            && (!int.TryParse(limit, NumberStyles.None, CultureInfo.InvariantCulture, out pageSize) || pageSize is < 1 or > MaxLimit))
        {
            invalid.Add(new FieldError("limit", ValidationRules.Invalid));
        }

        HistoryCursor? after = null;
        if (cursor is not null && orderValid)
        {
            if (HistoryCursor.TryParse(cursor, historyOrder, out var parsed))
            {
                after = parsed;
            }
            else
            {
                invalid.Add(new FieldError("cursor", ValidationRules.Invalid));
            }
        }

        if (invalid.Count > 0)
        {
            return TypedResults.Problem(mapper.ToProblem(ApiErrors.ValidationFailed(invalid), context));
        }

        var claimId = await ClaimIdAsync(claimNumber, claims, ct);
        return claimId is null
            ? NotFound(claimNumber, mapper, context)
            : TypedResults.Ok(HistoryPageDto.From(await queries.GetHistoryAsync(claimId.Value, historyOrder, after, pageSize, ct)));
    }

    /// <summary>E13: 200 <see cref="ReserveMovementDto"/> array, newest first; 404 <c>CLAIM_NOT_FOUND</c>.</summary>
    /// <param name="claimNumber">The claim number.</param>
    /// <param name="claims">The claim read model (id lookup).</param>
    /// <param name="queries">The history reads.</param>
    /// <param name="defaults">The business defaults (currency minor units).</param>
    /// <param name="mapper">The one <c>ProblemDetails</c> mapper.</param>
    /// <param name="context">The request.</param>
    /// <param name="ct">The request's abort token.</param>
    /// <returns>The result.</returns>
    public static async Task<Results<Ok<IReadOnlyList<ReserveMovementDto>>, ProblemHttpResult>> GetReserveMovementsAsync(
        string claimNumber,
        IClaimReadModel claims,
        IHistoryQueries queries,
        IBusinessDefaults defaults,
        ProblemDetailsMapper mapper,
        HttpContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(claims);
        ArgumentNullException.ThrowIfNull(queries);
        ArgumentNullException.ThrowIfNull(defaults);
        ArgumentNullException.ThrowIfNull(mapper);
        ArgumentNullException.ThrowIfNull(context);

        var claimId = await ClaimIdAsync(claimNumber, claims, ct);
        if (claimId is null)
        {
            return NotFound(claimNumber, mapper, context);
        }

        var currencies = defaults.Current.Currencies;
        var records = await queries.GetReserveMovementsAsync(claimId.Value, ct);
        return TypedResults.Ok<IReadOnlyList<ReserveMovementDto>>([.. records.Select(r => ReserveMovementDto.From(r, currencies))]);
    }

    /// <summary>E14: 200 <see cref="PaymentDetailDto"/> array, <c>payment_number</c> descending; 404 <c>CLAIM_NOT_FOUND</c>.</summary>
    /// <param name="claimNumber">The claim number.</param>
    /// <param name="claims">The claim read model (id lookup).</param>
    /// <param name="queries">The history reads.</param>
    /// <param name="defaults">The business defaults (currency minor units).</param>
    /// <param name="mapper">The one <c>ProblemDetails</c> mapper.</param>
    /// <param name="text">The display-text resolver.</param>
    /// <param name="context">The request.</param>
    /// <param name="ct">The request's abort token.</param>
    /// <returns>The result.</returns>
    public static async Task<Results<Ok<IReadOnlyList<PaymentDetailDto>>, ProblemHttpResult>> GetPaymentsAsync(
        string claimNumber,
        IClaimReadModel claims,
        IHistoryQueries queries,
        IBusinessDefaults defaults,
        ProblemDetailsMapper mapper,
        ApiText text,
        HttpContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(claims);
        ArgumentNullException.ThrowIfNull(queries);
        ArgumentNullException.ThrowIfNull(defaults);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(mapper);
        ArgumentNullException.ThrowIfNull(context);

        var claimId = await ClaimIdAsync(claimNumber, claims, ct);
        if (claimId is null)
        {
            return NotFound(claimNumber, mapper, context);
        }

        var currencies = defaults.Current.Currencies;
        var records = await queries.GetPaymentDetailsAsync(claimId.Value, ct);
        return TypedResults.Ok<IReadOnlyList<PaymentDetailDto>>([.. records.Select(r => PaymentDetailDto.From(r, currencies, text, text.RequestCulture(context)))]);
    }

    private static Task<Guid?> ClaimIdAsync(string claimNumber, IClaimReadModel claims, CancellationToken ct) =>
        claims.FindClaimIdAsync(ClaimNumber.Normalize(claimNumber), ct);

    private static ProblemHttpResult NotFound(string claimNumber, ProblemDetailsMapper mapper, HttpContext context) =>
        TypedResults.Problem(mapper.ToProblem(DomainErrors.ClaimNotFound(ClaimNumber.Normalize(claimNumber)), context));
}
