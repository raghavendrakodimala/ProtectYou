namespace ProtectYou.Application.Common;

/// <summary>
/// Port to the idempotency records of the command pipeline (CP-3, CP-7, CP-8; LD-05, HLD-6.3, ADR-0003; "T3.09 blocker
/// ruling" item 1). Implemented in Infrastructure by <c>EfIdempotencyStore</c> on the request's context, so a record
/// added here is saved by <see cref="IUnitOfWork.CommitAsync"/> in the command's one transaction. Only the command
/// pipeline uses it; the start-up cleanup is not part of the port (LD-05).
/// </summary>
public interface IIdempotencyStore
{
    /// <summary>
    /// Finds the committed record of this actor and key (exact, ordinal match), untracked, with no age filter. Callers
    /// pass the request token at CP-3 and <see cref="CancellationToken.None"/> for the CP-8 re-lookup (R8-1).
    /// </summary>
    /// <param name="actorId">The staff user who sent the request.</param>
    /// <param name="key">The <c>Idempotency-Key</c> header value.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The stored outcome reference, or null when there is none.</returns>
    Task<IdempotencyOutcome?> FindAsync(Guid actorId, string key, CancellationToken ct);

    /// <summary>
    /// Tracks a new record for this actor and key in the open unit-of-work transaction (CP-7). It never saves: the commit
    /// does, and a parallel twin's key surfaces there as <see cref="SaveOutcome.DuplicateIdempotencyKey"/> (CP-8).
    /// </summary>
    /// <param name="actorId">The staff user who sent the request.</param>
    /// <param name="key">The <c>Idempotency-Key</c> header value.</param>
    /// <param name="outcome">The outcome reference to store.</param>
    /// <exception cref="InvalidOperationException">No unit-of-work transaction is open (checked first).</exception>
    /// <exception cref="ArgumentNullException">A reference argument is null.</exception>
    /// <exception cref="ArgumentException">
    /// Exactly one of <see cref="IdempotencyOutcome.ResourceType"/> and <see cref="IdempotencyOutcome.ResourceRef"/>, or
    /// of <see cref="IdempotencyOutcome.ClaimId"/> and <see cref="IdempotencyOutcome.ClaimNumber"/>, is null.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The status is outside 200–299, or the resource type is not defined.
    /// </exception>
    void Add(Guid actorId, string key, IdempotencyOutcome outcome);
}
