using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.Common;

/// <summary>
/// Binds the <c>Idempotency-Key</c> header of a command or append (CP-2, DOM-11, DOM-58; "T3.09 blocker ruling" item 3).
/// Refusals are <see cref="ApiErrors"/> values with <see cref="ValidationRules"/> tokens, never text (H52), mapped by
/// <c>ProblemDetailsMapper</c>. The endpoint helper calls it after the framework's body binding and before
/// <see cref="IfMatchBinder"/>; the first refusal wins.
/// </summary>
public static class IdempotencyKeyBinder
{
    /// <summary>The header name, as written in the HTTP contract; also the <see cref="FieldError.Field"/> of a refusal.</summary>
    public const string HeaderName = "Idempotency-Key";

    /// <summary>The longest key accepted (CP-2).</summary>
    public const int MaxLength = 100;

    private const char FirstPrintable = ' ';
    private const char LastPrintable = '~';

    /// <summary>
    /// Checks, in this order: no header or no value → <c>IDEMPOTENCY_KEY_REQUIRED</c>; more than one value →
    /// <c>VALIDATION_FAILED</c> (<c>Invalid</c>); an empty value → <c>IDEMPOTENCY_KEY_REQUIRED</c>; longer than
    /// <see cref="MaxLength"/> → <c>VALIDATION_FAILED</c> (<c>TooLong</c>); a character outside U+0020–U+007E →
    /// <c>VALIDATION_FAILED</c> (<c>Invalid</c>). The key is used as received (no trimming beyond Kestrel's).
    /// </summary>
    /// <param name="headers">The request headers.</param>
    /// <returns>The key, or the refusal.</returns>
    public static Result<string> Bind(IHeaderDictionary headers)
    {
        ArgumentNullException.ThrowIfNull(headers);

        if (!headers.TryGetValue(HeaderName, out var values) || values.Count == 0)
        {
            return Result<string>.Failure(ApiErrors.IdempotencyKeyRequired());
        }

        if (values.Count > 1)
        {
            return Refuse(ValidationRules.Invalid);
        }

        var key = values[0];
        if (string.IsNullOrEmpty(key))
        {
            return Result<string>.Failure(ApiErrors.IdempotencyKeyRequired());
        }

        if (key.Length > MaxLength)
        {
            return Refuse(ValidationRules.TooLong);
        }

        foreach (var character in key)
        {
            if (character is < FirstPrintable or > LastPrintable)
            {
                return Refuse(ValidationRules.Invalid);
            }
        }

        return Result<string>.Success(key);
    }

    private static Result<string> Refuse(string rule) =>
        Result<string>.Failure(ApiErrors.ValidationFailed([new FieldError(HeaderName, rule)]));
}
