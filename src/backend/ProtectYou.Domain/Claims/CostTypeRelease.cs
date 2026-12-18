using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// The reserve released for one cost type when the claim closes (LLD-2.2 r7.5 note; INV-14, DOM-02, EC-49),
/// returned by <c>Claim.ReleasesOnClose</c>. <see cref="Amount"/> is the release <b>delta</b>, always negative
/// (= −outstanding), so <c>Claim.Close</c> uses it unchanged as the <c>Release</c> movement's <c>Delta</c>
/// (<c>ck_rm_release</c>). Users see the positive amount released; that mapping is the assembler's (R7.5-1), not
/// this type's. A derived value (LLD-H54 P3).
/// </summary>
public sealed record CostTypeRelease
{
    /// <summary>Creates a release.</summary>
    /// <param name="costType">The cost type released.</param>
    /// <param name="amount">The release delta; must be negative.</param>
    /// <exception cref="ArgumentNullException"><paramref name="amount"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="amount"/> is zero or positive.</exception>
    public CostTypeRelease(CostType costType, Money amount)
    {
        ArgumentNullException.ThrowIfNull(amount);
        if (!amount.IsNegative())
        {
            throw new ArgumentOutOfRangeException(nameof(amount), amount.Amount, "A release delta must be negative.");
        }

        CostType = costType;
        Amount = amount;
    }

    /// <summary>The cost type released.</summary>
    public CostType CostType { get; }

    /// <summary>The release delta (negative).</summary>
    public Money Amount { get; }
}
