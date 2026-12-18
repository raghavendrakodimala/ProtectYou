namespace ProtectYou.Domain.Documents;

/// <summary>
/// Document type code (LLD-2.3, DOM-25); stored as text (HLD-9.11). The configured list holds these codes; the
/// labels are reference labels outside the Domain (LD-27).
/// </summary>
public enum DocumentType
{
    /// <summary>Photo.</summary>
    Photo,

    /// <summary>Repair estimate.</summary>
    RepairEstimate,

    /// <summary>Invoice.</summary>
    Invoice,

    /// <summary>Police or incident report.</summary>
    PoliceIncidentReport,

    /// <summary>Proof of ownership.</summary>
    ProofOfOwnership,

    /// <summary>Correspondence.</summary>
    Correspondence,

    /// <summary>Other.</summary>
    Other,
}
