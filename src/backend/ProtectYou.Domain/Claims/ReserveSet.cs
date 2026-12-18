using ProtectYou.Domain.Audit;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// A reserve movement was recorded (INV-21…INV-23; LLD-2.10 <c>ReserveSet</c>): no status change. Summary: the
/// <c>costType</c> and <c>reserveMovementKind</c> facts, the <c>total</c> change (before is null for an
/// <c>Initial</c> movement) and the <c>delta</c>; reason: the reserve reason; link: the reserve movement.
/// </summary>
public sealed record ReserveSet : ClaimDomainEvent
{
    /// <summary>Creates the event.</summary>
    /// <param name="reason">The validated reason (INV-36).</param>
    /// <param name="summary">The built audit summary.</param>
    /// <param name="link">The link to the reserve movement.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reason"/>, <paramref name="summary"/> or
    /// <paramref name="link"/> is null.</exception>
    public ReserveSet(string reason, AuditSummary summary, LinkedEntity link)
        : base(
            null,
            null,
            reason ?? throw new ArgumentNullException(nameof(reason)),
            summary,
            link ?? throw new ArgumentNullException(nameof(link)))
    {
    }

    /// <inheritdoc />
    public override AuditEventType Type => AuditEventType.ReserveSet;
}
