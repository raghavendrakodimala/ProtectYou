using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// The derived figures of one cost type, or of the claim total (LLD-2.2 "Derivations", INV-24; DOM-06, DOM-08,
/// DOM-68, DOM-80). Computed on read from the reserve movements and payments, never stored (HLD-9.8). A derived
/// value (LLD-H54 P3: get-only properties, one validating constructor, value equality). The constructor takes the
/// three summed figures and derives the other four, so they can never disagree.
/// </summary>
public sealed record CostTypeBalance
{
    /// <summary>
    /// Creates a balance from the summed figures. <see cref="Outstanding"/> = reserve − paid,
    /// <see cref="AvailableToPay"/> = outstanding − waiting, <see cref="Incurred"/> = paid + outstanding and
    /// <see cref="Floor"/> = paid + waiting.
    /// </summary>
    /// <param name="reserve">Σ <c>Delta</c> of the reserve movements.</param>
    /// <param name="paid">Σ <c>Net</c> of the Confirmed payments.</param>
    /// <param name="waiting">Σ <c>Net</c> of the Requested payments.</param>
    /// <exception cref="ArgumentNullException">An amount is null.</exception>
    /// <exception cref="InvalidOperationException">The amounts are in different currencies (DOM-17).</exception>
    public CostTypeBalance(Money reserve, Money paid, Money waiting)
    {
        ArgumentNullException.ThrowIfNull(reserve);
        ArgumentNullException.ThrowIfNull(paid);
        ArgumentNullException.ThrowIfNull(waiting);

        Reserve = reserve;
        Paid = paid;
        Waiting = waiting;
        Outstanding = reserve.Subtract(paid);
        AvailableToPay = Outstanding.Subtract(waiting);
        Incurred = paid.Add(Outstanding);
        Floor = paid.Add(waiting);
    }

    /// <summary>The reserve (equals the latest <c>ResultingTotal</c>).</summary>
    public Money Reserve { get; }

    /// <summary>Net amount of the Confirmed payments.</summary>
    public Money Paid { get; }

    /// <summary>Net amount of the payments waiting to be sent.</summary>
    public Money Waiting { get; }

    /// <summary>Reserve − paid.</summary>
    public Money Outstanding { get; }

    /// <summary>Outstanding − waiting.</summary>
    public Money AvailableToPay { get; }

    /// <summary>Paid + outstanding.</summary>
    public Money Incurred { get; }

    /// <summary>Paid + waiting: the lowest reserve total allowed (DOM-08, INV-23).</summary>
    public Money Floor { get; }
}
