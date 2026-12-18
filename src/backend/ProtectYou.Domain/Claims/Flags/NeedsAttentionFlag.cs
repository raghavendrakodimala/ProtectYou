namespace ProtectYou.Domain.Claims.Flags;

/// <summary>
/// The seven MVP needs-attention flags (LLD-2.2 enums, LLD-2.8, DOM-36), in LLD-2.8 order; computed on read, never
/// stored (ADR-0006). (d) and (f) are Later. Codes only: display names live in the SPA catalogue (H52).
/// </summary>
public enum NeedsAttentionFlag
{
    /// <summary>(a) Follow-up date before today on an open claim (FR-96).</summary>
    FollowUpOverdue,

    /// <summary>(b) The latest message of a repairer thread is inbound, any status (FR-97).</summary>
    ReplyOwed,

    /// <summary>(c) <c>Lodged</c> for more than the market's pick-up hours after reporting (FR-98).</summary>
    PickUpOverdue,

    /// <summary>(e) Date of loss outside the period of cover, any status, informational only (FR-99).</summary>
    CoverageAlert,

    /// <summary>(g) No Indemnity reserve set since the last pick-up or reopen, with the H50 exception (FR-100).</summary>
    NoReserveSet,

    /// <summary>(h) An open claim past <c>Lodged</c> without a follow-up date (FR-101).</summary>
    NoFollowUpDate,

    /// <summary>(i) A failed payment with no retry, or a payment requested too long ago, on an open claim (FR-102).</summary>
    PaymentNeedsAction,
}
