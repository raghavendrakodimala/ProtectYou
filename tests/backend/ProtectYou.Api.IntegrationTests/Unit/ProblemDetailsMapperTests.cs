using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ProtectYou.Api.Common;
using ProtectYou.Api.IntegrationTests.Unit.Text;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.IntegrationTests.Unit;

/// <summary>
/// <c>ProblemDetailsMapper</c>, <c>ValidationProblemRewriter</c> and <c>RouteConstraints</c> (Task T3.02; LLD-2.7 HTTP
/// column and code→status table r8; LLD-2.11 "<c>ProblemDetailsMapper</c> and validation"; HLD-6.2; LLD-H54 H54-2,
/// H54-5). Pure: no host, no database.
/// </summary>
public sealed class ProblemDetailsMapperTests
{
    /// <summary>The business defaults used by the mapper tests: GBP, EUR, INR at 2 and JPY at 0 minor units.</summary>
    internal static readonly IBusinessDefaults Defaults = new FixedDefaults();

    /// <summary>LLD-2.7: every MVP code (and <c>MANAGER_ONLY</c>) with its HTTP status.</summary>
    public static TheoryData<string, int> CodeStatus => new()
    {
        { "VALIDATION_FAILED", 400 },
        { "IDEMPOTENCY_KEY_REQUIRED", 400 },
        { "UNAUTHENTICATED", 401 },
        { "SIGN_IN_FAILED", 401 },
        { "ROLE_NOT_PERMITTED", 403 },
        { "MANAGER_ONLY", 403 },
        { "NOT_ASSIGNEE", 403 },
        { "ROUTE_NOT_FOUND", 404 },
        { "CLAIM_NOT_FOUND", 404 },
        { "PAYMENT_NOT_FOUND", 404 },
        { "DOCUMENT_NOT_FOUND", 404 },
        { "LETTER_NOT_FOUND", 404 },
        { "INVALID_TRANSITION", 409 },
        { "CLAIM_CLOSED", 409 },
        { "PAYMENT_PENDING", 409 },
        { "INDEMNITY_BEFORE_APPROVAL", 409 },
        { "TAKE_OVER_NOT_ALLOWED", 409 },
        { "PAYMENT_INVALID_TRANSITION", 409 },
        { "APPROVAL_REQUIRED", 409 },
        { "PAYMENT_NOT_AWAITING_APPROVAL", 409 },
        { "NOT_PERMITTED_TO_APPROVE", 403 },
        { "REJECT_REASON_REQUIRED", 422 },
        { "STALE_VERSION", 412 },
        { "DOCUMENT_TOO_LARGE", 413 },
        { "REQUEST_TOO_LARGE", 413 },
        { "DOCUMENT_TYPE_NOT_ALLOWED", 415 },
        { "COVERAGE_OVERRIDE_REQUIRED", 422 },
        { "INDEMNITY_OUTSTANDING_REQUIRED", 422 },
        { "PAYMENT_EXCEEDS_OUTSTANDING", 422 },
        { "PAYMENT_AMOUNT_NOT_POSITIVE", 422 },
        { "PAYMENT_WITHIN_EXCESS", 422 },
        { "PAYEE_NOT_ALLOWED", 422 },
        { "AMOUNT_INVALID", 422 },
        { "RESERVE_BELOW_FLOOR", 422 },
        { "OUTSIDE_POLICY_PERIOD_NOT_ALLOWED", 422 },
        { "DECLINE_REASON_NOT_ALLOWED_IN_MARKET", 422 },
        { "DECLINE_DETAILS_REQUIRED", 422 },
        { "OUTCOME_MISMATCH", 422 },
        { "DUPLICATE_ORIGINAL_INVALID", 422 },
        { "REASON_LENGTH_INVALID", 422 },
        { "FOLLOW_UP_DATE_IN_PAST", 422 },
        { "TEXT_LENGTH_INVALID", 422 },
        { "RECIPIENT_NOT_ALLOWED", 422 },
        { "MESSAGE_DOCUMENT_LIMIT_EXCEEDED", 422 },
        { "RETRY_TARGET_INVALID", 422 },
        { "CLAIM_NUMBER_CONFIRMATION_REQUIRED", 422 },
        { "IDEMPOTENCY_KEY_REUSED", 422 },
        { "IF_MATCH_REQUIRED", 428 },
        { "RATE_LIMITED", 429 },
        { "INTERNAL_ERROR", 500 },
        { "REQUEST_TIMEOUT", 504 },
    };

    [Theory]
    [MemberData(nameof(CodeStatus))]
    public void Every_MVP_code_maps_to_its_LLD_2_7_status(string code, int status)
    {
        Assert.Equal(status, ProblemDetailsMapper.StatusFor(code));
    }

    [Fact]
    public void The_table_holds_exactly_the_MVP_codes_and_is_frozen()
    {
        var expected = CodeStatus.Select(row => row.Data.Item1).Order(StringComparer.Ordinal);

        Assert.Equal(expected, ProblemDetailsMapper.StatusCodes.Keys.Order(StringComparer.Ordinal));
        Assert.IsAssignableFrom<System.Collections.Frozen.FrozenDictionary<string, int>>(ProblemDetailsMapper.StatusCodes);
    }

    [Fact]
    public void Every_catalogue_code_that_is_a_response_has_a_status()
    {
        var codes = DomainErrors.Catalogue.Concat(ApiErrors.Catalogue).Where(e => !e.DisplayOnly).Select(e => e.Code).Distinct();

        Assert.All(codes, code => Assert.True(ProblemDetailsMapper.StatusCodes.ContainsKey(code), code));
        Assert.False(ProblemDetailsMapper.StatusCodes.ContainsKey(DomainErrors.RetryIndemnityNotApprovedCode));
    }

    [Fact]
    public void An_unknown_code_is_a_programming_defect()
    {
        var error = Assert.Throws<InvalidOperationException>(() => ProblemDetailsMapper.StatusFor("NOT_A_CODE"));
        Assert.Contains("NOT_A_CODE", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("VALIDATION_FAILED", "https://protectyou.local/problems/validation-failed")]
    [InlineData("CLAIM_NOT_FOUND", "https://protectyou.local/problems/claim-not-found")]
    [InlineData("DECLINE_REASON_NOT_ALLOWED_IN_MARKET", "https://protectyou.local/problems/decline-reason-not-allowed-in-market")]
    [InlineData("INTERNAL_ERROR", "https://protectyou.local/problems/internal-error")]
    public void Type_is_the_kebab_case_problem_uri(string code, string type)
    {
        Assert.Equal(type, ProblemDetailsMapper.TypeFor(code));
    }

    [Fact]
    public void ToProblem_writes_type_title_status_detail_code_and_traceId_from_the_resources()
    {
        var context = new DefaultHttpContext { TraceIdentifier = "fallback-id" };

        var problem = Mapper().ToProblem(DomainErrors.ClaimNotFound(ClaimNumber.Normalize("UK-MOT-000123")), context);

        Assert.Equal("https://protectyou.local/problems/claim-not-found", problem.Type);
        Assert.Equal("Claim not found", problem.Title);
        Assert.Equal(404, problem.Status);
        Assert.Equal("No claim has the number UK-MOT-000123.", problem.Detail);
        Assert.Equal("CLAIM_NOT_FOUND", problem.Extensions["code"]);
        Assert.Null(problem.Instance);
    }

    [Fact]
    public void TraceId_is_the_W3C_trace_id_of_the_current_activity_else_the_trace_identifier()
    {
        var context = new DefaultHttpContext { TraceIdentifier = "fallback-id" };
        var previous = Activity.Current;
        try
        {
            Activity.Current = null;
            Assert.Equal("fallback-id", ProblemDetailsMapper.TraceId(context));

            using var activity = new Activity("probe").SetIdFormat(ActivityIdFormat.W3C).Start();
            var traceId = ProblemDetailsMapper.TraceId(context);
            Assert.Equal(activity.TraceId.ToHexString(), traceId);
            Assert.Matches("^[0-9a-f]{32}$", traceId);
            Assert.NotEqual(activity.Id, traceId);
            Assert.Equal(traceId, Mapper().ToProblem(ApiErrors.InternalError(), context).Extensions["traceId"]);
        }
        finally
        {
            Activity.Current = previous;
        }
    }

    [Fact]
    public void Details_become_wire_extension_members()
    {
        var actor = new Actor(Guid.Parse("11111111-2222-3333-4444-555555555555"), "Adjuster A", Role.Adjuster);
        var gbp = new Currency("GBP");
        var context = new DefaultHttpContext();
        var mapper = Mapper();

        var transition = mapper.ToProblem(
            DomainErrors.InvalidTransition(ClaimStatus.Lodged, new HashSet<ClaimAction> { ClaimAction.PickUp }), context);
        var assignee = mapper.ToProblem(DomainErrors.NotAssignee(actor), context);
        var floor = mapper.ToProblem(DomainErrors.ReserveBelowFloor(new Money(1500m, gbp)), context);

        // The claim `status` detail would duplicate the RFC 9457 `status` member, so the mapper does not write it (the status is in `detail`).
        Assert.Equal("""{"allowedActions":["PickUp"]}""", Serialize(transition, "allowedActions"));
        Assert.Equal("""{"assignee":{"id":"11111111-2222-3333-4444-555555555555","displayName":"Adjuster A"}}""", Serialize(assignee, "assignee"));
        Assert.Equal("""{"floor":{"amount":"1500.00","currency":"GBP"}}""", Serialize(floor, "floor"));
    }

    [Fact]
    public void VALIDATION_FAILED_maps_each_field_rule_to_its_resource_message_without_the_value()
    {
        var error = ApiErrors.ValidationFailed(
        [
            new FieldError("followUpDate", ValidationRules.Required),
            new FieldError("note", ValidationRules.TooLong),
            new FieldError("note", "NoSuchToken"),
            new FieldError("documentType", ValidationRules.Required),
        ]);

        var problem = Assert.IsType<HttpValidationProblemDetails>(Mapper().ToProblem(error, new DefaultHttpContext()));

        Assert.Equal(400, problem.Status);
        Assert.Equal("Invalid request", problem.Title);
        Assert.Equal("The request is incomplete or malformed.", problem.Detail);
        Assert.Equal(["A follow-up date is required."], problem.Errors["followUpDate"]);
        Assert.Equal(["This value is too long.", "This value isn't valid."], problem.Errors["note"]);
        Assert.Equal(["Choose a document type."], problem.Errors["documentType"]);
        Assert.False(problem.Extensions.ContainsKey("errors"));
    }

    [Fact]
    public void Title_and_detail_follow_the_request_culture_feature()
    {
        var context = new DefaultHttpContext();
        context.Features.Set<IRequestCultureFeature>(new RequestCultureFeature(
            new RequestCulture(CultureInfo.InvariantCulture, CultureInfo.GetCultureInfo("fr-FR")), provider: null));

        var problem = Mapper().ToProblem(ApiErrors.RouteNotFound(), context);

        Assert.Equal("Not found", problem.Title);
        Assert.Equal("There is no such address.", problem.Detail);
    }

    [Fact]
    public void The_rewriter_turns_a_framework_validation_problem_into_VALIDATION_FAILED()
    {
        var services = new ServiceCollection().AddSingleton(Mapper()).BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        var framework = new HttpValidationProblemDetails(new Dictionary<string, string[]>
        {
            ["followUpDate"] = [ValidationRules.Required],
            ["note"] = ["The field Note must be a string with a maximum length of 5. secret-value"],
            ["empty"] = [],
        })
        {
            Title = "One or more validation errors occurred.",
            Instance = "/raw/path?secret=1",
        };
        framework.Extensions["traceId"] = "00-full-activity-id-01";

        ValidationProblemRewriter.Customize(new ProblemDetailsContext { HttpContext = context, ProblemDetails = framework });

        Assert.Equal("https://protectyou.local/problems/validation-failed", framework.Type);
        Assert.Equal("Invalid request", framework.Title);
        Assert.Equal(400, framework.Status);
        Assert.Null(framework.Instance);
        Assert.Equal("VALIDATION_FAILED", framework.Extensions["code"]);
        Assert.Equal(context.TraceIdentifier, framework.Extensions["traceId"]);
        Assert.Equal(["A follow-up date is required."], framework.Errors["followUpDate"]);
        Assert.Equal(["This value isn't valid."], framework.Errors["note"]);
        Assert.Equal(["This value isn't valid."], framework.Errors["empty"]);
    }

    [Fact]
    public void The_rewriter_leaves_a_mapped_problem_unchanged_except_for_the_trace_id()
    {
        var context = new DefaultHttpContext { TraceIdentifier = "request-7" };
        var problem = Mapper().ToProblem(ApiErrors.RouteNotFound(), context);
        problem.Extensions["traceId"] = "00-framework-default-01";

        ValidationProblemRewriter.Customize(new ProblemDetailsContext { HttpContext = context, ProblemDetails = problem });

        Assert.Equal("ROUTE_NOT_FOUND", problem.Extensions["code"]);
        Assert.Equal("There is no such address.", problem.Detail);
        Assert.Equal("request-7", problem.Extensions["traceId"]);
    }

    [Theory]
    [InlineData("UK-MOT-000123", true)]
    [InlineData("uk mot 000123", true)]
    [InlineData("A", true)]
    [InlineData("12345678901234567890", true)]
    [InlineData("123456789012345678901", false)]
    [InlineData("UK_MOT_000123", false)]
    [InlineData("UK<script>", false)]
    [InlineData("{assignee}", false)]
    [InlineData("UK'1", false)]
    public void The_claim_number_route_constraint_accepts_only_short_letters_digits_spaces_and_hyphens(string value, bool matches)
    {
        Assert.Equal("{claimNumber:maxlength(20):regex(^[A-Za-z0-9 -]+$)}", RouteConstraints.ClaimNumber);
        var services = new ServiceCollection().AddRouting().BuildServiceProvider();
        var resolver = services.GetRequiredService<IInlineConstraintResolver>();
        var pattern = Microsoft.AspNetCore.Routing.Patterns.RoutePatternFactory.Parse("/api/claims/" + RouteConstraints.ClaimNumber);
        var values = new RouteValueDictionary { ["claimNumber"] = value };

        var policies = pattern.ParameterPolicies["claimNumber"];
        Assert.Equal(2, policies.Count);
        var all = policies.All(p =>
            resolver.ResolveConstraint(p.Content!) is { } constraint
            && constraint.Match(null, null, "claimNumber", values, RouteDirection.IncomingRequest));

        Assert.Equal(matches, all);
    }

    internal static ProblemDetailsMapper Mapper() => new(TextResources.CreateApiText().Text, Defaults);

    private static string Serialize(ProblemDetails problem, params string[] members)
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
        var selected = members.ToDictionary(m => m, m => problem.Extensions[m]);
        return JsonSerializer.Serialize(selected, options);
    }

    private sealed class FixedDefaults : IBusinessDefaults
    {
        public BusinessDefaultsSnapshot Current { get; } = new(
            new CurrencyTable(new Dictionary<string, int> { ["GBP"] = 2, ["EUR"] = 2, ["INR"] = 2, ["JPY"] = 0 }),
            new Dictionary<MarketCode, MarketDefaults>(),
            new LengthRule(10, 1000),
            new LengthRule(1, 4000),
            new LengthRule(1, 4000),
            [],
            ["Photo"],
            ["Pdf"],
            10_485_760,
            3,
            new HashSet<string>(),
            30);
    }
}
