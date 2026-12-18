using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Claims;

/// <summary>What E32 asks for (the validated request).</summary>
/// <param name="CostType">The cost type.</param>
/// <param name="NewTotal">The new reserve total as entered.</param>
/// <param name="Reason">The reason entered; null counts as missing in the Domain.</param>
public sealed record SetReserveInput(CostType CostType, string NewTotal, string? Reason);

/// <summary>
/// E32 "set reserve" (SQ-03; FR-49…FR-52, AC-32.x): a versioned command run by <see cref="CommandPipeline"/>. The Domain
/// does the work (<see cref="Claim.SetReserve"/>, the same evaluation as the preview, LD-19); a total equal to the current
/// reserve is the no-change outcome (200, unchanged version, no event, no idempotency record, CP-6).
/// </summary>
/// <param name="pipeline">The command pipeline.</param>
/// <param name="assembler">Builds the response from current state.</param>
public sealed class SetReserve(CommandPipeline pipeline, ClaimSummaryAssembler assembler)
{
    /// <summary>Runs the command.</summary>
    /// <param name="envelope">The envelope (claim number, key, fingerprint, expected version).</param>
    /// <param name="input">The request.</param>
    /// <param name="ct">The request token.</param>
    /// <returns>The pipeline outcome.</returns>
    public Task<CommandOutcome<ClaimSummary>> ExecuteAsync(CommandEnvelope envelope, SetReserveInput input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        ArgumentNullException.ThrowIfNull(input);

        return pipeline.ExecuteVersionedAsync(envelope, new Steps(input, assembler), ct);
    }

    private sealed class Steps(SetReserveInput input, ClaimSummaryAssembler assembler)
        : IVersionedCommandSteps<NoPreparation, ClaimSummary>
    {
        public Task<Result<NoPreparation>> PrepareAsync(LoadedClaim loaded, Actor actor, CancellationToken ct) =>
            Task.FromResult(Result<NoPreparation>.Success(default));

        public Result<ClaimDomainEvent?> Act(LoadedClaim loaded, NoPreparation prepared, Actor actor, CommandContext ctx) =>
            loaded.Claim.SetReserve(actor, input.CostType, input.NewTotal, input.Reason, ctx);

        public Task<ClaimSummary> DescribeAsync(LoadedClaim loaded, Actor actor, DateTimeOffset now, CancellationToken ct) =>
            assembler.AssembleAsync(loaded, actor, now, ct);
    }
}
