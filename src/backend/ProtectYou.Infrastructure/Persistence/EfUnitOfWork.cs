using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.Documents;

namespace ProtectYou.Infrastructure.Persistence;

/// <summary>
/// The command's one Read Committed transaction on the request's <see cref="WorkbenchDbContext"/> (CP-7, CP-8, ADR-0004;
/// "Port signatures of T3.08", B-3). Scoped. It translates the save failures a parallel command can cause into
/// <see cref="SaveOutcome"/>: <see cref="DbUpdateConcurrencyException"/> (claim version, payment status M-13) and 23505
/// on <c>ux_audit_claim_version</c> or <c>ux_payments_number</c> → <see cref="SaveOutcome.ConcurrencyConflict"/>; 23505
/// on <c>ux_idempotency_actor_key</c> → <see cref="SaveOutcome.DuplicateIdempotencyKey"/>. On either it rolls back and
/// clears the change tracker (SAR-4-01). Every other exception propagates (CP-9).
/// </summary>
/// <param name="context">The request's context.</param>
public sealed class EfUnitOfWork(WorkbenchDbContext context) : IUnitOfWork, IAsyncDisposable
{
    /// <summary>The version-derived uniques: a violation means a parallel command committed first (CP-8).</summary>
    private const string AuditClaimVersionIndex = "ux_audit_claim_version";

    private const string PaymentsNumberIndex = "ux_payments_number";

    private const string IdempotencyActorKeyIndex = "ux_idempotency_actor_key";

    private IDbContextTransaction? transaction;

    /// <inheritdoc />
    public async Task BeginAsync(CancellationToken ct)
    {
        if (transaction is not null)
        {
            throw new InvalidOperationException("A unit-of-work transaction is already open.");
        }

        transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
    }

    /// <inheritdoc />
    public void Add(AuditEvent auditEvent) => Track(auditEvent);

    /// <inheritdoc />
    public void Add(Letter letter) => Track(letter);

    /// <inheritdoc />
    public void Add(FileNote note) => Track(note);

    /// <inheritdoc />
    public void Add(Message message) => Track(message);

    /// <inheritdoc />
    public void Add(DocumentRecord document) => Track(document);

    /// <inheritdoc />
    public Task<SaveOutcome> SaveAsync(CancellationToken ct)
    {
        RequireOpen();
        return SaveCoreAsync(ct);
    }

    /// <inheritdoc />
    public async Task<SaveOutcome> CommitAsync(CancellationToken ct)
    {
        var open = RequireOpen();
        var outcome = await SaveCoreAsync(ct);
        if (outcome != SaveOutcome.Saved)
        {
            return outcome;
        }

        await open.CommitAsync(ct);
        await open.DisposeAsync();
        transaction = null;
        return SaveOutcome.Saved;
    }

    /// <inheritdoc />
    public async Task RollbackAsync(CancellationToken ct)
    {
        // Always token-free (R8-1): a cancelled token never skips a rollback.
        _ = ct;
        if (transaction is not { } open)
        {
            return;
        }

        transaction = null;
        try
        {
            await open.RollbackAsync(CancellationToken.None);
        }
        catch (DbException)
        {
            // The connection or transaction is already broken; disposing it below makes the server abort it.
        }
        catch (InvalidOperationException)
        {
            // The transaction is already completed or its connection closed; nothing is left to roll back.
        }
        finally
        {
            await DisposeQuietlyAsync(open);
            context.ChangeTracker.Clear();
        }
    }

    /// <summary>Backstop only: disposes a still-open transaction, which rolls it back. The DI scope owns the context.</summary>
    /// <returns>A task that completes when the transaction is disposed.</returns>
    public async ValueTask DisposeAsync()
    {
        if (transaction is { } open)
        {
            transaction = null;
            await DisposeQuietlyAsync(open);
        }
    }

    private static async ValueTask DisposeQuietlyAsync(IDbContextTransaction open)
    {
        try
        {
            await open.DisposeAsync();
        }
        catch (DbException)
        {
            // A broken connection: the server aborts the transaction.
        }
        catch (InvalidOperationException)
        {
            // Already completed.
        }
    }

    /// <summary>The CP-8 outcome of a failed save, or null when the failure is not a parallel-command conflict.</summary>
    private static SaveOutcome? Classify(DbUpdateException failure) =>
        failure.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } unique
            ? unique.ConstraintName switch
            {
                AuditClaimVersionIndex or PaymentsNumberIndex => SaveOutcome.ConcurrencyConflict,
                IdempotencyActorKeyIndex => SaveOutcome.DuplicateIdempotencyKey,
                _ => null,
            }
            : null;

    private async Task<SaveOutcome> SaveCoreAsync(CancellationToken ct)
    {
        try
        {
            await context.SaveChangesAsync(ct);
            return SaveOutcome.Saved;
        }
        // Npgsql reports a versioned UPDATE aborted by the server's deadlock detector (40P01) as a concurrency exception too.
        // That is not a stale version: it is the accepted crossed-duplicates deadlock (design.md R1-8), which surfaces as
        // a 500 INTERNAL_ERROR after the pipeline's rollback, so it is rethrown here.
        catch (DbUpdateConcurrencyException failure) when (failure.InnerException is not PostgresException { SqlState: PostgresErrorCodes.DeadlockDetected })
        {
            await RollbackAsync(CancellationToken.None);
            return SaveOutcome.ConcurrencyConflict;
        }
        catch (DbUpdateException failure) when (Classify(failure) is { } outcome)
        {
            await RollbackAsync(CancellationToken.None);
            return outcome;
        }
    }

    private void Track(object row)
    {
        RequireOpen();
        ArgumentNullException.ThrowIfNull(row);
        context.Add(row);
    }

    private IDbContextTransaction RequireOpen() =>
        transaction ?? throw new InvalidOperationException("No unit-of-work transaction is open.");
}
