namespace ProtectYou.Domain.SharedKernel;

/// <summary>Staff role (LLD-2.1, HLD-6.1, ADR-0002); stored as text (HLD-9.11).</summary>
public enum Role
{
    /// <summary>Adjuster.</summary>
    Adjuster,

    /// <summary>Manager.</summary>
    Manager,
}
