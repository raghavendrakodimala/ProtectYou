namespace ProtectYou.Domain.Policy;

/// <summary>Kind of insured risk object (LLD-2.3); stored as text (HLD-9.11).</summary>
public enum RiskObjectKind
{
    /// <summary>Vehicle.</summary>
    Vehicle,

    /// <summary>Property.</summary>
    Property,
}
