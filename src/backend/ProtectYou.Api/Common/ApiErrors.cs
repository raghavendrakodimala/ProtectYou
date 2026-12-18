using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.Common;

/// <summary>
/// The Api's error catalogue, without text (LLD-2.7 "Resource keys and arguments", producer A; LLD-2.11; LD-23, H52):
/// one factory per transport code and variant the Api produces, and <see cref="Catalogue"/>, one
/// <see cref="ErrorDescriptor"/> per (code, variant) with the argument names its factory supplies. Factories return
/// <see cref="DomainError"/> values, so one mapper (<c>ProblemDetailsMapper</c>) serves Domain and Api producers. The
/// wording lives only in <c>ErrorMessages.resx</c>. Stretch codes other than <c>MANAGER_ONLY</c> are added by their
/// stretch tasks (LD-18).
/// </summary>
public static class ApiErrors
{
    /// <summary><c>VALIDATION_FAILED</c> (400).</summary>
    public const string ValidationFailedCode = "VALIDATION_FAILED";

    /// <summary><c>IDEMPOTENCY_KEY_REQUIRED</c> (400).</summary>
    public const string IdempotencyKeyRequiredCode = "IDEMPOTENCY_KEY_REQUIRED";

    /// <summary><c>UNAUTHENTICATED</c> (401).</summary>
    public const string UnauthenticatedCode = "UNAUTHENTICATED";

    /// <summary><c>MANAGER_ONLY</c> (403).</summary>
    public const string ManagerOnlyCode = "MANAGER_ONLY";

    /// <summary><c>ROUTE_NOT_FOUND</c> (404).</summary>
    public const string RouteNotFoundCode = "ROUTE_NOT_FOUND";

    /// <summary><c>CLAIM_NOT_FOUND</c> (404); the Api produces only its <c>RouteConstraint</c> variant.</summary>
    public const string ClaimNotFoundCode = "CLAIM_NOT_FOUND";

    /// <summary><c>REQUEST_TOO_LARGE</c> (413).</summary>
    public const string RequestTooLargeCode = "REQUEST_TOO_LARGE";

    /// <summary><c>IDEMPOTENCY_KEY_REUSED</c> (422).</summary>
    public const string IdempotencyKeyReusedCode = "IDEMPOTENCY_KEY_REUSED";

    /// <summary><c>IF_MATCH_REQUIRED</c> (428).</summary>
    public const string IfMatchRequiredCode = "IF_MATCH_REQUIRED";

    /// <summary><c>RATE_LIMITED</c> (429).</summary>
    public const string RateLimitedCode = "RATE_LIMITED";

    /// <summary><c>INTERNAL_ERROR</c> (500); also the last fallback of every text lookup (LLD-2.11).</summary>
    public const string InternalErrorCode = "INTERNAL_ERROR";

    /// <summary><c>REQUEST_TIMEOUT</c> (504).</summary>
    public const string RequestTimeoutCode = "REQUEST_TIMEOUT";

    /// <summary>The <c>ProblemDetails</c> extension member of <c>VALIDATION_FAILED</c> (a list of <see cref="FieldError"/>).</summary>
    public const string ErrorsDetail = "errors";

    private const string RouteConstraint = nameof(RouteConstraint);

    /// <summary>
    /// Every (code, variant) the factories below produce, with the argument names each supplies. The server resource
    /// tests (T-COMP, T-ORPH, T-PH) read it together with <c>DomainErrors.Catalogue</c>.
    /// </summary>
    public static IReadOnlyList<ErrorDescriptor> Catalogue { get; } = Array.AsReadOnly(
    [
        Entry(ValidationFailedCode),
        Entry(IdempotencyKeyRequiredCode),
        Entry(UnauthenticatedCode),
        Entry(ManagerOnlyCode),
        Entry(RouteNotFoundCode),
        Entry(ClaimNotFoundCode, RouteConstraint),
        Entry(RequestTooLargeCode),
        Entry(IdempotencyKeyReusedCode),
        Entry(IfMatchRequiredCode),
        Entry(RateLimitedCode),
        Entry(InternalErrorCode),
        Entry(RequestTimeoutCode),
    ]);

    /// <summary>
    /// <c>VALIDATION_FAILED</c> (400): the request is incomplete or malformed. Each field error carries a rule token
    /// from <see cref="ValidationRules"/>, never text; the mapper resolves each message (detail <c>errors</c>).
    /// </summary>
    /// <param name="errors">The (field, rule) pairs, in the order found.</param>
    public static DomainError ValidationFailed(IReadOnlyList<FieldError> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        return Error(
            ValidationFailedCode,
            details: new Dictionary<string, object> { [ErrorsDetail] = Array.AsReadOnly(errors.ToArray()) });
    }

    /// <summary><c>IDEMPOTENCY_KEY_REQUIRED</c> (400): a command was sent without an <c>Idempotency-Key</c> (DOM-11).</summary>
    public static DomainError IdempotencyKeyRequired() => Error(IdempotencyKeyRequiredCode);

    /// <summary><c>UNAUTHENTICATED</c> (401): no valid bearer token (<c>ProblemAuthorizationResultHandler</c> <c>Challenged</c> branch and the E02 race path, T3.05 blocker ruling 2; DOM-64).</summary>
    public static DomainError Unauthenticated() => Error(UnauthenticatedCode);

    /// <summary><c>MANAGER_ONLY</c> (403): the page is for the Claims Manager (authorization result handler, DOM-63).</summary>
    public static DomainError ManagerOnly() => Error(ManagerOnlyCode);

    /// <summary><c>ROUTE_NOT_FOUND</c> (404): no <c>/api</c> endpoint matches (the <c>/api</c> fallback, SEC-03).</summary>
    public static DomainError RouteNotFound() => Error(RouteNotFoundCode);

    /// <summary>
    /// <c>CLAIM_NOT_FOUND</c>, variant <c>RouteConstraint</c> (404): the claim number failed the route constraint; the
    /// value is never echoed (SEC-11).
    /// </summary>
    public static DomainError ClaimNotFoundRouteConstraint() => Error(ClaimNotFoundCode, RouteConstraint);

    /// <summary><c>REQUEST_TOO_LARGE</c> (413): the request body is above the server limit (HLD-6.2).</summary>
    public static DomainError RequestTooLarge() => Error(RequestTooLargeCode);

    /// <summary><c>IDEMPOTENCY_KEY_REUSED</c> (422): the key was already used for a different request (DOM-11).</summary>
    public static DomainError IdempotencyKeyReused() => Error(IdempotencyKeyReusedCode);

    /// <summary><c>IF_MATCH_REQUIRED</c> (428): a change was sent without the claim version (DOM-49).</summary>
    public static DomainError IfMatchRequired() => Error(IfMatchRequiredCode);

    /// <summary><c>RATE_LIMITED</c> (429): too many requests (LLD-H54 H54-4; <c>Retry-After</c> is a header).</summary>
    public static DomainError RateLimited() => Error(RateLimitedCode);

    /// <summary><c>INTERNAL_ERROR</c> (500): an unexpected failure (<c>GlobalExceptionHandler</c>; detail <c>traceId</c> only).</summary>
    public static DomainError InternalError() => Error(InternalErrorCode);

    /// <summary><c>REQUEST_TIMEOUT</c> (504): the request's time limit expired before the response started (H54-4).</summary>
    public static DomainError RequestTimeout() => Error(RequestTimeoutCode);

    private static DomainError Error(
        string code,
        string? variant = null,
        IReadOnlyDictionary<string, object>? details = null) =>
        new(code, variant, [], details ?? new Dictionary<string, object>());

    private static ErrorDescriptor Entry(string code, string? variant = null) =>
        new(code, variant, Array.AsReadOnly(Array.Empty<string>()));
}

/// <summary>
/// One entry of the <c>VALIDATION_FAILED</c> <c>errors</c> member (LLD-2.11): the wire field name and a rule token
/// from <see cref="ValidationRules"/>. Never carries the submitted value (SEC-11).
/// </summary>
/// <param name="Field">
/// The wire field name (camelCase), <c>body</c> for a body that does not bind, or the HTTP header name
/// (<c>Idempotency-Key</c>, <c>If-Match</c>) for a header refusal.
/// </param>
/// <param name="Rule">The rule token.</param>
public sealed record FieldError(string Field, string Rule);
