using System.Globalization;
using ProtectYou.Api.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.Caseload;

/// <summary>
/// The query-string checks of the caseload lists (API conventions "Enums on input", HLD-6.13, QU-03): a defined enum name
/// only (a number or an unknown name is <c>Invalid</c>), a configured market, <c>page</c> 1 or more, <c>pageSize</c> 1 to 50.
/// Every failing parameter is reported in one 400 <c>VALIDATION_FAILED</c>; nothing is echoed.
/// </summary>
internal static class CaseloadQueryParser
{
    /// <summary>The page size ceiling (HLD-6.13).</summary>
    internal const int MaxPageSize = 50;

    /// <summary>The default page size.</summary>
    internal const int DefaultPageSize = 50;

    /// <summary>Reads <c>status</c> as a defined <see cref="ClaimStatus"/> name; absent or empty is no filter.</summary>
    /// <param name="raw">The raw value.</param>
    /// <param name="errors">Receives the failure.</param>
    /// <returns>The status, or null.</returns>
    internal static ClaimStatus? Status(string? raw, List<FieldError> errors)
    {
        if (string.IsNullOrEmpty(raw))
        {
            return null;
        }

        foreach (var name in Enum.GetNames<ClaimStatus>())
        {
            if (string.Equals(name, raw, StringComparison.Ordinal))
            {
                return Enum.Parse<ClaimStatus>(name);
            }
        }

        errors.Add(new FieldError("status", ValidationRules.Invalid));
        return null;
    }

    /// <summary>Reads <c>market</c> as one of the configured markets; absent or empty is no filter.</summary>
    /// <param name="raw">The raw value.</param>
    /// <param name="defaults">The configured defaults.</param>
    /// <param name="errors">Receives the failure.</param>
    /// <returns>The market, or null.</returns>
    internal static MarketCode? Market(string? raw, BusinessDefaultsSnapshot defaults, List<FieldError> errors)
    {
        if (string.IsNullOrEmpty(raw))
        {
            return null;
        }

        var market = defaults.Markets.Keys.FirstOrDefault(k => string.Equals(k.Value, raw, StringComparison.Ordinal));
        if (market is null)
        {
            errors.Add(new FieldError("market", ValidationRules.Invalid));
        }

        return market;
    }

    /// <summary>Reads <c>assigneeId</c> as a GUID; absent or empty is no filter.</summary>
    /// <param name="raw">The raw value.</param>
    /// <param name="errors">Receives the failure.</param>
    /// <returns>The id, or null.</returns>
    internal static Guid? Assignee(string? raw, List<FieldError> errors)
    {
        if (string.IsNullOrEmpty(raw))
        {
            return null;
        }

        if (Guid.TryParse(raw, out var id))
        {
            return id;
        }

        errors.Add(new FieldError("assigneeId", ValidationRules.Invalid));
        return null;
    }

    /// <summary>Reads <c>page</c> and <c>pageSize</c> (defaults 1 and 50).</summary>
    /// <param name="rawPage">The raw page.</param>
    /// <param name="rawPageSize">The raw page size.</param>
    /// <param name="errors">Receives the failures.</param>
    /// <returns>The validated page and size (defaults where a value failed, never used then).</returns>
    internal static (int Page, int PageSize) Paging(string? rawPage, string? rawPageSize, List<FieldError> errors)
    {
        var page = Number(rawPage, "page", 1, int.MaxValue, 1, errors);
        var pageSize = Number(rawPageSize, "pageSize", 1, MaxPageSize, DefaultPageSize, errors);
        return (page, pageSize);
    }

    private static int Number(string? raw, string field, int min, int max, int fallback, List<FieldError> errors)
    {
        if (string.IsNullOrEmpty(raw))
        {
            return fallback;
        }

        if (int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value >= min && value <= max)
        {
            return value;
        }

        errors.Add(new FieldError(field, ValidationRules.Invalid));
        return fallback;
    }
}
