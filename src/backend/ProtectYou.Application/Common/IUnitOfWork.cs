using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.Documents;

namespace ProtectYou.Application.Common;

/// <summary>
/// Port to the command's one transaction (CP-7, CP-8; "Port signatures of T3.08", B-3). Scoped, one per request, one
/// transaction at a time; a new <see cref="BeginAsync"/> is allowed after a commit or rollback. Implemented in
/// Infrastructure by <c>EfUnitOfWork</c>. Every call from <see cref="BeginAsync"/> on takes
/// <see cref="CancellationToken.None"/> (R8-1). Not <see cref="IAsyncDisposable"/>: the DI scope owns its lifetime.
/// </summary>
public interface IUnitOfWork
{
    /// <summary>Opens a Read Committed transaction.</summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task that completes when the transaction is open.</returns>
    /// <exception cref="InvalidOperationException">A transaction is already open.</exception>
    Task BeginAsync(CancellationToken ct);

    /// <summary>Tracks a new audit event.</summary>
    /// <param name="auditEvent">The row.</param>
    /// <exception cref="InvalidOperationException">No transaction is open.</exception>
    void Add(AuditEvent auditEvent);

    /// <summary>Tracks a new letter.</summary>
    /// <param name="letter">The row.</param>
    /// <exception cref="InvalidOperationException">No transaction is open.</exception>
    void Add(Letter letter);

    /// <summary>Tracks a new file note.</summary>
    /// <param name="note">The row.</param>
    /// <exception cref="InvalidOperationException">No transaction is open.</exception>
    void Add(FileNote note);

    /// <summary>Tracks a new repairer message.</summary>
    /// <param name="message">The row.</param>
    /// <exception cref="InvalidOperationException">No transaction is open.</exception>
    void Add(Message message);

    /// <summary>Tracks a new document record.</summary>
    /// <param name="document">The row.</param>
    /// <exception cref="InvalidOperationException">No transaction is open.</exception>
    void Add(DocumentRecord document);

    /// <summary>
    /// Saves the tracked changes inside the open transaction. On a non-<see cref="SaveOutcome.Saved"/> outcome the
    /// transaction is already rolled back and the tracker cleared (CP-8, SAR-4-01).
    /// </summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="InvalidOperationException">No transaction is open.</exception>
    Task<SaveOutcome> SaveAsync(CancellationToken ct);

    /// <summary>
    /// Saves any pending changes, then commits. On a non-<see cref="SaveOutcome.Saved"/> outcome it has rolled back and
    /// cleared the tracker and does not commit. An exception from the commit itself propagates.
    /// </summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="InvalidOperationException">No transaction is open.</exception>
    Task<SaveOutcome> CommitAsync(CancellationToken ct);

    /// <summary>
    /// Rolls back the open transaction, disposes it and clears the tracker; a no-op when none is open. Never throws for
    /// a failed rollback and ignores cancellation, so it can never hide the exception that caused it.
    /// </summary>
    /// <param name="ct">The cancellation token; callers pass <see cref="CancellationToken.None"/>.</param>
    /// <returns>A task that completes when the rollback is done.</returns>
    Task RollbackAsync(CancellationToken ct);
}
