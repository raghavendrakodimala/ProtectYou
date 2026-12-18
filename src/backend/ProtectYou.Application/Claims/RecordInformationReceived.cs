using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Claims;

/// <summary>
/// E25 use case (LLD-3.1 T3, INV-08; SQ-12; FR-26, US-17): <c>AwaitingInformation</c> → <c>InAssessment</c>; no
/// condition, the follow-up date is kept. One aggregate call inside the command pipeline (CP-3…CP-8, G-1).
/// </summary>
/// <param name="pipeline">The command pipeline.</param>
/// <param name="assembler">Builds the response from current state (T5.02).</param>
public sealed class RecordInformationReceived(CommandPipeline pipeline, ClaimSummaryAssembler assembler)
{
    /// <summary>Runs the command.</summary>
    /// <param name="envelope">The bound headers and route (versioned).</param>
    /// <param name="ct">The request's abort token.</param>
    /// <returns>The outcome with the claim summary.</returns>
    public Task<CommandOutcome<ClaimSummary>> ExecuteAsync(CommandEnvelope envelope, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(envelope);

        return pipeline.ExecuteVersionedAsync(envelope, new Steps(assembler), ct);
    }

    private sealed class Steps(ClaimSummaryAssembler assembler) : IVersionedCommandSteps<NoPreparation, ClaimSummary>
    {
        public Task<Result<NoPreparation>> PrepareAsync(LoadedClaim loaded, Actor actor, CancellationToken ct) =>
            Task.FromResult(Result<NoPreparation>.Success(default));

        public Result<ClaimDomainEvent?> Act(LoadedClaim loaded, NoPreparation prepared, Actor actor, CommandContext ctx)
        {
            var result = loaded.Claim.RecordInformationReceived(actor, ctx);
            return result.IsSuccess
                ? Result<ClaimDomainEvent?>.Success(result.Value)
                : Result<ClaimDomainEvent?>.Failure(result.Error);
        }

        public Task<ClaimSummary> DescribeAsync(LoadedClaim loaded, Actor actor, DateTimeOffset now, CancellationToken ct) =>
            assembler.AssembleAsync(loaded, actor, now, ct);
    }
}
