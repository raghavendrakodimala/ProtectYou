using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Claims;

/// <summary>
/// E44 (Stretch 2): the Claims Manager rejects a payment awaiting approval with a reason (SQ-10, P6; FR-140). The reason
/// rule (<c>REJECT_REASON_REQUIRED</c>) is the Domain's.
/// </summary>
/// <param name="pipeline">The command pipeline.</param>
/// <param name="assembler">The summary assembler.</param>
public sealed class RejectPayment(CommandPipeline pipeline, ClaimSummaryAssembler assembler)
{
    /// <summary>Rejects the payment.</summary>
    /// <param name="envelope">The bound request facts (versioned).</param>
    /// <param name="paymentNumber">The per-claim payment number from the route.</param>
    /// <param name="reason">The reason as entered; null counts as missing.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The pipeline outcome.</returns>
    public Task<CommandOutcome<ClaimSummary>> ExecuteAsync(
        CommandEnvelope envelope, int paymentNumber, string? reason, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(envelope);

        return pipeline.ExecuteVersionedAsync(envelope, new Steps(paymentNumber, reason, assembler), ct);
    }

    private sealed class Steps(int paymentNumber, string? reason, ClaimSummaryAssembler assembler)
        : IVersionedCommandSteps<NoPreparation, ClaimSummary>
    {
        public Task<Result<NoPreparation>> PrepareAsync(LoadedClaim loaded, Actor actor, CancellationToken ct) =>
            Task.FromResult(Result<NoPreparation>.Success(default));

        public Result<ClaimDomainEvent?> Act(LoadedClaim loaded, NoPreparation prepared, Actor actor, CommandContext ctx)
        {
            var result = loaded.Claim.RejectPayment(actor, paymentNumber, reason, ctx);
            return result.IsSuccess
                ? Result<ClaimDomainEvent?>.Success(result.Value)
                : Result<ClaimDomainEvent?>.Failure(result.Error);
        }

        public Task<ClaimSummary> DescribeAsync(LoadedClaim loaded, Actor actor, DateTimeOffset now, CancellationToken ct) =>
            assembler.AssembleAsync(loaded, actor, now, ct);
    }
}
