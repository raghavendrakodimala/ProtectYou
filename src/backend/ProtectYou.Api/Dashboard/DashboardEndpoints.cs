using System.Globalization;
using Microsoft.AspNetCore.Http.HttpResults;
using ProtectYou.Api.Caseload;
using ProtectYou.Api.Common;
using ProtectYou.Api.Common.Limits;
using ProtectYou.Application.Caseload;
using ProtectYou.Application.Common;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.Dashboard;

/// <summary>
/// The S1 manager dashboard (API contracts "Endpoint catalogue" E41; FR-133…FR-138): Manager only (403 <c>MANAGER_ONLY</c> for an
/// Adjuster, from the authorization handler), read only, on the <c>/api</c> group with the <c>reads</c> rate-limit policy (H54).
/// The handler checks its query string first, defaults the period to the current month, calls <see cref="IDashboardQueries"/>
/// and maps the read record with <see cref="DashboardDto.From"/>.
/// </summary>
public static class DashboardEndpoints
{
    private const string DateFormat = "yyyy-MM-dd";

    /// <summary>Maps E41 onto the <c>/api</c> route group.</summary>
    /// <param name="api">The <c>/api</c> route group.</param>
    /// <returns>The <c>/dashboard</c> group.</returns>
    public static RouteGroupBuilder MapDashboardEndpoints(this RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);

        var dashboard = api.MapGroup("/dashboard").RequireRateLimiting(RateLimitPolicies.Reads);
        dashboard.MapGet(string.Empty, GetAsync).RequireAuthorization(AuthorizationPolicies.ManagerOnly);
        return dashboard;
    }

    /// <summary>E41: 200 <see cref="DashboardDto"/>; 400 <c>VALIDATION_FAILED</c> for a bad <c>market</c>, <c>line</c>, <c>adjusterId</c>, <c>periodFrom</c> or <c>periodTo</c>.</summary>
    /// <param name="market">The <c>market</c> query value.</param>
    /// <param name="line">The <c>line</c> query value.</param>
    /// <param name="adjusterId">The <c>adjusterId</c> query value.</param>
    /// <param name="periodFrom">The <c>periodFrom</c> query value (<c>YYYY-MM-DD</c>).</param>
    /// <param name="periodTo">The <c>periodTo</c> query value (<c>YYYY-MM-DD</c>).</param>
    /// <param name="queries">The dashboard query.</param>
    /// <param name="defaults">The configured defaults (markets, currency minor units).</param>
    /// <param name="time">The clock, for the default period.</param>
    /// <param name="mapper">The one <c>ProblemDetails</c> mapper.</param>
    /// <param name="context">The request.</param>
    /// <param name="ct">The request's abort token.</param>
    /// <returns>The result.</returns>
    public static async Task<Results<Ok<DashboardDto>, ProblemHttpResult>> GetAsync(
        string? market,
        string? line,
        string? adjusterId,
        string? periodFrom,
        string? periodTo,
        IDashboardQueries queries,
        IBusinessDefaults defaults,
        TimeProvider time,
        ProblemDetailsMapper mapper,
        HttpContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(queries);
        ArgumentNullException.ThrowIfNull(defaults);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(mapper);
        ArgumentNullException.ThrowIfNull(context);

        List<FieldError> errors = [];
        var parsedMarket = CaseloadQueryParser.Market(market, defaults.Current, errors);
        var parsedLine = Line(line, errors);
        var parsedAdjuster = Adjuster(adjusterId, errors);
        var (from, to) = Period(periodFrom, periodTo, DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime), errors);
        if (errors.Count > 0)
        {
            return TypedResults.Problem(mapper.ToProblem(ApiErrors.ValidationFailed(errors), context));
        }

        var result = await queries.GetAsync(new DashboardFilter(parsedMarket, parsedLine, parsedAdjuster, from, to), ct);
        return TypedResults.Ok(DashboardDto.From(result, defaults.Current.Currencies));
    }

    /// <summary>Reads <c>adjusterId</c> as a GUID; absent or empty is no filter.</summary>
    private static Guid? Adjuster(string? raw, List<FieldError> errors)
    {
        if (string.IsNullOrEmpty(raw))
        {
            return null;
        }

        if (Guid.TryParse(raw, out var id))
        {
            return id;
        }

        errors.Add(new FieldError("adjusterId", ValidationRules.Invalid));
        return null;
    }

    /// <summary>Reads <c>line</c> as a defined <see cref="LineOfBusiness"/> name; absent or empty is no filter.</summary>
    private static LineOfBusiness? Line(string? raw, List<FieldError> errors)
    {
        if (string.IsNullOrEmpty(raw))
        {
            return null;
        }

        foreach (var name in Enum.GetNames<LineOfBusiness>())
        {
            if (string.Equals(name, raw, StringComparison.Ordinal))
            {
                return Enum.Parse<LineOfBusiness>(name);
            }
        }

        errors.Add(new FieldError("line", ValidationRules.Invalid));
        return null;
    }

    /// <summary>
    /// Reads the period (<c>YYYY-MM-DD</c>, the claim's reported date, both ends inclusive). Either end that is absent defaults
    /// to the current month's first or last day (AC-65.1); the start must not be after the end.
    /// </summary>
    private static (DateOnly From, DateOnly To) Period(string? rawFrom, string? rawTo, DateOnly today, List<FieldError> errors)
    {
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var from = Date(rawFrom, "periodFrom", monthStart, errors);
        var to = Date(rawTo, "periodTo", monthStart.AddMonths(1).AddDays(-1), errors);
        if (from > to && !errors.Any(e => e.Field is "periodFrom" or "periodTo"))
        {
            errors.Add(new FieldError("periodTo", ValidationRules.Invalid));
        }

        return (from, to);
    }

    private static DateOnly Date(string? raw, string field, DateOnly fallback, List<FieldError> errors)
    {
        if (string.IsNullOrEmpty(raw))
        {
            return fallback;
        }

        if (DateOnly.TryParseExact(raw, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return date;
        }

        errors.Add(new FieldError(field, ValidationRules.Invalid));
        return fallback;
    }
}
