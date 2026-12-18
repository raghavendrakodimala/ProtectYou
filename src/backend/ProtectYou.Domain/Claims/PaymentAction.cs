namespace ProtectYou.Domain.Claims;

/// <summary>
/// An action on a payment (LLD-2.2 enumerations, LLD-2.6 payment table; LD-18); the payment summary
/// returns the allowed set and the SPA renders exactly it. Stretch 2 adds <c>Approve</c> and <c>Reject</c>.
/// </summary>
public enum PaymentAction
{
    /// <summary>Send the payment to the simulated bank.</summary>
    Send,

    /// <summary>Simulate a rejection by the bank.</summary>
    SimulateBankRejection,

    /// <summary>Cancel the payment.</summary>
    Cancel,

    /// <summary>Retry a failed payment.</summary>
    Retry,

    /// <summary>Record a confirmed payment as made in error (opens a file note, FR-72).</summary>
    RecordAsMadeInError,

    /// <summary>Stretch 2: approve a payment awaiting approval (Claims Manager only, LLD-3.2 P5).</summary>
    Approve,

    /// <summary>Stretch 2: reject a payment awaiting approval (Claims Manager only, LLD-3.2 P6).</summary>
    Reject,
}
