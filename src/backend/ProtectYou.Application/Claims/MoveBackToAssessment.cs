using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Claims;

/// <summary>What the Api hands <see cref="MoveBackToAssessment"/>: the E27 body (LLD-3.1 T5).</summary>
/// <param name="Reason">The reason entered; null counts as missing.</param>
public sealed record MoveBackToAssessmentInput(string? Reason);

/// <summary>
/// T5 back to assessment (E27, SQ-12; FR-28): one versioned command through <see cref="CommandPipeline"/>. The Domain
/// decides (<see cref="Claim.BackToAssessment"/>: reason length, INV-11 <c>PAYMENT_PENDING</c>); it raises no letter, so
/// <see cref="LetterWriter"/> writes nothing for it. This class holds no business rule.
/// </summary>
/// <param name="pipeline">The command pipeline.</param>
/// <param name="assembler">The summary assembler (the response).</param>
public sealed class MoveBackToAssessment(CommandPipeline pipeline, ClaimSummaryAssembler assembler)
{
    /// <summary>Runs the command.</summary>
    /// <param name="envelope">The claim number, key, fingerprint and expected version.</param>
    /// <param name="input">The E27 body.</param>
    /// <param name="ct">The request token (honoured up to the domain decision).</param>
    /// <returns>The outcome with the summary.</returns>
    public Task<CommandOutcome<ClaimSummary>> ExecuteAsync(CommandEnvelope envelope, MoveBackToAssessmentInput input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        ArgumentNullException.ThrowIfNull(input);

        return pipeline.ExecuteVersionedAsync(envelope, new Steps(assembler, input), ct);
    }

    private sealed class Steps(ClaimSummaryAssembler assembler, MoveBackToAssessmentInput input)
        : IVersionedCommandSteps<NoPreparation, ClaimSummary>
    {
        public Task<Result<NoPreparation>> PrepareAsync(LoadedClaim loaded, Actor actor, CancellationToken ct) =>
            Task.FromResult(Result<NoPreparation>.Success(default));

        public Result<ClaimDomainEvent?> Act(LoadedClaim loaded, NoPreparation prepared, Actor actor, CommandContext ctx)
        {
            var result = loaded.Claim.BackToAssessment(actor, input.Reason, ctx);
            return result.IsSuccess
                ? Result<ClaimDomainEvent?>.Success(result.Value)
                : Result<ClaimDomainEvent?>.Failure(result.Error);
        }

        public Task<ClaimSummary> DescribeAsync(LoadedClaim loaded, Actor actor, DateTimeOffset now, CancellationToken ct) =>
            assembler.AssembleAsync(loaded, actor, now, ct);
    }
}
