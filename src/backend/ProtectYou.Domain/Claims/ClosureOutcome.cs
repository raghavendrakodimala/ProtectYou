namespace ProtectYou.Domain.Claims;

/// <summary>Outcome of a closed claim (LLD-2.2); stored as text (HLD-9.11).</summary>
public enum ClosureOutcome
{
    /// <summary>Settled.</summary>
    Settled,

    /// <summary>Declined.</summary>
    Declined,

    /// <summary>Withdrawn.</summary>
    Withdrawn,

    /// <summary>Duplicate of another claim.</summary>
    Duplicate,
}
