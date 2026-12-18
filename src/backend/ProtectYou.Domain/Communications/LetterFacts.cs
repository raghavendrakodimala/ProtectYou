using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Communications;

/// <summary>
/// The facts of one business event that a letter may state (LLD-2.3, LLD-2.9, DOM-77, INV-40). Carried by the claim
/// event that raises the letter (<c>ClaimApproved</c>, <c>ClaimClosed</c> as Declined, <c>PaymentSent</c>) and read only
/// by <see cref="ILetterComposer"/>, so nothing but the event's own facts can reach a letter. No text: codes, names
/// entered as data and amounts only (LD-23, H52). Immutable (LLD-H54 P5: abstract record with sealed record subtypes).
/// </summary>
public abstract record LetterFacts
{
    /// <summary>Creates the facts every letter shares.</summary>
    /// <param name="claimNumber">The claim number.</param>
    /// <param name="market">The claim's market.</param>
    /// <exception cref="ArgumentNullException"><paramref name="claimNumber"/> or <paramref name="market"/> is null.</exception>
    protected LetterFacts(ClaimNumber claimNumber, MarketCode market)
    {
        ArgumentNullException.ThrowIfNull(claimNumber);
        ArgumentNullException.ThrowIfNull(market);
        ClaimNumber = claimNumber;
        Market = market;
    }

    /// <summary>
    /// The notification trigger name (<c>Approved</c>, <c>Declined</c> or <c>PaymentConfirmed</c>), matched by
    /// <c>LetterWriter</c> against the configured <c>NotificationTriggers</c> (LLD-2.9, LLD-4).
    /// </summary>
    public abstract string Trigger { get; }

    /// <summary>The claim number.</summary>
    public ClaimNumber ClaimNumber { get; }

    /// <summary>The claim's market.</summary>
    public MarketCode Market { get; }
}
