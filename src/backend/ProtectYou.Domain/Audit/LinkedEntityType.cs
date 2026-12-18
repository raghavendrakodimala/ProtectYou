namespace ProtectYou.Domain.Audit;

/// <summary>Kind of entity an audit event links to (LLD-2.3 r7.3, LLD-2.10 Link column); stored as text (HLD-9.11).</summary>
public enum LinkedEntityType
{
    /// <summary>The claim.</summary>
    Claim,

    /// <summary>A reserve movement.</summary>
    ReserveMovement,

    /// <summary>A payment.</summary>
    Payment,

    /// <summary>A file note.</summary>
    FileNote,

    /// <summary>A message.</summary>
    Message,

    /// <summary>A document.</summary>
    Document,
}
