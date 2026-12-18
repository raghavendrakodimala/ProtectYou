namespace ProtectYou.Domain.Claims;

/// <summary>Payment status (LLD-2.2, LD-18; Stretch 2 adds <c>Authorised</c> and <c>Rejected</c>); stored as text (HLD-9.11).</summary>
public enum PaymentStatus
{
    /// <summary>Requested, waiting to be sent.</summary>
    Requested,

    /// <summary>Confirmed by the simulated bank.</summary>
    Confirmed,

    /// <summary>Rejected by the simulated bank.</summary>
    Failed,

    /// <summary>Cancelled.</summary>
    Cancelled,

    /// <summary>Stretch 2: approved by the Claims Manager, waiting to be sent (LLD-3.2 P5).</summary>
    Authorised,

    /// <summary>Stretch 2: rejected by the Claims Manager; final (LLD-3.2 P6).</summary>
    Rejected,
}
