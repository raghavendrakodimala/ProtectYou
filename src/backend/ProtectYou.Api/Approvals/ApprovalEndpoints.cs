using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;
using ProtectYou.Api.Claims;
using ProtectYou.Api.Common;
using ProtectYou.Api.Common.Limits;
using ProtectYou.Api.Common.Text;
using ProtectYou.Application.Approvals;
using ProtectYou.Application.Claims;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;

namespace ProtectYou.Api.Approvals;

/// <summary>
/// The Stretch 2 payment approval endpoints (API contracts "Endpoint catalogue" E42 to E44; FR-139…FR-141; SQ-10),
/// Claims Manager only. E42 lists the payments awaiting approval (policy <c>reads</c>); E43 and E44 approve and reject
/// one (versioned commands, policy <c>commands</c>). An adjuster on E42 gets 403 <c>MANAGER_ONLY</c>, on E43 and E44 403
/// <c>NOT_PERMITTED_TO_APPROVE</c> (<see cref="ApprovalDecisionMetadata"/>, from the authorization handler).
/// </summary>
public static class ApprovalEndpoints
{
    /// <summary>Maps E42 to E44 onto the <c>/api</c> route group.</summary>
    /// <param name="api">The <c>/api</c> route group.</param>
    /// <returns>The route group.</returns>
    public static RouteGroupBuilder MapApprovalEndpoints(this RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);

        api.MapGet("/approvals", GetQueueAsync)
            .RequireAuthorization(AuthorizationPolicies.ManagerOnly)
            .RequireRateLimiting(RateLimitPolicies.Reads)
            .Produces<PageDto<ApprovalRowDto>>(StatusCodes.Status200OK);
        api.MapPost($"/approvals/{RouteConstraints.ClaimNumber}/{{paymentNumber:int}}/approve", ApproveAsync)
            .RequireAuthorization(AuthorizationPolicies.ManagerOnly)
            .RequireRateLimiting(RateLimitPolicies.Commands)
            .WithMetadata(ApprovalDecisionMetadata.Instance)
            .Produces<ClaimSummaryDto>(StatusCodes.Status200OK);
        api.MapPost($"/approvals/{RouteConstraints.ClaimNumber}/{{paymentNumber:int}}/reject", RejectAsync)
            .RequireAuthorization(AuthorizationPolicies.ManagerOnly)
            .RequireRateLimiting(RateLimitPolicies.Commands)
            .WithMetadata(ApprovalDecisionMetadata.Instance)
            .Produces<ClaimSummaryDto>(StatusCodes.Status200OK);
        return api;
    }

    /// <summary>E42: 200 <c>PageDto&lt;ApprovalRowDto&gt;</c>, oldest request first; 400 <c>VALIDATION_FAILED</c> for a bad <c>market</c>, <c>page</c> or <c>pageSize</c>; 403 <c>MANAGER_ONLY</c>.</summary>
    internal static async Task<Results<Ok<PageDto<ApprovalRowDto>>, ProblemHttpResult>> GetQueueAsync(
        string? market,
        string? page,
        string? pageSize,
        IApprovalQueueQueries queries,
        IBusinessDefaults defaults,
        ProblemDetailsMapper mapper,
        HttpContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(queries);
        ArgumentNullException.ThrowIfNull(defaults);
        ArgumentNullException.ThrowIfNull(mapper);
        ArgumentNullException.ThrowIfNull(context);

        List<FieldError> errors = [];
        var parsedMarket = Caseload.CaseloadQueryParser.Market(market, defaults.Current, errors);
        var (pageNumber, size) = Caseload.CaseloadQueryParser.Paging(page, pageSize, errors);
        if (errors.Count > 0)
        {
            return TypedResults.Problem(mapper.ToProblem(ApiErrors.ValidationFailed(errors), context));
        }

        var result = await queries.GetAsync(parsedMarket, pageNumber, size, ct);
        var currencies = defaults.Current.Currencies;
        return TypedResults.Ok(PageDto<ApprovalRowDto>.From(result, row => ApprovalRowDto.From(row, currencies), currencies));
    }

    /// <summary>
    /// E43: 200 claim summary with the new <c>ETag</c>; 400 (headers); 403 <c>NOT_PERMITTED_TO_APPROVE</c>; 404; 409
    /// <c>PAYMENT_NOT_AWAITING_APPROVAL</c>, <c>CLAIM_CLOSED</c>; 412; 428.
    /// </summary>
    internal static async Task<IResult> ApproveAsync(
        string claimNumber,
        int paymentNumber,
        ApprovePayment useCase,
        ProblemDetailsMapper mapper,
        ApiText text,
        IBusinessDefaults defaults,
        ILoggerFactory loggers,
        HttpContext context,
        CancellationToken ct)
    {
        var envelope = CommandEndpointSupport.BindEnvelope(
            context, ClaimNumber.Normalize(claimNumber), versioned: true, paymentNumber: paymentNumber);
        if (!envelope.IsSuccess)
        {
            return CommandEndpointSupport.Refuse(envelope.Error, context, mapper);
        }

        var outcome = await useCase.ExecuteAsync(envelope.Value, paymentNumber, ct);
        return ClaimCommandEndpoints.Respond(outcome, context, mapper, text, defaults, loggers, nameof(ApprovePayment), envelope.Value);
    }

    /// <summary>E44: as E43, and 422 <c>REJECT_REASON_REQUIRED</c> for a missing or out-of-range reason.</summary>
    internal static async Task<IResult> RejectAsync(
        string claimNumber,
        int paymentNumber,
        ReasonRequest request,
        RejectPayment useCase,
        IOptions<JsonOptions> json,
        ProblemDetailsMapper mapper,
        ApiText text,
        IBusinessDefaults defaults,
        ILoggerFactory loggers,
        HttpContext context,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var envelope = CommandEndpointSupport.BindEnvelope(
            context, ClaimNumber.Normalize(claimNumber), versioned: true, CommandEndpointSupport.BodyBytes(request, json.Value.SerializerOptions),
            paymentNumber);
        if (!envelope.IsSuccess)
        {
            return CommandEndpointSupport.Refuse(envelope.Error, context, mapper);
        }

        var outcome = await useCase.ExecuteAsync(envelope.Value, paymentNumber, request.Reason, ct);
        return ClaimCommandEndpoints.Respond(outcome, context, mapper, text, defaults, loggers, nameof(RejectPayment), envelope.Value);
    }
}

/// <summary>
/// Endpoint metadata of E43 and E44: a signed-in non-Manager who fails <c>ManagerOnly</c> there is answered with
/// <c>NOT_PERMITTED_TO_APPROVE</c> rather than <c>MANAGER_ONLY</c> (design.md LLD-2.7, EC-54).
/// </summary>
public sealed class ApprovalDecisionMetadata
{
    private ApprovalDecisionMetadata()
    {
    }

    /// <summary>The one instance.</summary>
    public static ApprovalDecisionMetadata Instance { get; } = new();
}
