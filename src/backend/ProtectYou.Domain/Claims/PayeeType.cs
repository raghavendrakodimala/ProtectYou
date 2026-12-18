namespace ProtectYou.Domain.Claims;

/// <summary>Type of payee (LLD-2.2); stored as text (HLD-9.11).</summary>
public enum PayeeType
{
    /// <summary>The claimant.</summary>
    Claimant,

    /// <summary>A repairer.</summary>
    Repairer,

    /// <summary>A vendor.</summary>
    Vendor,
}
