using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// A change to the reserve of one cost type (LLD-2.2); append-only. Persistence shape (T1.02, LD-15).
/// </summary>
public sealed class ReserveMovement
{
    /// <summary>For EF Core materialization only (LD-15).</summary>
    private ReserveMovement()
    {
    }

    /// <summary>Identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>Cost type of the reserve.</summary>
    public CostType CostType { get; private set; }

    /// <summary>Kind of movement.</summary>
    public ReserveMovementKind Kind { get; private set; }

    /// <summary>Change to the reserve.</summary>
    public Money Delta { get; private set; } = null!;

    /// <summary>Reserve of the cost type after this movement.</summary>
    public Money ResultingTotal { get; private set; } = null!;

    /// <summary>Reason given for the movement, if any.</summary>
    public string? Reason { get; private set; }

    /// <summary>The staff member who made the movement.</summary>
    public Guid ActorId { get; private set; }

    /// <summary>When the movement happened.</summary>
    public DateTimeOffset OccurredAt { get; private set; }

    /// <summary>The audit event written with the movement.</summary>
    public Guid AuditEventId { get; private set; }

    /// <summary>
    /// Creates a movement made by <paramref name="actorId"/> at the request's instant, with Id
    /// <c>Guid.CreateVersion7(ctx.Now)</c> (LD-04). Only the aggregate creates movements (<c>Claim.SetReserve</c>,
    /// INV-21…INV-23). The row rules of <c>reserve_movements</c> are guarded here as programming errors, never
    /// refusals: the resulting total is never negative (<c>ck_rm_total</c>), a release has a negative change
    /// (<c>ck_rm_release</c>) and only an <c>Initial</c> movement may have a zero change (<c>ck_rm_nonzero</c>).
    /// </summary>
    /// <param name="costType">The cost type of the reserve.</param>
    /// <param name="kind">The movement kind.</param>
    /// <param name="delta">The change to the reserve.</param>
    /// <param name="resultingTotal">The reserve of the cost type after the movement.</param>
    /// <param name="reason">The validated reason, or null.</param>
    /// <param name="actorId">The staff member making the movement.</param>
    /// <param name="auditEventId">The id the command allocated for its audit event (LLD-2.2 "Audit event id of a
    /// claim command"); never empty.</param>
    /// <param name="ctx">The command context.</param>
    /// <returns>The movement.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="delta"/>, <paramref name="resultingTotal"/> or
    /// <paramref name="ctx"/> is null.</exception>
    /// <exception cref="ArgumentException">The amounts are in different currencies (DOM-17), or
    /// <paramref name="auditEventId"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A row rule above is broken.</exception>
    internal static ReserveMovement Create(
        CostType costType,
        ReserveMovementKind kind,
        Money delta,
        Money resultingTotal,
        string? reason,
        Guid actorId,
        Guid auditEventId,
        CommandContext ctx)
    {
        ArgumentNullException.ThrowIfNull(delta);
        ArgumentNullException.ThrowIfNull(resultingTotal);
        ArgumentNullException.ThrowIfNull(ctx);
        if (auditEventId == Guid.Empty)
        {
            throw new ArgumentException("A movement carries its command's audit event id.", nameof(auditEventId));
        }

        if (delta.Currency != resultingTotal.Currency)
        {
            throw new ArgumentException("A movement's change and total are in the claim currency.", nameof(delta));
        }

        if (resultingTotal.IsNegative())
        {
            throw new ArgumentOutOfRangeException(nameof(resultingTotal), resultingTotal.Amount, "A reserve total is never negative.");
        }

        if (kind == ReserveMovementKind.Release ? !delta.IsNegative() : kind != ReserveMovementKind.Initial && delta.Amount == 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(delta), delta.Amount, "The change does not fit the movement kind.");
        }

        return new ReserveMovement
        {
            Id = Guid.CreateVersion7(ctx.Now),
            CostType = costType,
            Kind = kind,
            Delta = delta,
            ResultingTotal = resultingTotal,
            Reason = reason,
            ActorId = actorId,
            OccurredAt = ctx.Now,
            AuditEventId = auditEventId,
        };
    }
}
