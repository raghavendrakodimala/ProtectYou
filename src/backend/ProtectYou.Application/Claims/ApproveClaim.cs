using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Claims;

/// <summary>What the Api hands <see cref="ApproveClaim"/>: the E26 body (LLD-3.1 T4).</summary>
/// <param name="CoverageOverrideReason">The coverage override reason entered; null or white space counts as missing.</param>
public sealed record ApproveClaimInput(string? CoverageOverrideReason);

/// <summary>
/// T4 approve (E26, SQ-02; FR-27, FR-86): one versioned command through <see cref="CommandPipeline"/>. The Domain decides
/// (<see cref="Claim.Approve"/>: coverage override, INV-09, INV-10, H50); the pipeline writes the audit event, the
/// Approved letter or its <c>NotificationFailed</c> (<see cref="LetterWriter"/>, CP-7), the claim and the idempotency
/// record in one transaction. This class holds no business rule.
/// </summary>
/// <param name="pipeline">The command pipeline.</param>
/// <param name="assembler">The summary assembler (the response).</param>
public sealed class ApproveClaim(CommandPipeline pipeline, ClaimSummaryAssembler assembler)
{
    /// <summary>Runs the command.</summary>
    /// <param name="envelope">The claim number, key, fingerprint and expected version.</param>
    /// <param name="input">The E26 body.</param>
    /// <param name="ct">The request token (honoured up to the domain decision).</param>
    /// <returns>The outcome with the summary.</returns>
    public Task<CommandOutcome<ClaimSummary>> ExecuteAsync(CommandEnvelope envelope, ApproveClaimInput input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        ArgumentNullException.ThrowIfNull(input);

        return pipeline.ExecuteVersionedAsync(envelope, new Steps(assembler, input), ct);
    }

    private sealed class Steps(ClaimSummaryAssembler assembler, ApproveClaimInput input)
        : IVersionedCommandSteps<NoPreparation, ClaimSummary>
    {
        public Task<Result<NoPreparation>> PrepareAsync(LoadedClaim loaded, Actor actor, CancellationToken ct) =>
            Task.FromResult(Result<NoPreparation>.Success(default));

        public Result<ClaimDomainEvent?> Act(LoadedClaim loaded, NoPreparation prepared, Actor actor, CommandContext ctx)
        {
            var result = loaded.Claim.Approve(actor, loaded.Terms, input.CoverageOverrideReason, ctx);
            return result.IsSuccess
                ? Result<ClaimDomainEvent?>.Success(result.Value)
                : Result<ClaimDomainEvent?>.Failure(result.Error);
        }

        public Task<ClaimSummary> DescribeAsync(LoadedClaim loaded, Actor actor, DateTimeOffset now, CancellationToken ct) =>
            assembler.AssembleAsync(loaded, actor, now, ct);
    }
}
