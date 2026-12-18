using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Claims;

/// <summary>
/// E23 pick up (T1; SQ-01; FR-24, AC-16.x): runs the versioned pipeline over <see cref="Claim.PickUp"/> and answers the
/// claim summary (design.md "Pipeline signatures (G-1)", "Use-case shape").
/// </summary>
public sealed class PickUpClaim(CommandPipeline pipeline, ClaimSummaryAssembler assembler)
{
    /// <summary>Picks the claim up for the signed-in adjuster.</summary>
    /// <param name="envelope">The bound claim number, idempotency key, fingerprint and expected version.</param>
    /// <param name="ct">The request token.</param>
    /// <returns>The pipeline outcome carrying the claim summary.</returns>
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
            var picked = loaded.Claim.PickUp(actor, ctx);
            return picked.IsSuccess
                ? Result<ClaimDomainEvent?>.Success(picked.Value)
                : Result<ClaimDomainEvent?>.Failure(picked.Error);
        }

        public Task<ClaimSummary> DescribeAsync(LoadedClaim loaded, Actor actor, DateTimeOffset now, CancellationToken ct) =>
            assembler.AssembleAsync(loaded, actor, now, ct);
    }
}
