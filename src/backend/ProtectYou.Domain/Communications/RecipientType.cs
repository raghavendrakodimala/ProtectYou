namespace ProtectYou.Domain.Communications;

/// <summary>Letter recipient type (LLD-2.3); stored as text (HLD-9.11).</summary>
public enum RecipientType
{
    /// <summary>The claimant.</summary>
    Claimant,

    /// <summary>A repairer.</summary>
    Repairer,
}
