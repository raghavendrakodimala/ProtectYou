using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Claims;

/// <summary>
/// E36, the cancellation of a waiting payment with a reason (SQ-12, P4; FR-66). The reason rule (10 to 1000
/// characters, <c>REASON_LENGTH_INVALID</c>) is the Domain's.
/// </summary>
/// <param name="pipeline">The command pipeline.</param>
/// <param name="assembler">The summary assembler.</param>
public sealed class CancelPayment(CommandPipeline pipeline, ClaimSummaryAssembler assembler)
{
    /// <summary>Cancels the payment.</summary>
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

        public Result<ClaimDomainEvent?> Act(LoadedClaim loaded, NoPreparation prepared, Actor actor, CommandContext ctx) =>
            loaded.Claim.CancelPayment(actor, paymentNumber, reason, ctx);

        public Task<ClaimSummary> DescribeAsync(LoadedClaim loaded, Actor actor, DateTimeOffset now, CancellationToken ct) =>
            assembler.AssembleAsync(loaded, actor, now, ct);
    }
}
