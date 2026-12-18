using ProtectYou.Application.Common;
using ProtectYou.Application.Identity;
using ProtectYou.Application.Reference;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Claims;

/// <summary>
/// E22: previews a payment request (SQ-04, LD-19, SA-06). CP-1, CP-4 and CP-6 only: no unit of work, no idempotency
/// store, no key or <c>If-Match</c>; the same aggregate evaluation as <see cref="RequestPayment"/>, and nothing is saved.
/// </summary>
/// <param name="claims">The claim store.</param>
/// <param name="currentActor">The signed-in staff member.</param>
/// <param name="users">The user directory (the assignee, for the <c>NOT_ASSIGNEE</c> refusal).</param>
/// <param name="reference">The reference data (repairer and vendor payees).</param>
/// <param name="defaults">The business defaults.</param>
/// <param name="time">The clock.</param>
public sealed class PreviewPayment(
    IClaimStore claims,
    ICurrentActor currentActor,
    IUserDirectory users,
    IReferenceData reference,
    IBusinessDefaults defaults,
    TimeProvider time)
{
    /// <summary>Loads the claim, builds the payee and previews the payment.</summary>
    /// <param name="number">The claim number.</param>
    /// <param name="instruction">What is asked to pay.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The figures the request would record, or the refusal (<c>CLAIM_NOT_FOUND</c> or a domain refusal).</returns>
    public async Task<Result<PaymentPreview>> ExecuteAsync(ClaimNumber number, PaymentInstruction instruction, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(number);
        ArgumentNullException.ThrowIfNull(instruction);

        var actor = currentActor.Actor;
        var loaded = await claims.LoadAsync(number, ct);
        if (loaded is null)
        {
            return Result<PaymentPreview>.Failure(DomainErrors.ClaimNotFound(number));
        }

        var claim = loaded.Claim;
        var payee = await PayeeLookup.FindAsync(reference, loaded, instruction, ct);

        var snapshot = defaults.Current;
        var now = time.GetUtcNow();
        var ctx = new CommandContext(
            now, BusinessCalendar.Today(now, snapshot.Markets[claim.Market]), snapshot, await ResolveAssigneeAsync(claim, actor, ct));
        return claim.PreviewPayment(actor, instruction, payee, loaded.Terms, ctx);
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
