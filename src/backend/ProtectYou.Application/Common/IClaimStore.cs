using ProtectYou.Domain.Claims;

namespace ProtectYou.Application.Common;

/// <summary>
/// Port to the claim aggregate store (CP-4, SAR-1-11; "Port signatures of T3.08", B-2). Implemented in Infrastructure by
/// <c>EfClaimStore</c>. Callers pass the request token before CP-7 and <see cref="CancellationToken.None"/> from
/// <see cref="IUnitOfWork.BeginAsync"/> on (R8-1).
/// </summary>
public interface IClaimStore
{
    /// <summary>
    /// Loads the claim with that number, tracked (claimant, reserve movements, payments with their state changes), and the
    /// terms of its policy.
    /// </summary>
    /// <param name="number">The claim number.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The claim and its terms, or null when no claim has that number (CP-4 then answers <c>CLAIM_NOT_FOUND</c>).</returns>
    Task<LoadedClaim?> LoadAsync(ClaimNumber number, CancellationToken ct);

    /// <summary>Reads the candidate original of a Duplicate close, untracked; called before the transaction.</summary>
    /// <param name="number">The original's claim number.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The candidate, or null when no claim has that number.</returns>
    Task<DuplicateCandidate?> FindDuplicateCandidateAsync(ClaimNumber number, CancellationToken ct);

    /// <summary>
    /// Locks the original's row (<c>SELECT … FOR UPDATE</c>, no version bump) inside the open unit-of-work transaction and
    /// re-reads it, so its outcome is current while the lock is held (SAR-1-11). Called token-free.
    /// </summary>
    /// <param name="claimId">The original's id.</param>
    /// <param name="ct">The cancellation token (callers pass <see cref="CancellationToken.None"/>).</param>
    /// <returns>The candidate as committed now, or null when the row no longer exists.</returns>
    /// <exception cref="InvalidOperationException">No unit-of-work transaction is open.</exception>
    Task<DuplicateCandidate?> LockDuplicateCandidateAsync(Guid claimId, CancellationToken ct);
}
