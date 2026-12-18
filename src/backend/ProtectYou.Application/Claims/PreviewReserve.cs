using ProtectYou.Application.Common;
using ProtectYou.Application.Identity;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Claims;

/// <summary>
/// E21 "preview a new reserve total" (SQ-03, LD-06, LD-19; FR-50, FR-52): loads the claim, builds the command context and
/// asks <see cref="Claim.PreviewReserve"/>, which runs the same evaluation and guards as <c>SetReserve</c>. It is not a
/// command: no idempotency key, no <c>If-Match</c>, no unit of work, nothing saved and no version bump (CP-3…CP-8 do not
/// apply), so it does not run through <see cref="CommandPipeline"/>.
/// </summary>
/// <param name="currentActor">The signed-in staff member.</param>
/// <param name="claims">The claim store.</param>
/// <param name="users">The user directory (the claim's assignee, for the assignee guard).</param>
/// <param name="defaults">The business defaults.</param>
/// <param name="time">The clock.</param>
public sealed class PreviewReserve(
    ICurrentActor currentActor,
    IClaimStore claims,
    IUserDirectory users,
    IBusinessDefaults defaults,
    TimeProvider time)
{
    /// <summary>Evaluates a new reserve total for one cost type.</summary>
    /// <param name="number">The normalized claim number.</param>
    /// <param name="type">The cost type.</param>
    /// <param name="newTotal">The new total as entered (parsed by the Domain, LD-29).</param>
    /// <param name="ct">The request token.</param>
    /// <returns>The figures, or the refusal (<c>CLAIM_NOT_FOUND</c> and every Domain refusal of the reserve guards).</returns>
    public async Task<Result<ReservePreview>> ExecuteAsync(ClaimNumber number, CostType type, string newTotal, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(number);
        ArgumentNullException.ThrowIfNull(newTotal);

        var actor = currentActor.Actor;
        var loaded = await claims.LoadAsync(number, ct);
        if (loaded is null)
        {
            return Result<ReservePreview>.Failure(DomainErrors.ClaimNotFound(number));
        }

        var claim = loaded.Claim;
        var now = time.GetUtcNow();
        var snapshot = defaults.Current;
        var ctx = new CommandContext(
            now, BusinessCalendar.Today(now, snapshot.Markets[claim.Market]), snapshot, await ResolveAssigneeAsync(claim, actor, ct));
        return claim.PreviewReserve(actor, type, newTotal, ctx);
    }

    private async Task<Actor?> ResolveAssigneeAsync(Claim claim, Actor actor, CancellationToken ct)
    {
        if (claim.AssigneeId is not { } assigneeId)
        {
            return null;
        }

        return assigneeId == actor.UserId
            ? actor
            : await users.FindActorAsync(assigneeId, ct)
                ?? throw new InvalidOperationException("The claim's assignee is not a known user.");
    }
}
