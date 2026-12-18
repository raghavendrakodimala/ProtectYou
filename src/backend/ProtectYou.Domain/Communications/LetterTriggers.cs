using System.Collections.Frozen;

namespace ProtectYou.Domain.Communications;

/// <summary>
/// The notification trigger names the letter rules know (LLD-2.9, LLD-4 <c>NotificationTriggers</c>, R2-4 "one source
/// of truth"): each <see cref="LetterFacts"/> subtype returns its constant from <see cref="LetterFacts.Trigger"/>, and
/// the start-up validation of <c>BusinessDefaults:NotificationTriggers</c> checks against <see cref="All"/>. A static
/// rule table with no mutable state (R1-5, R3-1, H54-2).
/// </summary>
public static class LetterTriggers
{
    /// <summary>The trigger of the approval letter (<see cref="ApprovedLetterFacts"/>, FR-86(a)).</summary>
    public const string Approved = "Approved";

    /// <summary>The trigger of the decline letter (<see cref="DeclinedLetterFacts"/>, FR-86(b)).</summary>
    public const string Declined = "Declined";

    /// <summary>The trigger of the payment advice (<see cref="PaymentConfirmedLetterFacts"/>, FR-86(c)).</summary>
    public const string PaymentConfirmed = "PaymentConfirmed";

    /// <summary>Every known trigger name (ordinal).</summary>
    public static readonly FrozenSet<string> All =
        FrozenSet.Create(StringComparer.Ordinal, Approved, Declined, PaymentConfirmed);
}
