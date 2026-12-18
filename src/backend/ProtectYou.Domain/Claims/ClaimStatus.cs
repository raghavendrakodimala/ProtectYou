namespace ProtectYou.Domain.Claims;

/// <summary>Claim status (LLD-2.2); stored as text (HLD-9.11).</summary>
public enum ClaimStatus
{
    /// <summary>Lodged, not yet picked up.</summary>
    Lodged,

    /// <summary>In assessment.</summary>
    InAssessment,

    /// <summary>Awaiting information.</summary>
    AwaitingInformation,

    /// <summary>Approved.</summary>
    Approved,

    /// <summary>Closed.</summary>
    Closed,
}
