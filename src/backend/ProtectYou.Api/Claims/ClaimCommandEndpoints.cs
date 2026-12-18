using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;
using ProtectYou.Api.Common;
using ProtectYou.Api.Common.Limits;
using ProtectYou.Api.Common.Text;
using ProtectYou.Application.Claims;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;
using static ProtectYou.Api.Common.CommandEndpointSupport;

namespace ProtectYou.Api.Claims;

/// <summary>
/// The versioned claim command endpoints: pick-up, information, follow-up, approval, reserves, payments, close, reopen and take-over
/// (API contracts "Endpoint catalogue", "Conventions"; CP-1 to CP-9).
/// </summary>
public static class ClaimCommandEndpoints
{
    // The command names the request log carries (they are the log contract; keep the values).
    private const string PickUpCommand = "PickUpClaim";
    private const string AskForInformationCommand = "AskForInformation";
    private const string InformationReceivedCommand = "RecordInformationReceived";
    private const string SetFollowUpDateCommand = "SetFollowUpDate";
    private const string ApproveCommand = "Approve";
    private const string BackToAssessmentCommand = "BackToAssessment";
    private const string SetReserveCommand = "SetReserve";
    private const string RequestPaymentCommand = "RequestPayment";
    private const string SendPaymentCommand = "SendPayment";
    private const string SimulateBankRejectionCommand = "SimulateBankRejection";
    private const string CancelPaymentCommand = "CancelPayment";
    private const string CloseClaimCommand = "CloseClaim";
    private const string ReopenClaimCommand = "ReopenClaim";
    private const string TakeOverClaimCommand = "TakeOverClaim";
    private const string FollowUpDateField = "followUpDate";

    /// <summary>
    /// Maps E23 inside the <c>/api</c> route group with policy <c>commands</c> and <see cref="AuthorizationPolicies.AdjusterOnly"/>.
    /// </summary>
    /// <param name="api">The <c>/api</c> route group.</param>
    /// <returns>The route group.</returns>
    public static RouteGroupBuilder MapClaimCommandEndpoints(this RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);

        api.MapPost($"/claims/{RouteConstraints.ClaimNumber}/pick-up", PickUpAsync)
            .AsAdjusterCommand()
            .Produces<ClaimSummaryDto>(StatusCodes.Status200OK);
        api.MapPost($"/claims/{RouteConstraints.ClaimNumber}/ask-for-information", AskForInformationAsync)
            .AsAdjusterCommand()
            .Produces<ClaimSummaryDto>(StatusCodes.Status200OK);
        api.MapPost($"/claims/{RouteConstraints.ClaimNumber}/information-received", InformationReceivedAsync)
            .AsAdjusterCommand()
            .Produces<ClaimSummaryDto>(StatusCodes.Status200OK);
        api.MapPost($"/claims/{RouteConstraints.ClaimNumber}/follow-up-date", SetFollowUpDateAsync)
            .AsAdjusterCommand()
            .Produces<ClaimSummaryDto>(StatusCodes.Status200OK);
        api.MapPost($"/claims/{RouteConstraints.ClaimNumber}/approve", ApproveAsync)
            .AsAdjusterCommand()
            .Produces<ClaimSummaryDto>(StatusCodes.Status200OK);
        api.MapPost($"/claims/{RouteConstraints.ClaimNumber}/back-to-assessment", BackToAssessmentAsync)
            .AsAdjusterCommand()
            .Produces<ClaimSummaryDto>(StatusCodes.Status200OK);
        api.MapPost($"/claims/{RouteConstraints.ClaimNumber}/reserves/preview", PreviewReserveAsync)
            .AsAdjusterCommand();
        api.MapPost($"/claims/{RouteConstraints.ClaimNumber}/reserves", SetReserveAsync)
            .AsAdjusterCommand()
            .Produces<ClaimSummaryDto>(StatusCodes.Status200OK);
        api.MapPost($"/claims/{RouteConstraints.ClaimNumber}/payments/preview", PreviewPaymentAsync)
            .AsAdjusterCommand();
        api.MapPost($"/claims/{RouteConstraints.ClaimNumber}/payments", RequestPaymentAsync)
            .AsAdjusterCommand()
            .Produces<ClaimSummaryDto>(StatusCodes.Status201Created);
        api.MapPost($"/claims/{RouteConstraints.ClaimNumber}/payments/{{paymentNumber:int}}/send", SendPaymentAsync)
            .AsAdjusterCommand()
            .Produces<ClaimSummaryDto>(StatusCodes.Status200OK);
        api.MapPost($"/claims/{RouteConstraints.ClaimNumber}/payments/{{paymentNumber:int}}/simulate-rejection", SimulateRejectionAsync)
            .AsAdjusterCommand()
            .Produces<ClaimSummaryDto>(StatusCodes.Status200OK);
        api.MapPost($"/claims/{RouteConstraints.ClaimNumber}/payments/{{paymentNumber:int}}/cancel", CancelPaymentAsync)
            .AsAdjusterCommand()
            .Produces<ClaimSummaryDto>(StatusCodes.Status200OK);
        api.MapPost($"/claims/{RouteConstraints.ClaimNumber}/close", CloseAsync)
            .AsAdjusterCommand()
            .Produces<ClaimSummaryDto>(StatusCodes.Status200OK);
        api.MapPost($"/claims/{RouteConstraints.ClaimNumber}/reopen", ReopenAsync)
            .AsAdjusterCommand()
            .Produces<ClaimSummaryDto>(StatusCodes.Status200OK);
        api.MapPost($"/claims/{RouteConstraints.ClaimNumber}/take-over", TakeOverAsync)
            .AsAdjusterCommand()
            .Produces<ClaimSummaryDto>(StatusCodes.Status200OK);
        return api;
    }

    /// <summary>
    /// E23: 200 claim summary with <c>ETag</c>; 400 <c>IDEMPOTENCY_KEY_REQUIRED</c>; 428 <c>IF_MATCH_REQUIRED</c>; 404;
    /// 409 <c>INVALID_TRANSITION</c>; 412 <c>STALE_VERSION</c>; 422 <c>IDEMPOTENCY_KEY_REUSED</c>.
    /// </summary>
    /// <param name="claimNumber">The routed claim number.</param>
    /// <param name="context">The request.</param>
    /// <param name="useCase">The use case.</param>
    /// <param name="mapper">The one <c>ProblemDetails</c> mapper.</param>
    /// <param name="text">The display-text resolver.</param>
    /// <param name="defaults">The business defaults.</param>
    /// <param name="loggers">The logger factory.</param>
    /// <param name="ct">The request's abort token.</param>
    /// <returns>The result.</returns>
    internal static async Task<IResult> PickUpAsync(
        string claimNumber,
        HttpContext context,
        PickUpClaim useCase,
        ProblemDetailsMapper mapper,
        ApiText text,
        IBusinessDefaults defaults,
        ILoggerFactory loggers,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(claimNumber);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(useCase);
        ArgumentNullException.ThrowIfNull(mapper);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(defaults);
        ArgumentNullException.ThrowIfNull(loggers);

        var number = ClaimNumber.Normalize(claimNumber);
        var envelope = BindEnvelope(context, number, versioned: true);
        if (!envelope.IsSuccess)
        {
            return Refuse(envelope.Error, context, mapper);
        }

        var outcome = await useCase.ExecuteAsync(envelope.Value, ct);
        return Respond(outcome, context, mapper, text, defaults, loggers, PickUpCommand, envelope.Value);
    }

    /// <summary>
    /// E24: 200 claim summary with <c>ETag</c>; 400 (missing <c>followUpDate</c>, headers); 403 <c>NOT_ASSIGNEE</c>;
    /// 409; 412; 422 <c>REASON_LENGTH_INVALID</c>, <c>FOLLOW_UP_DATE_IN_PAST</c>; 428.
    /// </summary>
    internal static async Task<IResult> AskForInformationAsync(
        string claimNumber,
        AskForInformationRequest request,
        AskForInformation useCase,
        IOptions<JsonOptions> json,
        ProblemDetailsMapper mapper,
        ApiText text,
        IBusinessDefaults defaults,
        ILoggerFactory loggers,
        HttpContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.FollowUpDate is not { } followUpDate)
        {
            return Refuse(MissingFollowUpDate(), context, mapper);
        }

        var envelope = BindEnvelope(
            context, ClaimNumber.Normalize(claimNumber), versioned: true, BodyBytes(request, json.Value.SerializerOptions));
        if (!envelope.IsSuccess)
        {
            return Refuse(envelope.Error, context, mapper);
        }

        var outcome = await useCase.ExecuteAsync(envelope.Value, request.Reason, followUpDate, ct);
        return Respond(outcome, context, mapper, text, defaults, loggers, AskForInformationCommand, envelope.Value);
    }

    /// <summary>E25: 200 claim summary with <c>ETag</c>; 400 (headers); 403; 409; 412; 428.</summary>
    internal static async Task<IResult> InformationReceivedAsync(
        string claimNumber,
        RecordInformationReceived useCase,
        ProblemDetailsMapper mapper,
        ApiText text,
        IBusinessDefaults defaults,
        ILoggerFactory loggers,
        HttpContext context,
        CancellationToken ct)
    {
        var envelope = BindEnvelope(context, ClaimNumber.Normalize(claimNumber), versioned: true);
        if (!envelope.IsSuccess)
        {
            return Refuse(envelope.Error, context, mapper);
        }

        var outcome = await useCase.ExecuteAsync(envelope.Value, ct);
        return Respond(outcome, context, mapper, text, defaults, loggers, InformationReceivedCommand, envelope.Value);
    }

    /// <summary>
    /// E31: 200 claim summary with <c>ETag</c>; 400 (missing <c>followUpDate</c>, headers); 403; 409; 412; 422
    /// <c>FOLLOW_UP_DATE_IN_PAST</c>; 428.
    /// </summary>
    internal static async Task<IResult> SetFollowUpDateAsync(
        string claimNumber,
        FollowUpDateRequest request,
        SetFollowUpDate useCase,
        IOptions<JsonOptions> json,
        ProblemDetailsMapper mapper,
        ApiText text,
        IBusinessDefaults defaults,
        ILoggerFactory loggers,
        HttpContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.FollowUpDate is not { } followUpDate)
        {
            return Refuse(MissingFollowUpDate(), context, mapper);
        }

        var envelope = BindEnvelope(
            context, ClaimNumber.Normalize(claimNumber), versioned: true, BodyBytes(request, json.Value.SerializerOptions));
        if (!envelope.IsSuccess)
        {
            return Refuse(envelope.Error, context, mapper);
        }

        var outcome = await useCase.ExecuteAsync(envelope.Value, followUpDate, ct);
        return Respond(outcome, context, mapper, text, defaults, loggers, SetFollowUpDateCommand, envelope.Value);
    }

    /// <summary>
    /// E26: 200 claim summary with <c>ETag</c>; 400 (body, headers); 428 without <c>If-Match</c>; 403, 404, 409, 412 and 422
    /// as the Domain and the pipeline refuse.
    /// </summary>
    internal static async Task<IResult> ApproveAsync(
        string claimNumber,
        ApproveRequest request,
        ApproveClaim useCase,
        IOptions<JsonOptions> json,
        ProblemDetailsMapper mapper,
        ApiText text,
        IBusinessDefaults defaults,
        ILoggerFactory loggers,
        HttpContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var envelope = BindEnvelope(
            context, ClaimNumber.Normalize(claimNumber), versioned: true, BodyBytes(request, json.Value.SerializerOptions));
        if (!envelope.IsSuccess)
        {
            return Refuse(envelope.Error, context, mapper);
        }

        var outcome = await useCase.ExecuteAsync(envelope.Value, new ApproveClaimInput(request.CoverageOverrideReason), ct);
        return Respond(outcome, context, mapper, text, defaults, loggers, ApproveCommand, envelope.Value);
    }

    /// <summary>E27: as <see cref="ApproveAsync"/>, with the <see cref="ReasonRequest"/> body.</summary>
    internal static async Task<IResult> BackToAssessmentAsync(
        string claimNumber,
        ReasonRequest request,
        MoveBackToAssessment useCase,
        IOptions<JsonOptions> json,
        ProblemDetailsMapper mapper,
        ApiText text,
        IBusinessDefaults defaults,
        ILoggerFactory loggers,
        HttpContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var envelope = BindEnvelope(
            context, ClaimNumber.Normalize(claimNumber), versioned: true, BodyBytes(request, json.Value.SerializerOptions));
        if (!envelope.IsSuccess)
        {
            return Refuse(envelope.Error, context, mapper);
        }

        var outcome = await useCase.ExecuteAsync(envelope.Value, new MoveBackToAssessmentInput(request.Reason), ct);
        return Respond(outcome, context, mapper, text, defaults, loggers, BackToAssessmentCommand, envelope.Value);
    }

    /// <summary>
    /// E21: 200 <see cref="ReservePreviewDto"/>, no headers needed, nothing saved. 400 <c>VALIDATION_FAILED</c> for a missing
    /// or unknown <c>costType</c> or a missing <c>newTotal</c>; 403 <c>ROLE_NOT_PERMITTED</c> (policy) and <c>NOT_ASSIGNEE</c>;
    /// 404 <c>CLAIM_NOT_FOUND</c>; 409 <c>INVALID_TRANSITION</c>, <c>CLAIM_CLOSED</c>; 422 <c>RESERVE_BELOW_FLOOR</c>,
    /// <c>AMOUNT_INVALID</c> (no 412, no 428).
    /// </summary>
    internal static async Task<Results<Ok<ReservePreviewDto>, ProblemHttpResult>> PreviewReserveAsync(
        string claimNumber,
        ReservePreviewRequest request,
        PreviewReserve previewReserve,
        IBusinessDefaults defaults,
        ProblemDetailsMapper mapper,
        HttpContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(previewReserve);
        ArgumentNullException.ThrowIfNull(defaults);

        var (costType, invalid) = ValidateReserveFields(request.CostType, request.NewTotal);
        if (invalid.Count > 0)
        {
            return TypedResults.Problem(mapper.ToProblem(ApiErrors.ValidationFailed(invalid), context));
        }

        var result = await previewReserve.ExecuteAsync(ClaimNumber.Normalize(claimNumber), costType!.Value, request.NewTotal!, ct);
        return result.IsSuccess
            ? TypedResults.Ok(ReservePreviewDto.From(result.Value, defaults.Current.Currencies))
            : TypedResults.Problem(mapper.ToProblem(result.Error, context));
    }

    /// <summary>
    /// E32: 200 summary with the new <c>ETag</c> (or the unchanged one when the total is the current reserve); a replay of the
    /// same key returns the stored status. Precedence (CP-2): body validation, then <c>Idempotency-Key</c>, then
    /// <c>If-Match</c>. 400, 403, 404, 409, 412, 422 (<c>RESERVE_BELOW_FLOOR</c>, <c>AMOUNT_INVALID</c>,
    /// <c>REASON_LENGTH_INVALID</c>), 428.
    /// </summary>
    internal static async Task<IResult> SetReserveAsync(
        string claimNumber,
        SetReserveRequest request,
        SetReserve setReserve,
        IOptions<JsonOptions> json,
        ProblemDetailsMapper mapper,
        ApiText text,
        IBusinessDefaults defaults,
        ILoggerFactory loggers,
        HttpContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(setReserve);

        var (costType, invalid) = ValidateReserveFields(request.CostType, request.NewTotal);
        if (invalid.Count > 0)
        {
            return Refuse(ApiErrors.ValidationFailed(invalid), context, mapper);
        }

        var envelope = BindEnvelope(
            context, ClaimNumber.Normalize(claimNumber), versioned: true, BodyBytes(request, json.Value.SerializerOptions));
        if (!envelope.IsSuccess)
        {
            return Refuse(envelope.Error, context, mapper);
        }

        var outcome = await setReserve.ExecuteAsync(
            envelope.Value, new SetReserveInput(costType!.Value, request.NewTotal!, request.Reason), ct);
        return Respond(outcome, context, mapper, text, defaults, loggers, SetReserveCommand, envelope.Value);
    }

    private static (CostType? CostType, List<FieldError> Invalid) ValidateReserveFields(string? costTypeName, string? newTotal)
    {
        List<FieldError> invalid = [];
        CostType? costType = null;
        if (costTypeName is null)
        {
            invalid.Add(new FieldError("costType", ValidationRules.Required));
        }
        else if (RequestEnums.TryParse<CostType>(costTypeName) is { } parsed)
        {
            costType = parsed;
        }
        else
        {
            invalid.Add(new FieldError("costType", ValidationRules.Invalid));
        }

        if (newTotal is null)
        {
            invalid.Add(new FieldError("newTotal", ValidationRules.Required));
        }

        return (costType, invalid);
    }

    /// <summary>
    /// E22: 200 <see cref="PaymentPreviewDto"/>; 400 for a body that does not bind or a wrong member; 404
    /// <c>CLAIM_NOT_FOUND</c>; the domain refusals of <c>PreviewPayment</c> (403, 409, 422). Saves nothing and takes no
    /// headers (SQ-04, SA-06).
    /// </summary>
    internal static async Task<Results<Ok<PaymentPreviewDto>, ProblemHttpResult>> PreviewPaymentAsync(
        string claimNumber,
        PaymentRequest request,
        PreviewPayment useCase,
        IBusinessDefaults defaults,
        ProblemDetailsMapper mapper,
        HttpContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(useCase);
        ArgumentNullException.ThrowIfNull(defaults);

        var instruction = PaymentRequestMapping.ToInstruction(request);
        if (!instruction.IsSuccess)
        {
            return TypedResults.Problem(mapper.ToProblem(instruction.Error, context));
        }

        var result = await useCase.ExecuteAsync(ClaimNumber.Normalize(claimNumber), instruction.Value, ct);
        return result.IsSuccess
            ? TypedResults.Ok(PaymentPreviewDto.From(result.Value, defaults.Current.Currencies))
            : TypedResults.Problem(mapper.ToProblem(result.Error, context));
    }

    /// <summary>
    /// E33: 201 claim summary with <c>ETag</c> and <c>Location: /api/claims/{claimNumber}/payments/{n}</c> (also on a
    /// replay); 400 for a wrong body member or header (body first, then <c>Idempotency-Key</c>, then <c>If-Match</c>); 412,
    /// 422 and the other refusals through <see cref="CommandResults"/> (CP-9).
    /// </summary>
    internal static async Task<IResult> RequestPaymentAsync(
        string claimNumber,
        PaymentRequest request,
        RequestPayment useCase,
        IOptions<JsonOptions> json,
        ProblemDetailsMapper mapper,
        ApiText text,
        IBusinessDefaults defaults,
        ILoggerFactory loggers,
        HttpContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(useCase);

        var instruction = PaymentRequestMapping.ToInstruction(request);
        if (!instruction.IsSuccess)
        {
            return Refuse(instruction.Error, context, mapper);
        }

        var envelope = BindEnvelope(
            context, ClaimNumber.Normalize(claimNumber), versioned: true, BodyBytes(request, json.Value.SerializerOptions));
        if (!envelope.IsSuccess)
        {
            return Refuse(envelope.Error, context, mapper);
        }

        var number = envelope.Value.ClaimNumber;
        var outcome = await useCase.ExecuteAsync(envelope.Value, instruction.Value, ct);
        return Respond(
            outcome, context, mapper, text, defaults, loggers, RequestPaymentCommand, envelope.Value,
            PaymentLocation(number));
    }

    /// <summary>E34: 200 summary with the new <c>ETag</c>, or the refusal; a repeat send of a confirmed payment is a no-change 200.</summary>
    internal static async Task<IResult> SendPaymentAsync(
        string claimNumber,
        int paymentNumber,
        SendPayment useCase,
        ProblemDetailsMapper mapper,
        ApiText text,
        IBusinessDefaults defaults,
        ILoggerFactory loggers,
        HttpContext context,
        CancellationToken ct)
    {
        var envelope = BindEnvelope(context, ClaimNumber.Normalize(claimNumber), versioned: true, paymentNumber: paymentNumber);
        if (!envelope.IsSuccess)
        {
            return Refuse(envelope.Error, context, mapper);
        }

        var outcome = await useCase.ExecuteAsync(envelope.Value, paymentNumber, ct);
        return Respond(outcome, context, mapper, text, defaults, loggers, SendPaymentCommand, envelope.Value);
    }

    /// <summary>E35: 200 summary with the new <c>ETag</c>, or the refusal.</summary>
    internal static async Task<IResult> SimulateRejectionAsync(
        string claimNumber,
        int paymentNumber,
        SimulateBankRejection useCase,
        ProblemDetailsMapper mapper,
        ApiText text,
        IBusinessDefaults defaults,
        ILoggerFactory loggers,
        HttpContext context,
        CancellationToken ct)
    {
        var envelope = BindEnvelope(context, ClaimNumber.Normalize(claimNumber), versioned: true, paymentNumber: paymentNumber);
        if (!envelope.IsSuccess)
        {
            return Refuse(envelope.Error, context, mapper);
        }

        var outcome = await useCase.ExecuteAsync(envelope.Value, paymentNumber, ct);
        return Respond(outcome, context, mapper, text, defaults, loggers, SimulateBankRejectionCommand, envelope.Value);
    }

    /// <summary>E36: 200 summary with the new <c>ETag</c>, or the refusal (a missing or short reason is 422 <c>REASON_LENGTH_INVALID</c>).</summary>
    internal static async Task<IResult> CancelPaymentAsync(
        string claimNumber,
        int paymentNumber,
        ReasonRequest request,
        CancelPayment useCase,
        IOptions<JsonOptions> json,
        ProblemDetailsMapper mapper,
        ApiText text,
        IBusinessDefaults defaults,
        ILoggerFactory loggers,
        HttpContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var envelope = BindEnvelope(
            context, ClaimNumber.Normalize(claimNumber), versioned: true, BodyBytes(request, json.Value.SerializerOptions),
            paymentNumber);
        if (!envelope.IsSuccess)
        {
            return Refuse(envelope.Error, context, mapper);
        }

        var outcome = await useCase.ExecuteAsync(envelope.Value, paymentNumber, request.Reason, ct);
        return Respond(outcome, context, mapper, text, defaults, loggers, CancelPaymentCommand, envelope.Value);
    }

    /// <summary>
    /// E28: 200 <see cref="ClaimSummaryDto"/> with <c>ETag</c>; 400 <c>VALIDATION_FAILED</c> (unknown <c>outcome</c>, malformed
    /// body, key or <c>If-Match</c>), 428, 412, 403, 409 and 422 per the catalogue. Precedence: body, outcome, key,
    /// <c>If-Match</c>.
    /// </summary>
    internal static async Task<IResult> CloseAsync(
        string claimNumber,
        CloseRequestDto body,
        CloseClaim useCase,
        IOptions<JsonOptions> json,
        ProblemDetailsMapper mapper,
        ApiText text,
        IBusinessDefaults defaults,
        ILoggerFactory loggers,
        HttpContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(useCase);

        var outcome = ParseClosureOutcome(body.Outcome);
        if (!outcome.IsSuccess)
        {
            return Refuse(outcome.Error, context, mapper);
        }

        var envelope = BindEnvelope(
            context, ClaimNumber.Normalize(claimNumber), versioned: true, BodyBytes(body, json.Value.SerializerOptions));
        if (!envelope.IsSuccess)
        {
            return Refuse(envelope.Error, context, mapper);
        }

        var request = new CloseRequest(outcome.Value, body.DeclineReason, body.CustomerExplanation, body.Text, body.OriginalClaimNumber);
        var result = await useCase.ExecuteAsync(envelope.Value, request, ct);
        return Respond(result, context, mapper, text, defaults, loggers, CloseClaimCommand, envelope.Value);
    }

    /// <summary>Maps the outcome name to the enum: defined names only, case-sensitive, never a number (SAR-4-02).</summary>
    private static Result<ClosureOutcome> ParseClosureOutcome(string? name)
    {
        if (name is null)
        {
            return Result<ClosureOutcome>.Failure(
                ApiErrors.ValidationFailed([new FieldError("outcome", ValidationRules.Required)]));
        }

        return RequestEnums.TryParse<ClosureOutcome>(name) is { } parsed
            ? Result<ClosureOutcome>.Success(parsed)
            : Result<ClosureOutcome>.Failure(
                ApiErrors.ValidationFailed([new FieldError("outcome", ValidationRules.Invalid)]));
    }

    /// <summary>
    /// E29: 200 claim summary with <c>ETag</c>; 400 for a body that does not bind, a missing or bad key; 403
    /// <c>ROLE_NOT_PERMITTED</c>; 409 <c>INVALID_TRANSITION</c>; 412 <c>STALE_VERSION</c>; 422 <c>REASON_LENGTH_INVALID</c>;
    /// 428 <c>IF_MATCH_REQUIRED</c>.
    /// </summary>
    internal static async Task<IResult> ReopenAsync(
        string claimNumber,
        ReasonRequest request,
        ReopenClaim useCase,
        IOptions<JsonOptions> json,
        ProblemDetailsMapper mapper,
        ApiText text,
        IBusinessDefaults defaults,
        ILoggerFactory loggers,
        HttpContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(useCase);

        var envelope = BindEnvelope(
            context, ClaimNumber.Normalize(claimNumber), versioned: true, BodyBytes(request, json.Value.SerializerOptions));
        if (!envelope.IsSuccess)
        {
            return Refuse(envelope.Error, context, mapper);
        }

        var outcome = await useCase.ExecuteAsync(envelope.Value, new ReopenInput(request.Reason), ct);
        return Respond(outcome, context, mapper, text, defaults, loggers, ReopenClaimCommand, envelope.Value);
    }

    /// <summary>
    /// E30: as E29, with 403 <c>ROLE_NOT_PERMITTED</c> and 409 <c>TAKE_OVER_NOT_ALLOWED</c> (closed, unassigned or already
    /// the caller's claim). A non-assignee may call it (AUTH-403-ASSIGNEE).
    /// </summary>
    internal static async Task<IResult> TakeOverAsync(
        string claimNumber,
        ReasonRequest request,
        TakeOverClaim useCase,
        IOptions<JsonOptions> json,
        ProblemDetailsMapper mapper,
        ApiText text,
        IBusinessDefaults defaults,
        ILoggerFactory loggers,
        HttpContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(useCase);

        var envelope = BindEnvelope(
            context, ClaimNumber.Normalize(claimNumber), versioned: true, BodyBytes(request, json.Value.SerializerOptions));
        if (!envelope.IsSuccess)
        {
            return Refuse(envelope.Error, context, mapper);
        }

        var outcome = await useCase.ExecuteAsync(envelope.Value, new TakeOverInput(request.Reason), ct);
        return Respond(outcome, context, mapper, text, defaults, loggers, TakeOverClaimCommand, envelope.Value);
    }

    /// <summary>The <c>Location</c> of a created payment: <c>/api/claims/{claimNumber}/payments/{n}</c>.</summary>
    /// <param name="number">The claim number.</param>
    /// <returns>The location builder.</returns>
    internal static Func<CreatedResource, string> PaymentLocation(ClaimNumber number) =>
        resource => string.Create(
            CultureInfo.InvariantCulture, $"{ApiRouteGroup.Prefix}/claims/{number.Value}/payments/{resource.Reference}");

    /// <summary>The one claim-summary response path: projects the outcome and maps it through <see cref="CommandResults"/>.</summary>
    /// <param name="outcome">The pipeline outcome.</param>
    /// <param name="context">The request.</param>
    /// <param name="mapper">The error mapper.</param>
    /// <param name="text">The display-text resolver.</param>
    /// <param name="defaults">The business defaults.</param>
    /// <param name="loggers">The logger factory.</param>
    /// <param name="command">The command name, for the log.</param>
    /// <param name="envelope">The envelope the pipeline ran with.</param>
    /// <param name="locationFor">The <c>Location</c> of a created resource, or null when the command creates none.</param>
    /// <returns>The result.</returns>
    internal static IResult Respond(
        CommandOutcome<ClaimSummary> outcome,
        HttpContext context,
        ProblemDetailsMapper mapper,
        ApiText text,
        IBusinessDefaults defaults,
        ILoggerFactory loggers,
        string command,
        CommandEnvelope envelope,
        Func<CreatedResource, string>? locationFor = null) =>
        CommandResults.Map(
            ToDto(outcome, context, text, defaults), context, mapper, loggers.CreateLogger(typeof(ClaimCommandEndpoints)),
            command, envelope, locationFor);

    private static DomainError MissingFollowUpDate() =>
        ApiErrors.ValidationFailed([new FieldError(FollowUpDateField, ValidationRules.Required)]);

    /// <summary>The one claim-summary outcome projection (read record to wire record) shared by every versioned command.</summary>
    /// <param name="outcome">The pipeline outcome.</param>
    /// <param name="context">The request (for the response culture).</param>
    /// <param name="text">The display-text resolver.</param>
    /// <param name="defaults">The business defaults.</param>
    /// <returns>The outcome carrying the wire record.</returns>
    internal static CommandOutcome<ClaimSummaryDto> ToDto(
        CommandOutcome<ClaimSummary> outcome, HttpContext context, ApiText text, IBusinessDefaults defaults) =>
        outcome.Project(summary => ClaimSummaryDto.From(summary, defaults.Current.Currencies, text, text.RequestCulture(context)));
}
