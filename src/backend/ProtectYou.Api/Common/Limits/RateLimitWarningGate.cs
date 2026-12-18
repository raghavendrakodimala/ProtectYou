using System.Threading.RateLimiting;

namespace ProtectYou.Api.Common.Limits;

/// <summary>
/// Lets <c>RateLimitedWarning</c> be written at most once per (policy, partition) per 10 seconds (S54-09; LLD-H54 H54-4
/// "<c>OnRejected</c>"). A DI singleton that owns a framework <see cref="PartitionedRateLimiter{TResource}"/> (a fixed
/// window of 1 permit per 10 s, no queue); the framework holds the state, so there is no mutable state of ours, and the
/// container disposes it with the host. Never a static field. The key <c>{policy}|{partition}</c> is never logged (R8-5).
/// </summary>
public sealed class RateLimitWarningGate : IDisposable
{
    /// <summary>The length of the window, in seconds.</summary>
    public const int WindowSeconds = 10;

    private readonly PartitionedRateLimiter<string> limiter = PartitionedRateLimiter.Create<string, string>(key =>
        RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 1,
            Window = TimeSpan.FromSeconds(WindowSeconds),
            QueueLimit = 0,
            AutoReplenishment = true,
        }));

    /// <summary>Takes the one permit of the (policy, partition) window, if it is free.</summary>
    /// <param name="policy">The policy name, or <see cref="RateLimitPolicies.None"/>.</param>
    /// <param name="partition">The partition key from <see cref="RateLimitPartitionKeys"/>.</param>
    /// <returns>True when the warning may be written now.</returns>
    public bool TryAcquire(string policy, string partition)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(partition);

        using var lease = limiter.AttemptAcquire($"{policy}|{partition}");
        return lease.IsAcquired;
    }

    /// <inheritdoc />
    public void Dispose() => limiter.Dispose();
}
