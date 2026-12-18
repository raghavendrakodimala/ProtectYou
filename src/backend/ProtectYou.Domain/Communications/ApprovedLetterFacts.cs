using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Communications;

/// <summary>
/// Facts of a claim approval (LLD-2.3, LLD-2.9, FR-86(a), FR-88): the claimant and the policy excess. Carried by
/// <c>ClaimApproved</c> (TA-H05).
/// </summary>
public sealed record ApprovedLetterFacts : LetterFacts
{
    /// <summary>Creates the facts of an approval.</summary>
    /// <param name="claimNumber">The claim number.</param>
    /// <param name="market">The claim's market.</param>
    /// <param name="claimantId">The claimant's id.</param>
    /// <param name="claimantName">The claimant's name.</param>
    /// <param name="policyExcess">The policy excess.</param>
    /// <exception cref="ArgumentNullException">A reference argument is null.</exception>
    public ApprovedLetterFacts(ClaimNumber claimNumber, MarketCode market, Guid claimantId, string claimantName, Money policyExcess)
        : base(claimNumber, market)
    {
        ArgumentNullException.ThrowIfNull(claimantName);
        ArgumentNullException.ThrowIfNull(policyExcess);
        ClaimantId = claimantId;
        ClaimantName = claimantName;
        PolicyExcess = policyExcess;
    }

    /// <inheritdoc />
    public override string Trigger => LetterTriggers.Approved;

    /// <summary>The claimant's id.</summary>
    public Guid ClaimantId { get; }

    /// <summary>The claimant's name.</summary>
    public string ClaimantName { get; }

    /// <summary>The policy excess.</summary>
    public Money PolicyExcess { get; }
}
