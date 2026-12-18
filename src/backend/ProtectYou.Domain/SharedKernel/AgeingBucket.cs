namespace ProtectYou.Domain.SharedKernel;

/// <summary>
/// One configured ageing bucket of the S1 dashboard (LLD-4 <c>AgeingBuckets[]</c>, DOM-95): whole days since the
/// claim's reported date, <see cref="FromDays"/> to <see cref="ToDays"/> inclusive; the last bucket has no upper limit.
/// Configuration is validated at start-up (contiguous, ascending), so this record holds values only.
/// </summary>
/// <param name="FromDays">The first day of the bucket (the first bucket starts at 0).</param>
/// <param name="ToDays">The last day of the bucket; null for the open-ended last bucket.</param>
public sealed record AgeingBucket(int FromDays, int? ToDays);
