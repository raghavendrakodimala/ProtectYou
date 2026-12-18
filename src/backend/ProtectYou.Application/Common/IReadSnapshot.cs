namespace ProtectYou.Application.Common;

/// <summary>
/// Port to one consistent read of several statements (design.md "Read snapshots and transactions" (b), SA-03): the body
/// runs in one read-only <c>REPEATABLE READ</c> transaction. Implemented in Infrastructure by <c>EfReadSnapshot</c>. Used by
/// the E11 use case only; never inside the command pipeline, which has its own unit-of-work transaction.
/// </summary>
public interface IReadSnapshot
{
    /// <summary>Runs <paramref name="body"/> inside one read-only <c>REPEATABLE READ</c> transaction.</summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="body">The reads.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The body's result, after the transaction commits.</returns>
    /// <exception cref="InvalidOperationException">A transaction is already open.</exception>
    Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> body, CancellationToken ct);
}
