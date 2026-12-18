using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Resources;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ProtectYou.Api.Common;
using ProtectYou.Api.Common.Text;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Configuration;
using ProtectYou.Infrastructure.Text;

namespace ProtectYou.Api.IntegrationTests.Unit.Text;

/// <summary>
/// T-COMP (Task T3.01d; LLD-2.11 "Tests", HLD-6.15 test 1; LLD-2.7 "Resource keys and arguments"): every catalogue
/// entry, value name, validation message, start-up and configuration key, every <c>LetterTemplates.Catalogue</c> key ×
/// part (T3.08a) and every reference label of the committed configured codes has a neutral (English) entry; the English of <c>ErrorMessages.resx</c> is the LLD-2.7 text of
/// record character for character; Api and Infrastructure declare the same neutral language; and <see cref="ApiText"/>
/// resolves titles, details and field messages in the given culture, falling back along the culture chain.
/// </summary>
public sealed class ResourceCompletenessTests
{
    /// <summary>The enumerations an <c>Enum</c> argument of an MVP catalogue entry uses (LLD-2.7, LD-26).</summary>
    internal static readonly Type[] EnumArgumentTypes = [typeof(ClaimStatus), typeof(PaymentStatus)];

    /// <summary>
    /// Enum-typed factory parameters that are not turned into a <c>Value.*</c> name, each with the reason (code audit
    /// T3.01d guard). Empty today: every enum argument of a factory is value-formatted.
    /// </summary>
    internal static readonly IReadOnlyDictionary<Type, string> NotValueFormatted = new Dictionary<Type, string>();

    /// <summary>LLD-2.7: the English text of record of every MVP entry of <c>ErrorMessages</c> (plus <c>MANAGER_ONLY</c>).</summary>
    private static readonly Dictionary<string, string> EnglishOfRecord = new(StringComparer.Ordinal)
    {
        ["VALIDATION_FAILED.Title"] = "Invalid request",
        ["VALIDATION_FAILED.Detail"] = "The request is incomplete or malformed.",
        ["IDEMPOTENCY_KEY_REQUIRED.Title"] = "Request key missing",
        ["IDEMPOTENCY_KEY_REQUIRED.Detail"] = "This request needs an Idempotency-Key header.",
        ["UNAUTHENTICATED.Title"] = "Not signed in",
        ["UNAUTHENTICATED.Detail"] = "Your session has ended. Sign in again.",
        ["SIGN_IN_FAILED.Title"] = "Sign-in failed",
        ["SIGN_IN_FAILED.Detail"] = "Sign-in failed. Check your details and try again.",
        ["ROLE_NOT_PERMITTED.Title"] = "View-only access",
        ["ROLE_NOT_PERMITTED.Detail"] = "Claims Managers have view-only access.",
        ["MANAGER_ONLY.Title"] = "Claims Manager only",
        ["MANAGER_ONLY.Detail"] = "This page is for the Claims Manager.",
        ["NOT_ASSIGNEE.Title"] = "Not the assignee",
        ["NOT_ASSIGNEE.Detail"] = "Only {assignee} can do this. You can take over the claim with a reason, or add notes, messages and documents.",
        ["ROUTE_NOT_FOUND.Title"] = "Not found",
        ["ROUTE_NOT_FOUND.Detail"] = "There is no such address.",
        ["CLAIM_NOT_FOUND.Title"] = "Claim not found",
        ["CLAIM_NOT_FOUND.Detail"] = "No claim has the number {claimNumber}.",
        ["CLAIM_NOT_FOUND.Detail.RouteConstraint"] = "No claim has this number.",
        ["PAYMENT_NOT_FOUND.Title"] = "Payment not found",
        ["PAYMENT_NOT_FOUND.Detail"] = "This claim has no payment #{paymentNumber}.",
        ["DOCUMENT_NOT_FOUND.Title"] = "Document not found",
        ["DOCUMENT_NOT_FOUND.Detail"] = "This document is not on this claim.",
        ["LETTER_NOT_FOUND.Title"] = "Letter not found",
        ["LETTER_NOT_FOUND.Detail"] = "This letter is not on this claim.",
        ["INVALID_TRANSITION.Title"] = "Step not allowed",
        ["INVALID_TRANSITION.Detail"] = "That step isn't allowed from {status}.",
        ["NOT_PERMITTED_TO_APPROVE.Title"] = "Decision not permitted",
        ["NOT_PERMITTED_TO_APPROVE.Detail"] = "Only the Claims Manager can approve or reject a payment.",
        ["APPROVAL_REQUIRED.Title"] = "Approval required",
        ["APPROVAL_REQUIRED.Detail"] = "This payment is awaiting approval by the Claims Manager. It can be sent once approved.",
        ["PAYMENT_NOT_AWAITING_APPROVAL.Title"] = "Payment not awaiting approval",
        ["PAYMENT_NOT_AWAITING_APPROVAL.Detail"] = "This payment is not awaiting approval.",
        ["REJECT_REASON_REQUIRED.Title"] = "Rejection reason required",
        ["REJECT_REASON_REQUIRED.Detail"] = "Give a reason of {min}–{max} characters to reject this payment.",
        ["Value.PaymentStatus.Authorised"] = "Authorised",
        ["Value.PaymentStatus.Rejected"] = "Rejected",
        ["CLAIM_CLOSED.Title"] = "Claim closed",
        ["CLAIM_CLOSED.Detail"] = "This claim is closed. Reopen it first.",
        ["PAYMENT_PENDING.Title"] = "Payment waiting",
        ["PAYMENT_PENDING.Detail"] = "A payment is waiting. Send or cancel it first.",
        ["INDEMNITY_BEFORE_APPROVAL.Title"] = "Claim not approved",
        ["INDEMNITY_BEFORE_APPROVAL.Detail"] = "Indemnity can be paid only on an approved claim.",
        ["TAKE_OVER_NOT_ALLOWED.Title"] = "Taking over not allowed",
        ["TAKE_OVER_NOT_ALLOWED.Detail"] = "Only an open claim assigned to someone else can be taken over.",
        ["PAYMENT_INVALID_TRANSITION.Title"] = "Payment step not allowed",
        ["PAYMENT_INVALID_TRANSITION.Detail"] = "That step isn't allowed for a payment that is {paymentStatus}.",
        ["PAYMENT_INVALID_TRANSITION.Detail.Final"] = "That step isn't allowed for a payment that is {paymentStatus}. Confirmed, failed and cancelled payments are final.",
        ["STALE_VERSION.Title"] = "Claim has changed",
        ["STALE_VERSION.Detail"] = "Updated by {displayName} at {changedAt:time} UTC. Review the changes and try again.",
        ["STALE_VERSION.Detail.OwnSend"] = "This payment was already sent by you at {sentAt:time} UTC. No second payment was made. Refresh to see it.",
        ["DOCUMENT_TOO_LARGE.Title"] = "File not accepted",
        ["DOCUMENT_TOO_LARGE.Detail"] = "Only PDF, JPG or PNG up to 10 MB.",
        ["REQUEST_TOO_LARGE.Title"] = "Request too large",
        ["REQUEST_TOO_LARGE.Detail"] = "This request is too large.",
        ["DOCUMENT_TYPE_NOT_ALLOWED.Title"] = "File not accepted",
        ["DOCUMENT_TYPE_NOT_ALLOWED.Detail"] = "Only PDF, JPG or PNG up to 10 MB.",
        ["COVERAGE_OVERRIDE_REQUIRED.Title"] = "Override reason required",
        ["COVERAGE_OVERRIDE_REQUIRED.Detail"] = "Cover alert: give an override reason to approve.",
        ["INDEMNITY_OUTSTANDING_REQUIRED.Title"] = "Indemnity reserve required",
        ["INDEMNITY_OUTSTANDING_REQUIRED.Detail"] = "Set an Indemnity reserve above what is already paid first.",
        ["PAYMENT_EXCEEDS_OUTSTANDING.Title"] = "Payment above available to pay",
        ["PAYMENT_EXCEEDS_OUTSTANDING.Detail"] = "Gross {gross} − excess {excess} = net {net}. Net exceeds available to pay ({available}). Raise the reserve first.",
        ["PAYMENT_AMOUNT_NOT_POSITIVE.Title"] = "Amount not above zero",
        ["PAYMENT_AMOUNT_NOT_POSITIVE.Detail"] = "The amount must be more than zero.",
        ["PAYMENT_WITHIN_EXCESS.Title"] = "Absorbed by the excess",
        ["PAYMENT_WITHIN_EXCESS.Detail"] = "This amount is absorbed by the policy excess.",
        ["PAYEE_NOT_ALLOWED.Title"] = "Payee not allowed",
        ["PAYEE_NOT_ALLOWED.Detail"] = "Indemnity goes to the claimant or a repairer; Expense to a vendor, in {market}.",
        ["AMOUNT_INVALID.Title"] = "Amount format not valid",
        ["AMOUNT_INVALID.Detail"] = "Amounts on this claim are in {currency} with {minorUnits} decimals.",
        ["RESERVE_BELOW_FLOOR.Title"] = "Reserve too low",
        ["RESERVE_BELOW_FLOOR.Detail"] = "The reserve can't be lower than paid and waiting payments ({floor}).",
        ["OUTSIDE_POLICY_PERIOD_NOT_ALLOWED.Title"] = "Decline reason not allowed",
        ["OUTSIDE_POLICY_PERIOD_NOT_ALLOWED.Detail"] = "Outside policy period can be chosen only when a coverage alert is active.",
        ["DECLINE_REASON_NOT_ALLOWED_IN_MARKET.Title"] = "Decline reason not allowed in this market",
        ["DECLINE_REASON_NOT_ALLOWED_IN_MARKET.Detail"] = "On India claims, decide on the facts available; 'Information not provided' can't be used.",
        ["DECLINE_DETAILS_REQUIRED.Title"] = "Decline details required",
        ["DECLINE_DETAILS_REQUIRED.Detail"] = "Choose a decline reason and write the explanation for the customer.",
        ["OUTCOME_MISMATCH.Title"] = "Outcome doesn't match payments",
        ["OUTCOME_MISMATCH.Detail"] = "This outcome doesn't match the payments on the claim.",
        ["DUPLICATE_ORIGINAL_INVALID.Title"] = "Original claim not valid",
        ["DUPLICATE_ORIGINAL_INVALID.Detail"] = "The original must be another claim on the same policy, not itself a duplicate.",
        ["REASON_LENGTH_INVALID.Title"] = "Reason length not valid",
        ["REASON_LENGTH_INVALID.Detail"] = "Give a reason of {min}–{max} characters.",
        ["FOLLOW_UP_DATE_IN_PAST.Title"] = "Follow-up date in the past",
        ["FOLLOW_UP_DATE_IN_PAST.Detail"] = "The follow-up date must be today or later.",
        ["TEXT_LENGTH_INVALID.Title"] = "Text length not valid",
        ["TEXT_LENGTH_INVALID.Detail"] = "Write {min}–{max} characters.",
        ["RECIPIENT_NOT_ALLOWED.Title"] = "Recipient not allowed",
        ["RECIPIENT_NOT_ALLOWED.Detail"] = "Choose a partner repairer in {market}.",
        ["RECIPIENT_NOT_ALLOWED.Detail.Vendor"] = "Choose a partner repairer in {market}. Vendors can't receive messages.",
        ["MESSAGE_DOCUMENT_LIMIT_EXCEEDED.Title"] = "Too many documents",
        ["MESSAGE_DOCUMENT_LIMIT_EXCEEDED.Detail"] = "Attach up to {maxDocuments} documents per message.",
        ["RETRY_TARGET_INVALID.Title"] = "Retry not available",
        ["RETRY_TARGET_INVALID.Detail"] = "Retry is only available on a failed payment that has not been retried. Request a new payment instead.",
        ["CLAIM_NUMBER_CONFIRMATION_REQUIRED.Title"] = "Claim number not confirmed",
        ["CLAIM_NUMBER_CONFIRMATION_REQUIRED.Detail"] = "Confirm the claim number to attach.",
        ["RETRY_INDEMNITY_NOT_APPROVED.Detail"] = "Indemnity can be paid only on an approved claim. Approve the claim again to retry.",
        ["IDEMPOTENCY_KEY_REUSED.Title"] = "Request key reused",
        ["IDEMPOTENCY_KEY_REUSED.Detail"] = "This request key was already used for a different request.",
        ["IF_MATCH_REQUIRED.Title"] = "Claim version required",
        ["IF_MATCH_REQUIRED.Detail"] = "This change needs the claim version it was based on. Reload the claim and try again.",
        ["RATE_LIMITED.Title"] = "Too many requests",
        ["RATE_LIMITED.Detail"] = "You have sent too many requests in a short time. Nothing was changed. Wait a moment and try again.",
        ["INTERNAL_ERROR.Title"] = "Unexpected error",
        ["INTERNAL_ERROR.Detail"] = "Something went wrong. Try again.",
        ["REQUEST_TIMEOUT.Title"] = "Request took too long",
        ["REQUEST_TIMEOUT.Detail"] = "The request took too long to finish. It may not have been saved: use Check again before trying anything else.",
        ["Value.ClaimStatus.Lodged"] = "Lodged",
        ["Value.ClaimStatus.InAssessment"] = "InAssessment",
        ["Value.ClaimStatus.AwaitingInformation"] = "AwaitingInformation",
        ["Value.ClaimStatus.Approved"] = "Approved",
        ["Value.ClaimStatus.Closed"] = "Closed",
        ["Value.PaymentStatus.Requested"] = "Requested",
        ["Value.PaymentStatus.Confirmed"] = "Confirmed",
        ["Value.PaymentStatus.Failed"] = "Failed",
        ["Value.PaymentStatus.Cancelled"] = "Cancelled",
        ["VALIDATION_FAILED.Field.followUpDate.Required"] = "A follow-up date is required.",
        ["VALIDATION_FAILED.Field.documentType.Required"] = "Choose a document type.",
        ["VALIDATION_FAILED.Field.Required"] = "A value is required.",
        ["VALIDATION_FAILED.Field.Invalid"] = "This value isn't valid.",
        ["VALIDATION_FAILED.Field.TooLong"] = "This value is too long.",
        ["VALIDATION_FAILED.Field.Unexpected"] = "This field isn't recognised.",
    };

    // ---- T-COMP --------------------------------------------------------------------------------------------

    [Fact]
    public void Every_catalogue_entry_has_its_title_and_detail()
    {
        var entries = TextResources.Neutral(TextResources.ErrorMessages);
        var missing = new List<string>();

        foreach (var entry in TextResources.ErrorCatalogue())
        {
            var keys = entry.DisplayOnly ? [TextResources.DetailKey(entry)] : new[] { entry.Code + ".Title", TextResources.DetailKey(entry) };
            missing.AddRange(keys.Where(k => !entries.TryGetValue(k, out var v) || string.IsNullOrWhiteSpace(v)));
        }

        Assert.Empty(missing);
    }

    [Fact]
    public void Display_only_entries_have_no_title()
    {
        var entries = TextResources.Neutral(TextResources.ErrorMessages);

        Assert.All(
            TextResources.ErrorCatalogue().Where(e => e.DisplayOnly),
            e => Assert.False(entries.ContainsKey(e.Code + ".Title"), $"'{e.Code}' is display-only and must have no title."));
    }

    [Fact]
    public void The_Domain_and_Api_catalogues_do_not_overlap()
    {
        var pairs = TextResources.ErrorCatalogue().Select(e => (e.Code, e.Variant)).ToList();

        Assert.Equal(pairs.Count, pairs.Distinct().Count());
    }

    [Fact]
    public void The_Api_catalogue_holds_the_rate_limit_and_timeout_codes_with_their_factories()
    {
        Assert.Contains(ApiErrors.Catalogue, e => e.Code == "RATE_LIMITED" && e.Variant is null && e.ArgNames.Count == 0);
        Assert.Contains(ApiErrors.Catalogue, e => e.Code == "REQUEST_TIMEOUT" && e.Variant is null && e.ArgNames.Count == 0);

        foreach (var error in AllApiFactories())
        {
            var entry = Assert.Single(ApiErrors.Catalogue, e => e.Code == error.Code && e.Variant == error.Variant);
            Assert.Equal(entry.ArgNames, error.Args.Select(a => a.Name));
        }

        Assert.Equal(ApiErrors.Catalogue.Count, AllApiFactories().Select(e => (e.Code, e.Variant)).Distinct().Count());
    }

    [Fact]
    public void Every_value_name_an_enum_argument_needs_exists_and_is_the_enum_name()
    {
        var entries = TextResources.Neutral(TextResources.ErrorMessages);

        foreach (var type in EnumArgumentTypes)
        {
            foreach (var name in Enum.GetNames(type))
            {
                var key = $"Value.{type.Name}.{name}";
                Assert.True(entries.TryGetValue(key, out var value), $"'{key}' is missing.");
                Assert.Equal(name, value);
            }
        }
    }

    [Fact]
    public void Every_validation_rule_token_and_field_override_has_a_message()
    {
        var entries = TextResources.Neutral(TextResources.ErrorMessages);

        Assert.Equal(["Required", "Invalid", "TooLong", "Unexpected"], ValidationRules.All);
        foreach (var rule in ValidationRules.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(entries.GetValueOrDefault($"VALIDATION_FAILED.Field.{rule}")), rule);
        }

        foreach (var (field, rule) in ValidationRules.FieldOverrides)
        {
            Assert.True(ValidationRules.IsKnown(rule), rule);
            Assert.False(string.IsNullOrWhiteSpace(entries.GetValueOrDefault($"VALIDATION_FAILED.Field.{field}.{rule}")), field);
        }
    }

    [Fact]
    public void Every_start_up_and_configuration_key_has_an_entry()
    {
        var startup = TextResources.Neutral(TextResources.StartupMessages);
        var configuration = TextResources.Neutral(TextResources.ConfigurationMessages);

        Assert.All(StartupMessageKeys.ArgumentNames.Keys, k => Assert.False(string.IsNullOrWhiteSpace(startup.GetValueOrDefault(k)), k));
        Assert.All(ConfigurationMessageKeys.ArgumentNames.Keys, k => Assert.False(string.IsNullOrWhiteSpace(configuration.GetValueOrDefault(k)), k));
    }

    [Fact]
    public void Every_display_text_key_has_an_entry()
    {
        var display = TextResources.Neutral(TextResources.DisplayText);

        Assert.All(DisplayTextKeys.ArgumentNames.Keys, k => Assert.False(string.IsNullOrWhiteSpace(display.GetValueOrDefault(k)), k));
    }

    [Fact]
    public void Every_letter_template_key_and_part_has_an_entry()
    {
        var entries = TextResources.Neutral(TextResources.LetterTemplates);
        var keys = TextResources.LetterKeys().Select(k => k.Key).ToList();

        Assert.Equal(8, keys.Count);
        Assert.All(keys, k => Assert.False(string.IsNullOrWhiteSpace(entries.GetValueOrDefault(k)), k));
    }

    [Fact]
    public void Every_configured_code_of_the_committed_appsettings_has_a_reference_label()
    {
        var labels = TextResources.Neutral(TextResources.ReferenceLabels);
        var expected = TextResources.ConfiguredLabelKeys();

        Assert.NotEmpty(expected);
        Assert.All(expected, k => Assert.False(string.IsNullOrWhiteSpace(labels.GetValueOrDefault(k)), k));
    }

    [Fact]
    public void ErrorMessages_holds_exactly_the_English_of_record()
    {
        var entries = TextResources.Neutral(TextResources.ErrorMessages);

        Assert.Equal(EnglishOfRecord.Keys.Order(StringComparer.Ordinal), entries.Keys.Order(StringComparer.Ordinal));
        foreach (var (key, english) in EnglishOfRecord)
        {
            Assert.True(english == entries[key], $"'{key}' differs from LLD-2.7: '{entries[key]}'.");
        }
    }

    [Fact]
    public void Api_and_Infrastructure_declare_the_same_neutral_language()
    {
        var api = typeof(ApiText).Assembly.GetCustomAttribute<NeutralResourcesLanguageAttribute>();
        var infrastructure = typeof(InfrastructureResources).Assembly.GetCustomAttribute<NeutralResourcesLanguageAttribute>();

        Assert.NotNull(api);
        Assert.NotNull(infrastructure);
        Assert.Equal("en", api.CultureName);
        Assert.Equal(api.CultureName, infrastructure.CultureName);
    }

    // ---- ApiText resolution --------------------------------------------------------------------------------

    [Fact]
    public void Problem_resolves_the_title_and_filled_detail_of_every_catalogue_factory()
    {
        var (text, log) = TextResources.CreateApiText();

        foreach (var error in AllApiFactories().Concat(SampleDomainErrors()))
        {
            var problem = text.Problem(error, CultureInfo.GetCultureInfo("en"));

            Assert.Equal(EnglishOfRecord[error.Code + ".Title"], problem.Title);
            Assert.DoesNotContain("{", problem.Detail, StringComparison.Ordinal);
            Assert.DoesNotContain(error.Code, problem.Detail, StringComparison.Ordinal);
        }

        Assert.Empty(log.Entries);
    }

    [Fact]
    public void Problem_fills_the_English_of_record_with_typed_arguments()
    {
        var (text, _) = TextResources.CreateApiText();
        var en = CultureInfo.GetCultureInfo("en");
        var adjuster = new Actor(Guid.NewGuid(), "Adjuster A", Role.Adjuster);
        var gbp = new Currency("GBP");

        Assert.Equal(
            new ProblemText("Not the assignee", "Only Adjuster A can do this. You can take over the claim with a reason, or add notes, messages and documents."),
            text.Problem(DomainErrors.NotAssignee(adjuster), en));
        Assert.Equal(
            "That step isn't allowed from InAssessment.",
            text.Problem(DomainErrors.InvalidTransition(ClaimStatus.InAssessment, new HashSet<ClaimAction>()), en).Detail);
        Assert.Equal(
            "That step isn't allowed for a payment that is Cancelled. Confirmed, failed and cancelled payments are final.",
            text.Problem(DomainErrors.PaymentInvalidTransition(PaymentStatus.Cancelled), en).Detail);
        Assert.Equal(
            "Updated by Adjuster A at 10:42 UTC. Review the changes and try again.",
            text.Problem(DomainErrors.StaleVersion(3, adjuster, new DateTimeOffset(2026, 12, 14, 15, 42, 0, TimeSpan.FromHours(5))), en).Detail);
        Assert.Equal(
            "Gross GBP 1,500.00 − excess GBP 250.00 = net GBP 1,250.00. Net exceeds available to pay (GBP 1,000.00). Raise the reserve first.",
            text.Problem(DomainErrors.PaymentExceedsOutstanding(new Money(1500m, gbp), new Money(250m, gbp), new Money(1250m, gbp), new Money(1000m, gbp)), en).Detail);
        Assert.Equal(
            "Give a reason of 10–1000 characters.",
            text.Problem(DomainErrors.ReasonLengthInvalid(new LengthRule(10, 1000), "reason"), en).Detail);
        Assert.Equal(
            new ProblemText("Too many requests", "You have sent too many requests in a short time. Nothing was changed. Wait a moment and try again."),
            text.Problem(ApiErrors.RateLimited(), en));
        Assert.Equal(
            new ProblemText("Request took too long", "The request took too long to finish. It may not have been saved: use Check again before trying anything else."),
            text.Problem(ApiErrors.RequestTimeout(), en));
        Assert.Equal(
            new ProblemText("Claim not found", "No claim has this number."),
            text.Problem(ApiErrors.ClaimNotFoundRouteConstraint(), en));
    }

    [Theory]
    [InlineData("fr-FR")]
    [InlineData("fr")]
    [InlineData("de")]
    [InlineData("en-GB")]
    public void Problem_falls_back_along_the_culture_chain_to_the_neutral_English(string culture)
    {
        var (text, log) = TextResources.CreateApiText();

        var problem = text.Problem(DomainErrors.InvalidTransition(ClaimStatus.Approved, new HashSet<ClaimAction>()), CultureInfo.GetCultureInfo(culture));

        Assert.Equal(new ProblemText("Step not allowed", "That step isn't allowed from Approved."), problem);
        Assert.Empty(log.Entries);
    }

    [Fact]
    public void Problem_uses_the_given_culture_not_the_thread_culture()
    {
        var (text, _) = TextResources.CreateApiText();
        var saved = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de-DE");

            Assert.Equal(
                "Amounts on this claim are in EUR with 2 decimals.",
                text.Problem(DomainErrors.AmountInvalid(new Currency("EUR"), 2), CultureInfo.GetCultureInfo("en")).Detail);
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = saved;
        }
    }

    [Fact]
    public void A_null_culture_means_the_default_language_of_the_request_localization_options()
    {
        var (text, _) = TextResources.CreateApiText();

        Assert.Equal("en", text.DefaultLanguage.Name);
        Assert.Equal("Claim closed", text.Problem(DomainErrors.ClaimClosed(), null).Title);
        Assert.Equal("A value is required.", text.FieldMessage("name", ValidationRules.Required, null));
    }

    [Fact]
    public void RequestCulture_reads_the_request_feature_else_the_default_language()
    {
        var (text, _) = TextResources.CreateApiText();
        var context = new DefaultHttpContext();

        Assert.Equal("en", text.RequestCulture(context).Name);

        context.Features.Set<IRequestCultureFeature>(
            new RequestCultureFeature(new RequestCulture(CultureInfo.InvariantCulture, CultureInfo.GetCultureInfo("fr-FR")), provider: null));

        Assert.Equal("fr-FR", text.RequestCulture(context).Name);
    }

    [Theory]
    [InlineData("followUpDate", "Required", "A follow-up date is required.")]
    [InlineData("documentType", "Required", "Choose a document type.")]
    [InlineData("followUpDate", "Invalid", "This value isn't valid.")]
    [InlineData("pageSize", "Invalid", "This value isn't valid.")]
    [InlineData("text", "TooLong", "This value is too long.")]
    [InlineData("extra", "Unexpected", "This field isn't recognised.")]
    [InlineData("body", "NoSuchRule", "This value isn't valid.")]
    [InlineData("body", "", "This value isn't valid.")]
    public void FieldMessage_reads_the_field_override_else_the_generic_rule_message(string field, string rule, string expected)
    {
        var (text, log) = TextResources.CreateApiText();

        Assert.Equal(expected, text.FieldMessage(field, rule, CultureInfo.GetCultureInfo("fr-FR")));
        Assert.Empty(log.Entries);
    }

    [Fact]
    public void ValidationFailed_carries_the_field_errors_as_tokens_only()
    {
        var error = ApiErrors.ValidationFailed([new FieldError("followUpDate", ValidationRules.Required)]);

        Assert.Equal("VALIDATION_FAILED", error.Code);
        Assert.Empty(error.Args);
        var errors = Assert.IsAssignableFrom<IReadOnlyList<FieldError>>(error.Details[ApiErrors.ErrorsDetail]);
        Assert.Equal([new FieldError("followUpDate", "Required")], errors);
    }

    private static IEnumerable<DomainError> AllApiFactories() =>
    [
        ApiErrors.ValidationFailed([]),
        ApiErrors.IdempotencyKeyRequired(),
        ApiErrors.Unauthenticated(),
        ApiErrors.ManagerOnly(),
        ApiErrors.RouteNotFound(),
        ApiErrors.ClaimNotFoundRouteConstraint(),
        ApiErrors.RequestTooLarge(),
        ApiErrors.IdempotencyKeyReused(),
        ApiErrors.IfMatchRequired(),
        ApiErrors.RateLimited(),
        ApiErrors.InternalError(),
        ApiErrors.RequestTimeout(),
    ];

    private static IEnumerable<DomainError> SampleDomainErrors()
    {
        var actor = new Actor(Guid.NewGuid(), "Priya Fernsby", Role.Adjuster);
        var gbp = new Currency("GBP");
        var money = new Money(10m, gbp);
        var market = new MarketCode("UK");
        var now = DateTimeOffset.UnixEpoch;

        return
        [
            DomainErrors.SignInFailed(),
            DomainErrors.RoleNotPermitted(),
            DomainErrors.NotAssignee(actor),
            DomainErrors.ClaimNotFound(ClaimNumber.Normalize("SIM-0042")),
            DomainErrors.PaymentNotFound(2),
            DomainErrors.DocumentNotFound(),
            DomainErrors.LetterNotFound(),
            DomainErrors.InvalidTransition(ClaimStatus.Lodged, new HashSet<ClaimAction>()),
            DomainErrors.ClaimClosed(),
            DomainErrors.PaymentPending(),
            DomainErrors.IndemnityBeforeApproval(),
            DomainErrors.TakeOverNotAllowed(),
            DomainErrors.PaymentInvalidTransition(PaymentStatus.Requested),
            DomainErrors.PaymentInvalidTransition(PaymentStatus.Failed),
            DomainErrors.StaleVersion(1, actor, now),
            DomainErrors.StaleVersionOwnSend(1, actor, now, 1),
            DomainErrors.DocumentTooLarge(),
            DomainErrors.DocumentTypeNotAllowed(),
            DomainErrors.CoverageOverrideRequired(),
            DomainErrors.IndemnityOutstandingRequired(),
            DomainErrors.PaymentExceedsOutstanding(money, money, money, money),
            DomainErrors.PaymentAmountNotPositive(),
            DomainErrors.PaymentWithinExcess(),
            DomainErrors.PayeeNotAllowed(market),
            DomainErrors.AmountInvalid(gbp, 2),
            DomainErrors.ReserveBelowFloor(money),
            DomainErrors.OutsidePolicyPeriodNotAllowed(),
            DomainErrors.DeclineReasonNotAllowedInMarket(),
            DomainErrors.DeclineDetailsRequired(),
            DomainErrors.OutcomeMismatch(),
            DomainErrors.DuplicateOriginalInvalid(),
            DomainErrors.ReasonLengthInvalid(new LengthRule(10, 1000), "reason"),
            DomainErrors.FollowUpDateInPast(),
            DomainErrors.TextLengthInvalid(new LengthRule(1, 4000), "text"),
            DomainErrors.RecipientNotAllowed(market),
            DomainErrors.RecipientNotAllowedVendor(market),
            DomainErrors.MessageDocumentLimitExceeded(3),
            DomainErrors.RetryTargetInvalid(),
            DomainErrors.ClaimNumberConfirmationRequired(),
        ];
    }

    [Fact]
    public void Every_enum_parameter_of_an_error_factory_is_value_formatted_or_explicitly_excluded()
    {
        var unlisted = new[] { typeof(DomainErrors), typeof(ApiErrors) }
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .Where(m => m.ReturnType == typeof(DomainError))
            .SelectMany(m => m.GetParameters().Select(p => (Method: m.DeclaringType!.Name + "." + m.Name, p.ParameterType)))
            .Where(x => x.ParameterType.IsEnum
                && !EnumArgumentTypes.Contains(x.ParameterType)
                && !NotValueFormatted.ContainsKey(x.ParameterType))
            .Select(x => $"{x.Method}({x.ParameterType.Name})")
            .ToList();

        Assert.True(unlisted.Count == 0, "Enum parameters with no Value.* entries and no stated reason: " + string.Join(", ", unlisted));
    }
}
