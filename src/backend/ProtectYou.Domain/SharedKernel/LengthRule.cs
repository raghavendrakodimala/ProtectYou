namespace ProtectYou.Domain.SharedKernel;

/// <summary>
/// A configured length range in characters (LLD-2.1, LLD-4: <c>Reason</c> 10–1000, <c>NoteText</c> and
/// <c>MessageText</c> 1–4000). Configuration is validated at start-up (1 ≤ min ≤ max), so a bad range here is a
/// programming error and throws.
/// </summary>
public sealed record LengthRule
{
    /// <summary>Creates a range.</summary>
    /// <param name="min">The smallest accepted length (at least 1).</param>
    /// <param name="max">The largest accepted length (at least <paramref name="min"/>).</param>
    /// <exception cref="ArgumentOutOfRangeException">The range is not 1 ≤ min ≤ max.</exception>
    public LengthRule(int min, int max)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(min, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(max, min);
        Min = min;
        Max = max;
    }

    /// <summary>The smallest accepted length.</summary>
    public int Min { get; }

    /// <summary>The largest accepted length.</summary>
    public int Max { get; }

    /// <summary>Whether a text of <paramref name="length"/> characters is inside the range.</summary>
    internal bool Accepts(int length) => length >= Min && length <= Max;
}
