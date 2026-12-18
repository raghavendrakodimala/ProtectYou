namespace ProtectYou.Domain.Claims;

/// <summary>Kind of reserve movement (LLD-2.2); stored as text (HLD-9.11).</summary>
public enum ReserveMovementKind
{
    /// <summary>First reserve of a cost type.</summary>
    Initial,

    /// <summary>Change to an existing reserve.</summary>
    Adjustment,

    /// <summary>Release of the outstanding reserve on close.</summary>
    Release,
}
