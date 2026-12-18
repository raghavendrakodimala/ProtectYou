using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Claims;

/// <summary>
/// E11: the summary of one claim (design.md "Read-port signatures (G-2)", "Read snapshots and transactions" (b); LD-01).
/// The aggregate load and the assembly run in one read-only <c>REPEATABLE READ</c> transaction through
/// <see cref="IReadSnapshot"/>. The assembler opens no transaction itself (R2-1).
/// </summary>
/// <param name="claims">The claim store.</param>
/// <param name="actor">The signed-in staff member.</param>
/// <param name="assembler">The summary assembler.</param>
/// <param name="snapshot">The read snapshot port.</param>
/// <param name="time">The clock.</param>
public sealed class GetClaimSummary(
    IClaimStore claims,
    ICurrentActor actor,
    ClaimSummaryAssembler assembler,
    IReadSnapshot snapshot,
    TimeProvider time)
{
    /// <summary>Reads the summary of the claim with that number.</summary>
    /// <param name="number">The normalized claim number.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The summary, or <c>CLAIM_NOT_FOUND</c> with the number.</returns>
    public Task<Result<ClaimSummary>> ExecuteAsync(ClaimNumber number, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(number);

        var viewer = actor.Actor;
        return snapshot.RunAsync(
            async token =>
            {
                var loaded = await claims.LoadAsync(number, token);
                if (loaded is null)
                {
                    return Result<ClaimSummary>.Failure(DomainErrors.ClaimNotFound(number));
                }

                var summary = await assembler.AssembleAsync(loaded, viewer, time.GetUtcNow(), token);
                return Result<ClaimSummary>.Success(summary);
            },
            ct);
    }
}
