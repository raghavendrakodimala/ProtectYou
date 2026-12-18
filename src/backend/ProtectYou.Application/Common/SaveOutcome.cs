namespace ProtectYou.Application.Common;

/// <summary>
/// The outcome of <see cref="IUnitOfWork.SaveAsync"/> and <see cref="IUnitOfWork.CommitAsync"/> (CP-8, TA-02): the
/// Application's view of a save, so <c>CommandPipeline</c> never references EF Core or Npgsql types (HLD-5.3).
/// </summary>
public enum SaveOutcome
{
    /// <summary>The changes were saved (or committed).</summary>
    Saved,

    /// <summary>
    /// A parallel command changed the same claim or payment first: a stale version, or a version-derived unique
    /// (<c>ux_audit_claim_version</c>, <c>ux_payments_number</c>) or the payment status token (M-13). The unit of work
    /// has rolled back and cleared its tracker (SAR-4-01).
    /// </summary>
    ConcurrencyConflict,

    /// <summary>
    /// The same actor and idempotency key were committed by a parallel request (<c>ux_idempotency_actor_key</c>). The
    /// unit of work has rolled back and cleared its tracker (SAR-4-01).
    /// </summary>
    DuplicateIdempotencyKey,
}
