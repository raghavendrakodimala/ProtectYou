using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Claims;

/// <summary>The input of E29: the reason entered in D-07 (null counts as missing).</summary>
/// <param name="Reason">The reason text.</param>
public sealed record ReopenInput(string? Reason);

/// <summary>
/// Reopens a closed claim (LLD-3.1 T10, E29; SQ-06; FR-35, AC-24.x). One call to <see cref="Claim.Reopen"/> through the
/// <see cref="CommandPipeline"/>; every rule (role, status, reason length, new assignee, reopen count) is the aggregate's.
/// </summary>
/// <param name="pipeline">The command pipeline.</param>
/// <param name="assembler">The claim summary assembler (the describe step).</param>
public sealed class ReopenClaim(CommandPipeline pipeline, ClaimSummaryAssembler assembler)
{
    /// <summary>Runs the command.</summary>
    /// <param name="envelope">The claim number, key, fingerprint and expected version.</param>
    /// <param name="input">The request body.</param>
    /// <param name="ct">The request token.</param>
    /// <returns>The outcome with the new summary.</returns>
    public Task<CommandOutcome<ClaimSummary>> ExecuteAsync(CommandEnvelope envelope, ReopenInput input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        ArgumentNullException.ThrowIfNull(input);

        return pipeline.ExecuteVersionedAsync(envelope, new Steps(assembler, input), ct);
    }

    private sealed class Steps(ClaimSummaryAssembler assembler, ReopenInput input)
        : IVersionedCommandSteps<NoPreparation, ClaimSummary>
    {
        public Task<Result<NoPreparation>> PrepareAsync(LoadedClaim loaded, Actor actor, CancellationToken ct) =>
            Task.FromResult(Result<NoPreparation>.Success(default));

        public Result<ClaimDomainEvent?> Act(LoadedClaim loaded, NoPreparation prepared, Actor actor, CommandContext ctx)
        {
            var result = loaded.Claim.Reopen(actor, input.Reason, ctx);
            return result.IsSuccess
                ? Result<ClaimDomainEvent?>.Success(result.Value)
                : Result<ClaimDomainEvent?>.Failure(result.Error);
        }

        public Task<ClaimSummary> DescribeAsync(LoadedClaim loaded, Actor actor, DateTimeOffset now, CancellationToken ct) =>
            assembler.AssembleAsync(loaded, actor, now, ct);
    }
}
