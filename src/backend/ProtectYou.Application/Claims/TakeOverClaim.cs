using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Claims;

/// <summary>The input of E30: the reason entered in D-08 (null counts as missing).</summary>
/// <param name="Reason">The reason text.</param>
public sealed record TakeOverInput(string? Reason);

/// <summary>
/// Takes over an open claim assigned to another adjuster (LLD-3.1 T11, E30; SQ-07; FR-42, FR-43, AC-29.x). One call to <see cref="Claim.TakeOver"/> through the
/// <see cref="CommandPipeline"/>; every rule (role, open and assigned to someone else, reason length, new assignee) is the aggregate's.
/// </summary>
/// <param name="pipeline">The command pipeline.</param>
/// <param name="assembler">The claim summary assembler (the describe step).</param>
public sealed class TakeOverClaim(CommandPipeline pipeline, ClaimSummaryAssembler assembler)
{
    /// <summary>Runs the command.</summary>
    /// <param name="envelope">The claim number, key, fingerprint and expected version.</param>
    /// <param name="input">The request body.</param>
    /// <param name="ct">The request token.</param>
    /// <returns>The outcome with the new summary.</returns>
    public Task<CommandOutcome<ClaimSummary>> ExecuteAsync(CommandEnvelope envelope, TakeOverInput input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        ArgumentNullException.ThrowIfNull(input);

        return pipeline.ExecuteVersionedAsync(envelope, new Steps(assembler, input), ct);
    }

    private sealed class Steps(ClaimSummaryAssembler assembler, TakeOverInput input)
        : IVersionedCommandSteps<NoPreparation, ClaimSummary>
    {
        public Task<Result<NoPreparation>> PrepareAsync(LoadedClaim loaded, Actor actor, CancellationToken ct) =>
            Task.FromResult(Result<NoPreparation>.Success(default));

        public Result<ClaimDomainEvent?> Act(LoadedClaim loaded, NoPreparation prepared, Actor actor, CommandContext ctx)
        {
            var result = loaded.Claim.TakeOver(actor, input.Reason, ctx);
            return result.IsSuccess
                ? Result<ClaimDomainEvent?>.Success(result.Value)
                : Result<ClaimDomainEvent?>.Failure(result.Error);
        }

        public Task<ClaimSummary> DescribeAsync(LoadedClaim loaded, Actor actor, DateTimeOffset now, CancellationToken ct) =>
            assembler.AssembleAsync(loaded, actor, now, ct);
    }
}
