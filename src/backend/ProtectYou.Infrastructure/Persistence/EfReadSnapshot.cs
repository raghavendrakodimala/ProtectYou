using System.Data;
using Microsoft.EntityFrameworkCore;
using ProtectYou.Application.Common;

namespace ProtectYou.Infrastructure.Persistence;

/// <summary>
/// One consistent read on the request's <see cref="WorkbenchDbContext"/> (design.md "Read snapshots and transactions" (b),
/// SA-03): a <c>REPEATABLE READ</c> transaction around the body, committed after it; on an exception it rolls back and
/// rethrows. Scoped, the same context instance as <see cref="EfClaimStore"/> and the read ports.
/// </summary>
/// <param name="context">The request's context.</param>
public sealed class EfReadSnapshot(WorkbenchDbContext context) : IReadSnapshot
{
    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">A transaction is already open on the context.</exception>
    public async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> body, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(body);

        if (context.Database.CurrentTransaction is not null)
        {
            throw new InvalidOperationException("A read snapshot cannot start inside an open transaction.");
        }

        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        try
        {
            // Read-only (SA-03): constant text, no input.
            await context.Database.ExecuteSqlRawAsync("SET TRANSACTION READ ONLY", ct);
            var result = await body(ct);
            await transaction.CommitAsync(ct);
            return result;
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }
}
