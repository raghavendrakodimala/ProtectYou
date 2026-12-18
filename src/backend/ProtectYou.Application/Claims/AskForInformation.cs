using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Claims;

/// <summary>
/// E24 use case (LLD-3.1 T2, INV-07; SQ-12; FR-25, US-17): <c>InAssessment</c> → <c>AwaitingInformation</c> with a
/// reason and a follow-up date. One aggregate call inside the command pipeline (CP-3…CP-8, G-1).
/// </summary>
/// <param name="pipeline">The command pipeline.</param>
/// <param name="assembler">Builds the response from current state (T5.02).</param>
public sealed class AskForInformation(CommandPipeline pipeline, ClaimSummaryAssembler assembler)
{
    /// <summary>Runs the command.</summary>
    /// <param name="envelope">The bound headers and route (versioned).</param>
    /// <param name="reason">The reason entered; null counts as missing in the Domain.</param>
    /// <param name="followUpDate">The follow-up date (the Api has already refused a missing one with 400).</param>
    /// <param name="ct">The request's abort token.</param>
    /// <returns>The outcome with the claim summary.</returns>
    public Task<CommandOutcome<ClaimSummary>> ExecuteAsync(
        CommandEnvelope envelope, string? reason, DateOnly followUpDate, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(envelope);

        return pipeline.ExecuteVersionedAsync(envelope, new Steps(assembler, reason, followUpDate), ct);
    }

    private sealed class Steps(ClaimSummaryAssembler assembler, string? reason, DateOnly followUpDate)
        : IVersionedCommandSteps<NoPreparation, ClaimSummary>
    {
        public Task<Result<NoPreparation>> PrepareAsync(LoadedClaim loaded, Actor actor, CancellationToken ct) =>
            Task.FromResult(Result<NoPreparation>.Success(default));

        public Result<ClaimDomainEvent?> Act(LoadedClaim loaded, NoPreparation prepared, Actor actor, CommandContext ctx)
        {
            var result = loaded.Claim.AskForInformation(actor, reason, followUpDate, ctx);
            return result.IsSuccess
                ? Result<ClaimDomainEvent?>.Success(result.Value)
                : Result<ClaimDomainEvent?>.Failure(result.Error);
        }

        public Task<ClaimSummary> DescribeAsync(LoadedClaim loaded, Actor actor, DateTimeOffset now, CancellationToken ct) =>
            assembler.AssembleAsync(loaded, actor, now, ct);
    }
}
