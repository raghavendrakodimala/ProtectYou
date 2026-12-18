using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Claims;

/// <summary>
/// E43 (Stretch 2): the Claims Manager approves a payment awaiting approval (SQ-10, P5; FR-140). The role and state rules
/// are the Domain's (<c>NOT_PERMITTED_TO_APPROVE</c>, <c>PAYMENT_NOT_AWAITING_APPROVAL</c>).
/// </summary>
/// <param name="pipeline">The command pipeline.</param>
/// <param name="assembler">The summary assembler.</param>
public sealed class ApprovePayment(CommandPipeline pipeline, ClaimSummaryAssembler assembler)
{
    /// <summary>Approves the payment.</summary>
    /// <param name="envelope">The bound request facts (versioned).</param>
    /// <param name="paymentNumber">The per-claim payment number from the route.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The pipeline outcome.</returns>
    public Task<CommandOutcome<ClaimSummary>> ExecuteAsync(CommandEnvelope envelope, int paymentNumber, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(envelope);

        return pipeline.ExecuteVersionedAsync(envelope, new Steps(paymentNumber, assembler), ct);
    }

    private sealed class Steps(int paymentNumber, ClaimSummaryAssembler assembler)
        : IVersionedCommandSteps<NoPreparation, ClaimSummary>
    {
        public Task<Result<NoPreparation>> PrepareAsync(LoadedClaim loaded, Actor actor, CancellationToken ct) =>
            Task.FromResult(Result<NoPreparation>.Success(default));

        public Result<ClaimDomainEvent?> Act(LoadedClaim loaded, NoPreparation prepared, Actor actor, CommandContext ctx)
        {
            var result = loaded.Claim.ApprovePayment(actor, paymentNumber, ctx);
            return result.IsSuccess
                ? Result<ClaimDomainEvent?>.Success(result.Value)
                : Result<ClaimDomainEvent?>.Failure(result.Error);
        }

        public Task<ClaimSummary> DescribeAsync(LoadedClaim loaded, Actor actor, DateTimeOffset now, CancellationToken ct) =>
            assembler.AssembleAsync(loaded, actor, now, ct);
    }
}
