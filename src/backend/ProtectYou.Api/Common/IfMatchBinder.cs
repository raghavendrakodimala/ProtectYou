using System.Globalization;
using Microsoft.Net.Http.Headers;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.Common;

/// <summary>
/// Binds the <c>If-Match</c> header of a versioned command to the expected claim version (CP-2, CP-5, DOM-49; "T3.09
/// blocker ruling" item 3). Refusals are <see cref="ApiErrors"/> values with <see cref="ValidationRules"/> tokens, never
/// text (H52). Called after <see cref="IdempotencyKeyBinder"/>, for versioned commands only; the first refusal wins.
/// </summary>
public static class IfMatchBinder
{
    /// <summary>The header name, as written in the HTTP contract; also the <see cref="FieldError.Field"/> of a refusal.</summary>
    public const string HeaderName = "If-Match";

    /// <summary>The most digits a version may have (<see cref="int.MaxValue"/> has ten).</summary>
    private const int MaxDigits = 10;

    private const char Quote = '"';

    /// <summary>
    /// No header, no value or a single empty value → 428 <c>IF_MATCH_REQUIRED</c>. More than one value, or a value that is
    /// not exactly a quote, 1–10 ASCII digits and a quote, or digits that do not fit an <see cref="int"/> →
    /// <c>VALIDATION_FAILED</c> (<c>If-Match</c>, <c>Invalid</c>): unquoted, weak (<c>W/</c>), <c>*</c>, a sign, inner white
    /// space, a list and overflow are all refused. Leading zeros are accepted.
    /// </summary>
    /// <param name="headers">The request headers.</param>
    /// <returns>The expected version, or the refusal.</returns>
    public static Result<int> Bind(IHeaderDictionary headers)
    {
        ArgumentNullException.ThrowIfNull(headers);

        if (!headers.TryGetValue(HeaderNames.IfMatch, out var values)
            || values.Count == 0
            || (values.Count == 1 && string.IsNullOrEmpty(values[0])))
        {
            return Result<int>.Failure(ApiErrors.IfMatchRequired());
        }

        if (values.Count > 1)
        {
            return Refuse();
        }

        var value = values[0]!;
        if (value.Length < 3 || value.Length > MaxDigits + 2 || value[0] != Quote || value[^1] != Quote)
        {
            return Refuse();
        }

        var digits = value.AsSpan(1, value.Length - 2);
        foreach (var character in digits)
        {
            if (!char.IsAsciiDigit(character))
            {
                return Refuse();
            }
        }

        return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var version)
            ? Result<int>.Success(version)
            : Refuse();
    }

    private static Result<int> Refuse() =>
        Result<int>.Failure(ApiErrors.ValidationFailed([new FieldError(HeaderName, ValidationRules.Invalid)]));
}
