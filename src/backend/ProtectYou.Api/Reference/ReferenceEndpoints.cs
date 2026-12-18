using System.Globalization;
using Microsoft.AspNetCore.Http.HttpResults;
using ProtectYou.Api.Common;
using ProtectYou.Api.Common.Limits;
using ProtectYou.Application.Reference;

namespace ProtectYou.Api.Reference;

/// <summary>
/// E03 to E05 (design.md "Endpoints", LLD-10 "T3.07"): <c>GET /api/reference</c>,
/// <c>GET /api/reference/repairers?market=</c> and <c>GET /api/reference/vendors?market=</c>. Labels come back in
/// the request's UI culture (set by request localization). A missing or unconfigured <c>market</c> is a 400
/// <c>VALIDATION_FAILED</c>. Authentication is required (policy <c>Authenticated</c>), rate limit policy <c>reads</c>; the <c>/api</c> route group adds the timeout and the 429 and 504 responses.
/// </summary>
public static class ReferenceEndpoints
{
    /// <summary>The query parameter of E04 and E05, also the field named in a 400.</summary>
    public const string MarketField = "market";

    /// <summary>Maps the three endpoints onto the <c>/api</c> group.</summary>
    /// <param name="api">The <c>/api</c> route group.</param>
    /// <returns>The <c>/reference</c> group.</returns>
    public static RouteGroupBuilder MapReferenceEndpoints(this RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);

        var reference = api.MapGroup("/reference")
            .RequireAuthorization(AuthorizationPolicies.Authenticated)
            .RequireRateLimiting(RateLimitPolicies.Reads);
        reference.MapGet(string.Empty, GetReference);
        reference.MapGet("/repairers", GetRepairers);
        reference.MapGet("/vendors", GetVendors);
        return reference;
    }

    private static async Task<Ok<ReferenceDataDto>> GetReference(GetReferenceData query, CancellationToken ct)
    {
        var data = await query.GetAsync(CultureInfo.CurrentUICulture, ct);
        return TypedResults.Ok(ReferenceDataDto.From(data));
    }

    private static async Task<Results<Ok<RepairerDto[]>, ProblemHttpResult>> GetRepairers(
        string? market, GetReferenceData query, ProblemDetailsMapper mapper, HttpContext context, CancellationToken ct)
    {
        if (CheckMarket(market, query) is { } rule)
        {
            return MarketProblem(rule, mapper, context);
        }

        var rows = await query.RepairersAsync(market!, ct);
        return TypedResults.Ok(rows.Select(RepairerDto.From).ToArray());
    }

    private static async Task<Results<Ok<VendorDto[]>, ProblemHttpResult>> GetVendors(
        string? market, GetReferenceData query, ProblemDetailsMapper mapper, HttpContext context, CancellationToken ct)
    {
        if (CheckMarket(market, query) is { } rule)
        {
            return MarketProblem(rule, mapper, context);
        }

        var rows = await query.VendorsAsync(market!, ct);
        return TypedResults.Ok(rows.Select(VendorDto.From).ToArray());
    }

    private static string? CheckMarket(string? market, GetReferenceData query) =>
        string.IsNullOrWhiteSpace(market)
            ? ValidationRules.Required
            : query.IsConfiguredMarket(market) ? null : ValidationRules.Invalid;

    private static ProblemHttpResult MarketProblem(string rule, ProblemDetailsMapper mapper, HttpContext context) =>
        TypedResults.Problem(mapper.ToProblem(ApiErrors.ValidationFailed([new FieldError(MarketField, rule)]), context));
}
