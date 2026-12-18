using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Communications;

/// <summary>
/// Facts of a claim closed as Declined (LLD-2.3, LLD-2.9, FR-86(b), FR-89): the claimant, the decline reason
/// <b>code</b> and the customer-facing explanation. The reason label and the complaints-body line of the claim's market
/// are resolved by the renderer from the code and <see cref="LetterFacts.Market"/> (LD-27). Carried by
/// <c>ClaimClosed</c> (TA-H05).
/// </summary>
public sealed record DeclinedLetterFacts : LetterFacts
{
    /// <summary>Creates the facts of a decline.</summary>
    /// <param name="claimNumber">The claim number.</param>
    /// <param name="market">The claim's market.</param>
    /// <param name="claimantId">The claimant's id.</param>
    /// <param name="claimantName">The claimant's name.</param>
    /// <param name="declineReasonCode">The configured decline reason code.</param>
    /// <param name="customerExplanation">The customer-facing explanation entered by the user.</param>
    /// <exception cref="ArgumentNullException">A reference argument is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="declineReasonCode"/> is empty or white space.</exception>
    public DeclinedLetterFacts(
        ClaimNumber claimNumber,
        MarketCode market,
        Guid claimantId,
        string claimantName,
        string declineReasonCode,
        string customerExplanation)
        : base(claimNumber, market)
    {
        ArgumentNullException.ThrowIfNull(claimantName);
        ArgumentException.ThrowIfNullOrWhiteSpace(declineReasonCode);
        ArgumentNullException.ThrowIfNull(customerExplanation);
        ClaimantId = claimantId;
        ClaimantName = claimantName;
        DeclineReasonCode = declineReasonCode;
        CustomerExplanation = customerExplanation;
    }

    /// <inheritdoc />
    public override string Trigger => LetterTriggers.Declined;

    /// <summary>The claimant's id.</summary>
    public Guid ClaimantId { get; }

    /// <summary>The claimant's name.</summary>
    public string ClaimantName { get; }

    /// <summary>The configured decline reason code.</summary>
    public string DeclineReasonCode { get; }

    /// <summary>The customer-facing explanation (user-entered data).</summary>
    public string CustomerExplanation { get; }
}
