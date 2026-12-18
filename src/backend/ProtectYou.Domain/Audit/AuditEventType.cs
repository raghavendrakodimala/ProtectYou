namespace ProtectYou.Domain.Audit;

/// <summary>Audit event type, MVP values (LLD-2.10, LD-18); stored as text (HLD-9.11).</summary>
public enum AuditEventType
{
    /// <summary>Claim picked up.</summary>
    PickedUp,

    /// <summary>Information requested.</summary>
    InformationRequested,

    /// <summary>Information received.</summary>
    InformationReceived,

    /// <summary>Claim approved.</summary>
    Approved,

    /// <summary>Moved back to assessment.</summary>
    BackToAssessment,

    /// <summary>Claim closed.</summary>
    Closed,

    /// <summary>Duplicate recorded on the original claim.</summary>
    DuplicateRecorded,

    /// <summary>Claim reopened.</summary>
    Reopened,

    /// <summary>Claim taken over.</summary>
    TakenOver,

    /// <summary>Follow-up date set.</summary>
    FollowUpDateSet,

    /// <summary>Reserve set.</summary>
    ReserveSet,

    /// <summary>Payment requested.</summary>
    PaymentRequested,

    /// <summary>Payment sent.</summary>
    PaymentSent,

    /// <summary>Payment failed.</summary>
    PaymentFailed,

    /// <summary>Payment cancelled.</summary>
    PaymentCancelled,

    /// <summary>Stretch 2: payment approved by the Claims Manager.</summary>
    PaymentAuthorised,

    /// <summary>Stretch 2: payment rejected by the Claims Manager.</summary>
    PaymentRejected,

    /// <summary>File note added.</summary>
    FileNoteAdded,

    /// <summary>Message sent to a repairer.</summary>
    RepairerMessageSent,

    /// <summary>Repairer reply logged.</summary>
    RepairerReplyLogged,

    /// <summary>Document attached.</summary>
    DocumentAttached,

    /// <summary>Letter composition or rendering failed.</summary>
    NotificationFailed,

    /// <summary>Stretch 3: a manual email to the claimant was recorded as sent (simulated).</summary>
    ClaimantEmailSent,
}
