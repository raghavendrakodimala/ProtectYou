using System.Collections;
using System.Collections.Frozen;
using System.Diagnostics;
using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using ProtectYou.Api.Common.Text;
using ProtectYou.Application.Common;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.Common;

/// <summary>
/// Turns a <see cref="DomainError"/> into RFC 9457 <see cref="ProblemDetails"/> (LLD-2.7 HTTP column; LLD-2.11
/// "<c>ProblemDetailsMapper</c> and validation"; HLD-6.2; ADR-0009; H52). One path for every producer: domain refusals,
/// pipeline outcomes, the authorization result handler (its <c>Challenged</c> branch writes every 401), the E02 race path, the <c>/api</c> fallback,
/// <see cref="ValidationProblemRewriter"/> and <see cref="GlobalExceptionHandler"/>.
/// </summary>
/// <remarks>
/// <para>
/// Every body carries <c>type</c> (<c>https://protectyou.local/problems/{kebab-code}</c>), <c>title</c> and
/// <c>detail</c> (from <see cref="ApiText"/> in the request's UI culture, never a literal), <c>status</c> (from the one
/// code→status table, <see cref="StatusCodes"/>), <c>code</c> and <c>traceId</c> (the W3C trace id, LLD-H54 H54-5).
/// Extension members come from <see cref="DomainError.Details"/>: an enumeration value becomes its name, a set of
/// enumeration values a string array, <see cref="Money"/> the wire money shape (<c>amount</c> with the currency's minor
/// units, <c>currency</c>), <see cref="Actor"/> the wire user reference (<c>id</c>, <c>displayName</c>); other values
/// pass through. <c>VALIDATION_FAILED</c> becomes <see cref="HttpValidationProblemDetails"/>, whose <c>errors</c> map each
/// field to its messages, read through <see cref="ApiText.FieldMessage"/> (never the submitted value, SEC-11).
/// </para>
/// <para>
/// Stretch codes (<c>NOT_PERMITTED_TO_APPROVE</c>, <c>APPROVAL_REQUIRED</c>, <c>PAYMENT_NOT_AWAITING_APPROVAL</c>,
/// <c>REJECT_REASON_REQUIRED</c>) are added to the table by their stretch tasks (LD-18). A code that is not in the table
/// is a programming defect and throws.
/// </para>
/// </remarks>
/// <param name="text">The resolver of titles, details and field messages.</param>
/// <param name="defaults">The business defaults (currency minor units for money extension members).</param>
public sealed class ProblemDetailsMapper(ApiText text, IBusinessDefaults defaults)
{
    /// <summary>The prefix of every <c>type</c> URI (HLD-6.2).</summary>
    public const string TypePrefix = "https://protectyou.local/problems/";

    private static readonly System.Collections.Generic.HashSet<string> ReservedMembers =
        new(StringComparer.Ordinal) { "type", "title", "status", "detail", "instance" };

    /// <summary>The <c>ProblemDetails</c> extension member holding the code.</summary>
    public const string CodeMember = "code";

    /// <summary>The <c>ProblemDetails</c> extension member holding the trace id.</summary>
    public const string TraceIdMember = "traceId";

    /// <summary>
    /// The code→status table of LLD-2.7 for the MVP codes (and <c>MANAGER_ONLY</c>, which <see cref="ApiErrors"/>
    /// already produces), frozen once (H54-2). <c>RETRY_INDEMNITY_NOT_APPROVED</c> is display text, never a response.
    /// </summary>
    public static IReadOnlyDictionary<string, int> StatusCodes { get; } = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        [ApiErrors.ValidationFailedCode] = 400,
        [ApiErrors.IdempotencyKeyRequiredCode] = 400,
        [ApiErrors.UnauthenticatedCode] = 401,
        ["SIGN_IN_FAILED"] = 401,
        ["ROLE_NOT_PERMITTED"] = 403,
        [ApiErrors.ManagerOnlyCode] = 403,
        ["NOT_ASSIGNEE"] = 403,
        ["NOT_PERMITTED_TO_APPROVE"] = 403,
        [ApiErrors.RouteNotFoundCode] = 404,
        [ApiErrors.ClaimNotFoundCode] = 404,
        ["PAYMENT_NOT_FOUND"] = 404,
        ["DOCUMENT_NOT_FOUND"] = 404,
        ["LETTER_NOT_FOUND"] = 404,
        ["INVALID_TRANSITION"] = 409,
        ["CLAIM_CLOSED"] = 409,
        ["PAYMENT_PENDING"] = 409,
        ["INDEMNITY_BEFORE_APPROVAL"] = 409,
        ["TAKE_OVER_NOT_ALLOWED"] = 409,
        ["APPROVAL_REQUIRED"] = 409,
        ["PAYMENT_NOT_AWAITING_APPROVAL"] = 409,
        ["PAYMENT_INVALID_TRANSITION"] = 409,
        ["STALE_VERSION"] = 412,
        ["DOCUMENT_TOO_LARGE"] = 413,
        [ApiErrors.RequestTooLargeCode] = 413,
        ["DOCUMENT_TYPE_NOT_ALLOWED"] = 415,
        ["COVERAGE_OVERRIDE_REQUIRED"] = 422,
        ["INDEMNITY_OUTSTANDING_REQUIRED"] = 422,
        ["PAYMENT_EXCEEDS_OUTSTANDING"] = 422,
        ["PAYMENT_AMOUNT_NOT_POSITIVE"] = 422,
        ["PAYMENT_WITHIN_EXCESS"] = 422,
        ["PAYEE_NOT_ALLOWED"] = 422,
        ["AMOUNT_INVALID"] = 422,
        ["RESERVE_BELOW_FLOOR"] = 422,
        ["OUTSIDE_POLICY_PERIOD_NOT_ALLOWED"] = 422,
        ["DECLINE_REASON_NOT_ALLOWED_IN_MARKET"] = 422,
        ["DECLINE_DETAILS_REQUIRED"] = 422,
        ["OUTCOME_MISMATCH"] = 422,
        ["DUPLICATE_ORIGINAL_INVALID"] = 422,
        ["REASON_LENGTH_INVALID"] = 422,
        ["FOLLOW_UP_DATE_IN_PAST"] = 422,
        ["TEXT_LENGTH_INVALID"] = 422,
        ["RECIPIENT_NOT_ALLOWED"] = 422,
        ["MESSAGE_DOCUMENT_LIMIT_EXCEEDED"] = 422,
        ["RETRY_TARGET_INVALID"] = 422,
        ["CLAIM_NUMBER_CONFIRMATION_REQUIRED"] = 422,
        ["REJECT_REASON_REQUIRED"] = 422,
        [ApiErrors.IdempotencyKeyReusedCode] = 422,
        [ApiErrors.IfMatchRequiredCode] = 428,
        [ApiErrors.RateLimitedCode] = 429,
        [ApiErrors.InternalErrorCode] = 500,
        [ApiErrors.RequestTimeoutCode] = 504,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>The <c>type</c> URI of a code: <c>https://protectyou.local/problems/{kebab-code}</c>.</summary>
    /// <param name="code">The <c>UPPER_SNAKE</c> code.</param>
    /// <returns>The URI, for example <c>https://protectyou.local/problems/claim-not-found</c>.</returns>
    public static string TypeFor(string code)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);

        return TypePrefix + code.ToLowerInvariant().Replace('_', '-');
    }

    /// <summary>The HTTP status of a code (LLD-2.7).</summary>
    /// <param name="code">The <c>UPPER_SNAKE</c> code.</param>
    /// <returns>The status.</returns>
    /// <exception cref="InvalidOperationException">The code is not in the table (a programming defect).</exception>
    public static int StatusFor(string code)
    {
        ArgumentNullException.ThrowIfNull(code);

        return StatusCodes.TryGetValue(code, out var status)
            ? status
            : throw new InvalidOperationException($"Error code '{code}' has no HTTP status in ProblemDetailsMapper.");
    }

    /// <summary>
    /// The <c>traceId</c> of a request (LLD-H54 H54-5): the W3C trace id of <see cref="Activity.Current"/> as 32 hex
    /// characters, the same value as the <c>TraceId</c> scope of every log line of the request; the request's
    /// <see cref="HttpContext.TraceIdentifier"/> only when no activity exists.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>The trace id.</returns>
    public static string TraceId(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return Activity.Current is { } activity && activity.TraceId != default
            ? activity.TraceId.ToHexString()
            : context.TraceIdentifier;
    }

    /// <summary>Maps an error to its <c>ProblemDetails</c> in the request's UI culture (LLD-2.11, SQ-13).</summary>
    /// <param name="error">The error (Domain or Api producer).</param>
    /// <param name="context">The request (culture and trace id).</param>
    /// <returns>The problem; a <see cref="HttpValidationProblemDetails"/> for <c>VALIDATION_FAILED</c>.</returns>
    public ProblemDetails ToProblem(DomainError error, HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(error);
        ArgumentNullException.ThrowIfNull(context);

        var status = StatusFor(error.Code);
        var culture = text.RequestCulture(context);
        var (title, detail) = text.Problem(error, culture);

        var problem = error.Code == ApiErrors.ValidationFailedCode
            ? new HttpValidationProblemDetails(FieldMessages(error, culture))
            : new ProblemDetails();

        problem.Type = TypeFor(error.Code);
        problem.Title = title;
        problem.Status = status;
        problem.Detail = detail;

        foreach (var (name, value) in error.Details)
        {
            // A detail named like an RFC 9457 member (INVALID_TRANSITION's claim `status`) would duplicate that member
            // in the JSON; the claim status is already in `detail`, so such a detail is not written as an extension.
            if (ReservedMembers.Contains(name))
            {
                continue;
            }

            if (name != ApiErrors.ErrorsDetail || problem is not HttpValidationProblemDetails)
            {
                problem.Extensions[name] = ExtensionValue(value);
            }
        }

        problem.Extensions[CodeMember] = error.Code;
        problem.Extensions[TraceIdMember] = TraceId(context);
        return problem;
    }

    private Dictionary<string, string[]> FieldMessages(DomainError error, CultureInfo culture)
    {
        var fields = error.Details.TryGetValue(ApiErrors.ErrorsDetail, out var value) && value is IEnumerable<FieldError> list
            ? list
            : [];

        return fields
            .GroupBy(f => f.Field, StringComparer.Ordinal)
            .ToDictionary(
                g => g.Key,
                g => g.Select(f => text.FieldMessage(f.Field, f.Rule, culture)).Distinct(StringComparer.Ordinal).ToArray(),
                StringComparer.Ordinal);
    }

    private object? ExtensionValue(object value) => value switch
    {
        Enum member => member.ToString(),
        Money money => new MoneyValue(
            money.Amount.ToString("F" + defaults.Current.Currencies.MinorUnits(money.Currency), CultureInfo.InvariantCulture),
            money.Currency.Code),
        Actor actor => new UserRefValue(actor.UserId, actor.DisplayName),
        IEnumerable members when members is not string && IsEnumSequence(members) =>
            members.Cast<Enum>().Select(m => m.ToString()).ToArray(),
        _ => value,
    };

    private static bool IsEnumSequence(IEnumerable values) =>
        values.GetType().GetInterfaces().Any(i =>
            i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>) && i.GetGenericArguments()[0].IsEnum);

    /// <summary>The wire money shape of an extension member (<c>MoneyDto</c> fields; HLD-6.7).</summary>
    private sealed record MoneyValue(string Amount, string Currency);

    /// <summary>The wire user reference of an extension member (<c>UserRefDto</c> fields).</summary>
    private sealed record UserRefValue(Guid Id, string DisplayName);
}
