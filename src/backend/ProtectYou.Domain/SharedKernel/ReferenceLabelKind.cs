namespace ProtectYou.Domain.SharedKernel;

/// <summary>
/// The family of a configured code whose display text is a reference label (LLD-2.1, LD-27, H52). The label itself
/// lives in Infrastructure resources; the Domain names only the family and the code.
/// </summary>
public enum ReferenceLabelKind
{
    /// <summary>A decline reason code.</summary>
    DeclineReason,

    /// <summary>A document type code.</summary>
    DocumentType,

    /// <summary>The complaints-body line of a market (keyed by market code).</summary>
    MarketComplaintsBody,

    /// <summary>A reference-date rule code.</summary>
    ReferenceDateRule,
}
