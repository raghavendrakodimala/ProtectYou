using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// The evaluation of a new reserve total for one cost type (LLD-2.2, LD-19; FR-50, FR-52): the movement it would
/// record and the cost type's floor. <c>Claim.PreviewReserve</c> returns it as the figures of D-09 (E21), and
/// <c>Claim.SetReserve</c> records exactly this movement, so the preview can never disagree with the command.
/// <see cref="Kind"/> and <see cref="Delta"/> are both null when the new total equals the current reserve (INV-21:
/// nothing would change). A derived value (LLD-H54 P3: get-only properties, one validating constructor, value
/// equality).
/// </summary>
public sealed record ReservePreview
{
    /// <summary>Creates the evaluation.</summary>
    /// <param name="kind">The movement kind, or null when nothing would change.</param>
    /// <param name="delta">The movement's change, or null when nothing would change.</param>
    /// <param name="newTotal">The reserve total after the movement (the current total when nothing would change).</param>
    /// <param name="floor">The cost type's floor: paid + waiting (DOM-08, INV-23).</param>
    /// <exception cref="ArgumentNullException"><paramref name="newTotal"/> or <paramref name="floor"/> is null.</exception>
    /// <exception cref="ArgumentException">Only one of <paramref name="kind"/> and <paramref name="delta"/> is given,
    /// <paramref name="kind"/> is <see cref="ReserveMovementKind.Release"/> (release happens only by closing, INV-22),
    /// or the amounts are in different currencies (DOM-17).</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="newTotal"/> is below <paramref name="floor"/>
    /// (INV-23) or <paramref name="floor"/> is negative.</exception>
    public ReservePreview(ReserveMovementKind? kind, Money? delta, Money newTotal, Money floor)
    {
        ArgumentNullException.ThrowIfNull(newTotal);
        ArgumentNullException.ThrowIfNull(floor);
        if (kind is null != delta is null)
        {
            throw new ArgumentException("A movement kind and its change are given together or not at all.", nameof(delta));
        }

        if (kind == ReserveMovementKind.Release)
        {
            throw new ArgumentException("A reserve is released only by closing the claim.", nameof(kind));
        }

        if (newTotal.Currency != floor.Currency || (delta is not null && delta.Currency != newTotal.Currency))
        {
            throw new ArgumentException("Every amount of a reserve evaluation is in the claim currency.", nameof(newTotal));
        }

        if (floor.IsNegative())
        {
            throw new ArgumentOutOfRangeException(nameof(floor), floor.Amount, "A reserve floor is never negative.");
        }

        if (newTotal.CompareTo(floor) < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(newTotal), newTotal.Amount, "A reserve total is never below its floor.");
        }

        Kind = kind;
        Delta = delta;
        NewTotal = newTotal;
        Floor = floor;
    }

    /// <summary>The movement kind (<c>Initial</c> or <c>Adjustment</c>), or null when nothing would change.</summary>
    public ReserveMovementKind? Kind { get; }

    /// <summary>The change to the reserve, or null when nothing would change.</summary>
    public Money? Delta { get; }

    /// <summary>The reserve total after the movement.</summary>
    public Money NewTotal { get; }

    /// <summary>The lowest reserve total allowed for the cost type: paid + waiting.</summary>
    public Money Floor { get; }
}
