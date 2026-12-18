using ProtectYou.Domain.Claims;

namespace ProtectYou.Domain.SharedKernel;

/// <summary>
/// The Domain error catalogue, without text (LLD-2.1, LLD-2.7, LD-23, H52): one factory per MVP code and variant whose
/// producer is the Domain (LLD-2.7 "Resource keys and arguments", producer D), and <see cref="Catalogue"/>, one
/// <see cref="ErrorDescriptor"/> per (code, variant) with the argument names its factory supplies. Argument names are
/// exactly the placeholder names of the English text of record; details are the values of the <c>ProblemDetails</c>
/// extension members. No factory takes or returns text: the wording lives in the Api <c>ErrorMessages</c> resources.
/// Transport codes (producer A) are built by the Api's <c>ApiErrors</c>; Stretch codes are added by their stretch
/// tasks (LD-18).
/// </summary>
public static class DomainErrors
{
    // Variants (LLD-2.7).
    private const string OwnSend = nameof(OwnSend);
    private const string Final = nameof(Final);
    private const string Vendor = nameof(Vendor);

    // Codes (LLD-2.7, producer D, MVP).
    private const string SignInFailedCode = "SIGN_IN_FAILED";
    private const string RoleNotPermittedCode = "ROLE_NOT_PERMITTED";
    private const string NotAssigneeCode = "NOT_ASSIGNEE";
    private const string ClaimNotFoundCode = "CLAIM_NOT_FOUND";
    private const string PaymentNotFoundCode = "PAYMENT_NOT_FOUND";
    private const string DocumentNotFoundCode = "DOCUMENT_NOT_FOUND";
    private const string LetterNotFoundCode = "LETTER_NOT_FOUND";
    private const string InvalidTransitionCode = "INVALID_TRANSITION";
    private const string ClaimClosedCode = "CLAIM_CLOSED";
    private const string PaymentPendingCode = "PAYMENT_PENDING";
    private const string IndemnityBeforeApprovalCode = "INDEMNITY_BEFORE_APPROVAL";
    private const string TakeOverNotAllowedCode = "TAKE_OVER_NOT_ALLOWED";
    private const string PaymentInvalidTransitionCode = "PAYMENT_INVALID_TRANSITION";
    private const string StaleVersionCode = "STALE_VERSION";
    private const string DocumentTooLargeCode = "DOCUMENT_TOO_LARGE";
    private const string DocumentTypeNotAllowedCode = "DOCUMENT_TYPE_NOT_ALLOWED";
    private const string CoverageOverrideRequiredCode = "COVERAGE_OVERRIDE_REQUIRED";
    private const string IndemnityOutstandingRequiredCode = "INDEMNITY_OUTSTANDING_REQUIRED";
    private const string PaymentExceedsOutstandingCode = "PAYMENT_EXCEEDS_OUTSTANDING";
    private const string PaymentAmountNotPositiveCode = "PAYMENT_AMOUNT_NOT_POSITIVE";
    private const string PaymentWithinExcessCode = "PAYMENT_WITHIN_EXCESS";
    private const string PayeeNotAllowedCode = "PAYEE_NOT_ALLOWED";
    private const string AmountInvalidCode = "AMOUNT_INVALID";
    private const string ReserveBelowFloorCode = "RESERVE_BELOW_FLOOR";
    private const string OutsidePolicyPeriodNotAllowedCode = "OUTSIDE_POLICY_PERIOD_NOT_ALLOWED";
    private const string DeclineReasonNotAllowedInMarketCode = "DECLINE_REASON_NOT_ALLOWED_IN_MARKET";
    private const string DeclineDetailsRequiredCode = "DECLINE_DETAILS_REQUIRED";
    private const string OutcomeMismatchCode = "OUTCOME_MISMATCH";
    private const string DuplicateOriginalInvalidCode = "DUPLICATE_ORIGINAL_INVALID";
    private const string ReasonLengthInvalidCode = "REASON_LENGTH_INVALID";
    private const string FollowUpDateInPastCode = "FOLLOW_UP_DATE_IN_PAST";
    private const string TextLengthInvalidCode = "TEXT_LENGTH_INVALID";
    private const string RecipientNotAllowedCode = "RECIPIENT_NOT_ALLOWED";
    private const string MessageDocumentLimitExceededCode = "MESSAGE_DOCUMENT_LIMIT_EXCEEDED";
    private const string RetryTargetInvalidCode = "RETRY_TARGET_INVALID";
    private const string ClaimNumberConfirmationRequiredCode = "CLAIM_NUMBER_CONFIRMATION_REQUIRED";

    // Stretch 2 (payment approval).
    private const string NotPermittedToApproveCode = "NOT_PERMITTED_TO_APPROVE";
    private const string ApprovalRequiredCode = "APPROVAL_REQUIRED";
    private const string PaymentNotAwaitingApprovalCode = "PAYMENT_NOT_AWAITING_APPROVAL";
    private const string RejectReasonRequiredCode = "REJECT_REASON_REQUIRED";

    /// <summary>
    /// <c>RETRY_INDEMNITY_NOT_APPROVED</c>: display-only code, not a refusal (LLD-2.6, LD-28, DQ-3; LLD-2.1 r7.5, G3).
    /// <c>AllowedActionsPolicy.RetryUnavailableReason</c> returns it; the Api resolves its text into
    /// <c>PaymentSummaryDto.retryUnavailableReason</c>. Its catalogue entry is built from this same constant.
    /// </summary>
    public const string RetryIndemnityNotApprovedCode = "RETRY_INDEMNITY_NOT_APPROVED";

    /// <summary>
    /// Every (code, variant) the factories below produce, with the argument names each supplies (LD-23). The server
    /// resource tests (T-COMP, T-ORPH, T-PH) read it; a Domain unit test proves each factory matches its entry and that
    /// every entry that is not display-only has a factory. <c>RETRY_INDEMNITY_NOT_APPROVED</c> is the one display-only
    /// entry (never a <c>ProblemDetails</c>, no title, no factory; <see cref="RetryIndemnityNotApprovedCode"/>).
    /// </summary>
    public static IReadOnlyList<ErrorDescriptor> Catalogue { get; } = Array.AsReadOnly(
    [
        Entry(SignInFailedCode),
        Entry(RoleNotPermittedCode),
        Entry(NotAssigneeCode, null, "assignee"),
        Entry(ClaimNotFoundCode, null, "claimNumber"),
        Entry(PaymentNotFoundCode, null, "paymentNumber"),
        Entry(DocumentNotFoundCode),
        Entry(LetterNotFoundCode),
        Entry(InvalidTransitionCode, null, "status"),
        Entry(ClaimClosedCode),
        Entry(PaymentPendingCode),
        Entry(IndemnityBeforeApprovalCode),
        Entry(TakeOverNotAllowedCode),
        Entry(PaymentInvalidTransitionCode, null, "paymentStatus"),
        Entry(PaymentInvalidTransitionCode, Final, "paymentStatus"),
        Entry(StaleVersionCode, null, "displayName", "changedAt"),
        Entry(StaleVersionCode, OwnSend, "sentAt"),
        Entry(DocumentTooLargeCode),
        Entry(DocumentTypeNotAllowedCode),
        Entry(CoverageOverrideRequiredCode),
        Entry(IndemnityOutstandingRequiredCode),
        Entry(PaymentExceedsOutstandingCode, null, "gross", "excess", "net", "available"),
        Entry(PaymentAmountNotPositiveCode),
        Entry(PaymentWithinExcessCode),
        Entry(PayeeNotAllowedCode, null, "market"),
        Entry(AmountInvalidCode, null, "currency", "minorUnits"),
        Entry(ReserveBelowFloorCode, null, "floor"),
        Entry(OutsidePolicyPeriodNotAllowedCode),
        Entry(DeclineReasonNotAllowedInMarketCode),
        Entry(DeclineDetailsRequiredCode),
        Entry(OutcomeMismatchCode),
        Entry(DuplicateOriginalInvalidCode),
        Entry(ReasonLengthInvalidCode, null, "min", "max"),
        Entry(FollowUpDateInPastCode),
        Entry(TextLengthInvalidCode, null, "min", "max"),
        Entry(RecipientNotAllowedCode, null, "market"),
        Entry(RecipientNotAllowedCode, Vendor, "market"),
        Entry(MessageDocumentLimitExceededCode, null, "maxDocuments"),
        Entry(RetryTargetInvalidCode),
        Entry(ClaimNumberConfirmationRequiredCode),
        Entry(NotPermittedToApproveCode),
        Entry(ApprovalRequiredCode),
        Entry(PaymentNotAwaitingApprovalCode),
        Entry(RejectReasonRequiredCode, null, "min", "max"),
        new ErrorDescriptor(RetryIndemnityNotApprovedCode, null, Array.AsReadOnly(Array.Empty<string>()), DisplayOnly: true),
    ]);

    /// <summary><c>SIGN_IN_FAILED</c> (401): unknown user or wrong password, identical for both (EC-45, DOM-66).</summary>
    public static DomainError SignInFailed() => Error(SignInFailedCode);

    /// <summary><c>ROLE_NOT_PERMITTED</c> (403): the Manager is view-only (INV-04, EC-03, DOM-63).</summary>
    public static DomainError RoleNotPermitted() => Error(RoleNotPermittedCode);

    /// <summary><c>NOT_ASSIGNEE</c> (403): only the assignee may do this (INV-03, EC-02, DOM-52).</summary>
    /// <param name="assignee">The claim's assignee (argument <c>assignee</c> = display name; detail <c>assignee</c>).</param>
    public static DomainError NotAssignee(Actor assignee)
    {
        ArgumentNullException.ThrowIfNull(assignee);
        return Error(
            NotAssigneeCode,
            null,
            [MessageArg.Text("assignee", assignee.DisplayName)],
            new Dictionary<string, object> { ["assignee"] = assignee });
    }

    /// <summary><c>CLAIM_NOT_FOUND</c> (404): no claim has the normalised number (EC-44, DOM-107).</summary>
    /// <param name="claimNumber">The normalised claim number (argument <c>claimNumber</c>).</param>
    public static DomainError ClaimNotFound(ClaimNumber claimNumber)
    {
        ArgumentNullException.ThrowIfNull(claimNumber);
        return Error(ClaimNotFoundCode, null, [MessageArg.Text("claimNumber", claimNumber.Value)]);
    }

    /// <summary><c>PAYMENT_NOT_FOUND</c> (404): the claim has no payment with this number.</summary>
    /// <param name="paymentNumber">The per-claim payment number (argument <c>paymentNumber</c>, LD-02).</param>
    public static DomainError PaymentNotFound(int paymentNumber) =>
        Error(PaymentNotFoundCode, null, [MessageArg.Number("paymentNumber", paymentNumber)]);

    /// <summary><c>DOCUMENT_NOT_FOUND</c> (404): the document is not on this claim (SEC-09).</summary>
    public static DomainError DocumentNotFound() => Error(DocumentNotFoundCode);

    /// <summary><c>LETTER_NOT_FOUND</c> (404): the letter is not on this claim (SEC-09).</summary>
    public static DomainError LetterNotFound() => Error(LetterNotFoundCode);

    /// <summary><c>INVALID_TRANSITION</c> (409): the step is not allowed from the claim's status (INV-01, EC-01).</summary>
    /// <param name="status">The claim's status (argument <c>status</c>; detail <c>status</c>).</param>
    /// <param name="allowed">The actor's allowed actions (detail <c>allowedActions</c>).</param>
    public static DomainError InvalidTransition(ClaimStatus status, IReadOnlySet<ClaimAction> allowed)
    {
        ArgumentNullException.ThrowIfNull(allowed);
        return Error(
            InvalidTransitionCode,
            null,
            [MessageArg.Enum("status", status)],
            new Dictionary<string, object> { ["status"] = status, ["allowedActions"] = allowed });
    }

    /// <summary><c>CLAIM_CLOSED</c> (409): a closed claim accepts only reopen and appends (INV-05, INV-34, EC-04).</summary>
    public static DomainError ClaimClosed() => Error(ClaimClosedCode);

    /// <summary><c>PAYMENT_PENDING</c> (409): a payment is waiting (INV-11, INV-12, DOM-73).</summary>
    public static DomainError PaymentPending() => Error(PaymentPendingCode);

    /// <summary><c>INDEMNITY_BEFORE_APPROVAL</c> (409): Indemnity only on an approved claim (INV-26, EC-11).</summary>
    public static DomainError IndemnityBeforeApproval() => Error(IndemnityBeforeApprovalCode);

    /// <summary><c>TAKE_OVER_NOT_ALLOWED</c> (409): only an open claim assigned to someone else (INV-19, EC-21).</summary>
    public static DomainError TakeOverNotAllowed() => Error(TakeOverNotAllowedCode);

    /// <summary>
    /// <c>PAYMENT_INVALID_TRANSITION</c> (409): the payment step is not allowed in its status (INV-31). Picks the
    /// variant: <c>Final</c> for a final status (<c>Confirmed</c>, <c>Failed</c>, <c>Cancelled</c>), none otherwise.
    /// </summary>
    /// <param name="status">The payment's status (argument <c>paymentStatus</c>; detail <c>paymentStatus</c>).</param>
    public static DomainError PaymentInvalidTransition(PaymentStatus status)
    {
        var variant = status is PaymentStatus.Confirmed or PaymentStatus.Failed or PaymentStatus.Cancelled ? Final : null;
        return Error(
            PaymentInvalidTransitionCode,
            variant,
            [MessageArg.Enum("paymentStatus", status)],
            new Dictionary<string, object> { ["paymentStatus"] = status });
    }

    /// <summary><c>STALE_VERSION</c> (412): the claim changed since the version the request was based on (DOM-49).</summary>
    /// <param name="current">The claim's current version (detail <c>currentVersion</c>).</param>
    /// <param name="changedBy">Who made the last change (argument <c>displayName</c>; detail <c>changedBy</c>).</param>
    /// <param name="changedAt">When (argument <c>changedAt</c>; detail <c>changedAt</c>).</param>
    public static DomainError StaleVersion(int current, Actor changedBy, DateTimeOffset changedAt)
    {
        ArgumentNullException.ThrowIfNull(changedBy);
        return Error(
            StaleVersionCode,
            null,
            [MessageArg.Text("displayName", changedBy.DisplayName), MessageArg.Instant("changedAt", changedAt)],
            new Dictionary<string, object>
            {
                ["currentVersion"] = current,
                ["changedBy"] = changedBy,
                ["changedAt"] = changedAt,
            });
    }

    /// <summary>
    /// <c>STALE_VERSION</c>, variant <c>OwnSend</c> (412): the payment was already sent by the same user (DQ-5, EC-33).
    /// </summary>
    /// <param name="current">The claim's current version (detail <c>currentVersion</c>).</param>
    /// <param name="changedBy">The user who sent it (detail <c>changedBy</c>).</param>
    /// <param name="sentAt">When it was sent (argument <c>sentAt</c>; detail <c>changedAt</c>).</param>
    /// <param name="paymentNumber">The payment's number (detail <c>paymentNumber</c>).</param>
    public static DomainError StaleVersionOwnSend(int current, Actor changedBy, DateTimeOffset sentAt, int paymentNumber)
    {
        ArgumentNullException.ThrowIfNull(changedBy);
        return Error(
            StaleVersionCode,
            OwnSend,
            [MessageArg.Instant("sentAt", sentAt)],
            new Dictionary<string, object>
            {
                ["currentVersion"] = current,
                ["changedBy"] = changedBy,
                ["changedAt"] = sentAt,
                ["paymentNumber"] = paymentNumber,
            });
    }

    /// <summary><c>DOCUMENT_TOO_LARGE</c> (413): the file is above the configured size (INV-39, EC-27).</summary>
    public static DomainError DocumentTooLarge() => Error(DocumentTooLargeCode);

    /// <summary><c>DOCUMENT_TYPE_NOT_ALLOWED</c> (415): the file content is not PDF, JPEG or PNG (INV-39, EC-27).</summary>
    public static DomainError DocumentTypeNotAllowed() => Error(DocumentTypeNotAllowedCode);

    /// <summary><c>COVERAGE_OVERRIDE_REQUIRED</c> (422): approval under a coverage alert needs a reason (INV-10).</summary>
    public static DomainError CoverageOverrideRequired() => Error(CoverageOverrideRequiredCode);

    /// <summary><c>INDEMNITY_OUTSTANDING_REQUIRED</c> (422): approval needs Indemnity outstanding (INV-09).</summary>
    public static DomainError IndemnityOutstandingRequired() => Error(IndemnityOutstandingRequiredCode);

    /// <summary><c>PAYMENT_EXCEEDS_OUTSTANDING</c> (422): net exceeds available to pay (INV-29, EC-07).</summary>
    /// <param name="gross">The gross amount (argument and detail <c>gross</c>).</param>
    /// <param name="excess">The excess applied (argument <c>excess</c>; detail <c>excessApplied</c>).</param>
    /// <param name="net">The net amount (argument and detail <c>net</c>).</param>
    /// <param name="available">Available to pay (argument <c>available</c>; detail <c>availableToPay</c>).</param>
    public static DomainError PaymentExceedsOutstanding(Money gross, Money excess, Money net, Money available)
    {
        ArgumentNullException.ThrowIfNull(gross);
        ArgumentNullException.ThrowIfNull(excess);
        ArgumentNullException.ThrowIfNull(net);
        ArgumentNullException.ThrowIfNull(available);
        return Error(
            PaymentExceedsOutstandingCode,
            null,
            [
                MessageArg.Amount("gross", gross),
                MessageArg.Amount("excess", excess),
                MessageArg.Amount("net", net),
                MessageArg.Amount("available", available),
            ],
            new Dictionary<string, object>
            {
                ["gross"] = gross,
                ["excessApplied"] = excess,
                ["net"] = net,
                ["availableToPay"] = available,
            });
    }

    /// <summary><c>PAYMENT_AMOUNT_NOT_POSITIVE</c> (422): the gross amount must be above zero (INV-28, EC-48).</summary>
    public static DomainError PaymentAmountNotPositive() => Error(PaymentAmountNotPositiveCode);

    /// <summary><c>PAYMENT_WITHIN_EXCESS</c> (422): the amount is absorbed by the policy excess (INV-28, EC-08).</summary>
    public static DomainError PaymentWithinExcess() => Error(PaymentWithinExcessCode);

    /// <summary><c>PAYEE_NOT_ALLOWED</c> (422): payee kind or market not allowed for the cost type (INV-27, EC-12).</summary>
    /// <param name="market">The claim's market (argument <c>market</c>).</param>
    public static DomainError PayeeNotAllowed(MarketCode market)
    {
        ArgumentNullException.ThrowIfNull(market);
        return Error(PayeeNotAllowedCode, null, [MessageArg.Code("market", market.Value)]);
    }

    /// <summary><c>AMOUNT_INVALID</c> (422): the amount is not in the claim's currency format (INV-25, EC-13).</summary>
    /// <param name="currency">The claim's currency (argument <c>currency</c>).</param>
    /// <param name="minorUnits">The currency's minor units (argument <c>minorUnits</c>).</param>
    public static DomainError AmountInvalid(Currency currency, int minorUnits)
    {
        ArgumentNullException.ThrowIfNull(currency);
        return Error(
            AmountInvalidCode,
            null,
            [MessageArg.Code("currency", currency.Code), MessageArg.Number("minorUnits", minorUnits)]);
    }

    /// <summary><c>RESERVE_BELOW_FLOOR</c> (422): the new reserve is below paid plus waiting (INV-23, EC-14).</summary>
    /// <param name="floor">The cost type's floor (argument and detail <c>floor</c>).</param>
    public static DomainError ReserveBelowFloor(Money floor)
    {
        ArgumentNullException.ThrowIfNull(floor);
        return Error(
            ReserveBelowFloorCode,
            null,
            [MessageArg.Amount("floor", floor)],
            new Dictionary<string, object> { ["floor"] = floor });
    }

    /// <summary><c>OUTSIDE_POLICY_PERIOD_NOT_ALLOWED</c> (422): that reason needs an active coverage alert (INV-15).</summary>
    public static DomainError OutsidePolicyPeriodNotAllowed() => Error(OutsidePolicyPeriodNotAllowedCode);

    /// <summary><c>DECLINE_REASON_NOT_ALLOWED_IN_MARKET</c> (422): the reason is excluded in the market (INV-15, H42).</summary>
    public static DomainError DeclineReasonNotAllowedInMarket() => Error(DeclineReasonNotAllowedInMarketCode);

    /// <summary><c>DECLINE_DETAILS_REQUIRED</c> (422): a decline needs a reason and a customer explanation (INV-15).</summary>
    public static DomainError DeclineDetailsRequired() => Error(DeclineDetailsRequiredCode);

    /// <summary><c>OUTCOME_MISMATCH</c> (422): the outcome does not match the payments on the claim (INV-13).</summary>
    public static DomainError OutcomeMismatch() => Error(OutcomeMismatchCode);

    /// <summary><c>DUPLICATE_ORIGINAL_INVALID</c> (422): the original is not a valid duplicate target (INV-16).</summary>
    public static DomainError DuplicateOriginalInvalid() => Error(DuplicateOriginalInvalidCode);

    /// <summary><c>REASON_LENGTH_INVALID</c> (422): a reason outside the configured length (INV-36, EC-29).</summary>
    /// <param name="rule">The reason length rule (arguments <c>min</c>, <c>max</c>).</param>
    /// <param name="field">The wire field name (detail <c>field</c>).</param>
    public static DomainError ReasonLengthInvalid(LengthRule rule, string field) =>
        LengthError(ReasonLengthInvalidCode, rule, field);

    /// <summary><c>FOLLOW_UP_DATE_IN_PAST</c> (422): the follow-up date must be today or later (INV-07, INV-20).</summary>
    public static DomainError FollowUpDateInPast() => Error(FollowUpDateInPastCode);

    /// <summary><c>TEXT_LENGTH_INVALID</c> (422): a note or message outside the configured length (INV-37, EC-31).</summary>
    /// <param name="rule">The text length rule (arguments <c>min</c>, <c>max</c>).</param>
    /// <param name="field">The wire field name (detail <c>field</c>, for example <c>text</c>).</param>
    public static DomainError TextLengthInvalid(LengthRule rule, string field) =>
        LengthError(TextLengthInvalidCode, rule, field);

    /// <summary><c>RECIPIENT_NOT_ALLOWED</c> (422): no partner repairer of the market was chosen (INV-38).</summary>
    /// <param name="market">The claim's market (argument <c>market</c>).</param>
    public static DomainError RecipientNotAllowed(MarketCode market) => RecipientError(null, market);

    /// <summary>
    /// <c>RECIPIENT_NOT_ALLOWED</c>, variant <c>Vendor</c> (422): a vendor was chosen; vendors receive no messages
    /// (INV-38, DOM-31).
    /// </summary>
    /// <param name="market">The claim's market (argument <c>market</c>).</param>
    public static DomainError RecipientNotAllowedVendor(MarketCode market) => RecipientError(Vendor, market);

    /// <summary><c>MESSAGE_DOCUMENT_LIMIT_EXCEEDED</c> (422): too many documents on one message (INV-46, H49).</summary>
    /// <param name="maxDocuments">The configured limit (argument and detail <c>maxDocuments</c>).</param>
    public static DomainError MessageDocumentLimitExceeded(int maxDocuments) =>
        Error(
            MessageDocumentLimitExceededCode,
            null,
            [MessageArg.Number("maxDocuments", maxDocuments)],
            new Dictionary<string, object> { ["maxDocuments"] = maxDocuments });

    /// <summary><c>RETRY_TARGET_INVALID</c> (422): a retry links only to an un-retried failed payment (INV-30).</summary>
    public static DomainError RetryTargetInvalid() => Error(RetryTargetInvalidCode);

    /// <summary><c>CLAIM_NUMBER_CONFIRMATION_REQUIRED</c> (422): the claim number was not confirmed (INV-39, EC-53).</summary>
    public static DomainError ClaimNumberConfirmationRequired() => Error(ClaimNumberConfirmationRequiredCode);

    /// <summary>
    /// <c>NOT_PERMITTED_TO_APPROVE</c> (403): only the Claims Manager approves or rejects a payment (INV-44, EC-54;
    /// Stretch 2). The authorization result handler uses this same factory for the approval endpoints.
    /// </summary>
    public static DomainError NotPermittedToApprove() => Error(NotPermittedToApproveCode);

    /// <summary>
    /// <c>APPROVAL_REQUIRED</c> (409): the payment awaits the Claims Manager's approval and cannot be sent or have a
    /// bank rejection simulated (INV-45, EC-56; Stretch 2).
    /// </summary>
    public static DomainError ApprovalRequired() => Error(ApprovalRequiredCode);

    /// <summary><c>PAYMENT_NOT_AWAITING_APPROVAL</c> (409): the payment is not awaiting approval (INV-44, EC-57; Stretch 2).</summary>
    public static DomainError PaymentNotAwaitingApproval() => Error(PaymentNotAwaitingApprovalCode);

    /// <summary>
    /// <c>REJECT_REASON_REQUIRED</c> (422): a rejection needs a reason of the configured length (INV-44, EC-55;
    /// Stretch 2).
    /// </summary>
    /// <param name="rule">The reason length rule (arguments <c>min</c>, <c>max</c>).</param>
    /// <param name="field">The wire field name (detail <c>field</c>, <c>reason</c>).</param>
    public static DomainError RejectReasonRequired(LengthRule rule, string field) =>
        LengthError(RejectReasonRequiredCode, rule, field);

    private static DomainError LengthError(string code, LengthRule rule, string field)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentException.ThrowIfNullOrWhiteSpace(field);
        return Error(
            code,
            null,
            [MessageArg.Number("min", rule.Min), MessageArg.Number("max", rule.Max)],
            new Dictionary<string, object> { ["field"] = field });
    }

    private static DomainError RecipientError(string? variant, MarketCode market)
    {
        ArgumentNullException.ThrowIfNull(market);
        return Error(RecipientNotAllowedCode, variant, [MessageArg.Code("market", market.Value)]);
    }

    private static DomainError Error(
        string code,
        string? variant = null,
        IReadOnlyList<MessageArg>? args = null,
        IReadOnlyDictionary<string, object>? details = null) =>
        new(code, variant, args ?? [], details ?? new Dictionary<string, object>());

    private static ErrorDescriptor Entry(string code, string? variant = null, params string[] argNames) =>
        new(code, variant, Array.AsReadOnly(argNames));
}
