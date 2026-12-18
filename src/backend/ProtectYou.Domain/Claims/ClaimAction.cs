namespace ProtectYou.Domain.Claims;

/// <summary>
/// An action on a claim (LLD-2.2 enumerations, LLD-2.6), MVP values (LD-18); the claim summary returns the allowed
/// set and the SPA renders exactly it. Created in T2.02 (TA-H04); the rules that use it come in T2.03.
/// </summary>
public enum ClaimAction
{
    /// <summary>Pick up an unassigned <c>Lodged</c> claim.</summary>
    PickUp,

    /// <summary>Ask for information.</summary>
    AskForInformation,

    /// <summary>Record that the information was received.</summary>
    RecordInformationReceived,

    /// <summary>Approve the claim.</summary>
    Approve,

    /// <summary>Move the claim back to assessment.</summary>
    BackToAssessment,

    /// <summary>Close as Settled.</summary>
    CloseSettled,

    /// <summary>Close as Declined.</summary>
    CloseDeclined,

    /// <summary>Close as Withdrawn.</summary>
    CloseWithdrawn,

    /// <summary>Close as Duplicate.</summary>
    CloseDuplicate,

    /// <summary>Reopen a closed claim.</summary>
    Reopen,

    /// <summary>Take over a claim assigned to someone else.</summary>
    TakeOver,

    /// <summary>Set a reserve.</summary>
    SetReserve,

    /// <summary>Set the follow-up date.</summary>
    SetFollowUpDate,

    /// <summary>Request an Indemnity payment.</summary>
    RequestIndemnityPayment,

    /// <summary>Request an Expense payment.</summary>
    RequestExpensePayment,

    /// <summary>Open the simulated bank transfer page.</summary>
    OpenTransferPage,

    /// <summary>Add a file note.</summary>
    AddFileNote,

    /// <summary>Send a message to a repairer.</summary>
    SendRepairerMessage,

    /// <summary>Log a reply from a repairer.</summary>
    LogRepairerReply,

    /// <summary>Attach a document.</summary>
    AttachDocument,

    /// <summary>Stretch 3: send a manual email to the claimant (simulated).</summary>
    EmailClaimant,
}
