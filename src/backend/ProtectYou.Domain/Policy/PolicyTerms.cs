using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Policy;

/// <summary>
/// The policy facts the claim rules read (LLD-2.3, r7.5 note; HLD-6.7; DOM-15, DOM-20, DOM-22, DOM-88): passed to
/// <c>Claim.Financials</c>, <c>Approve</c>, <c>Close</c>, the payment methods, the claim factory and
/// <c>CoveragePolicy.IsAlertActive</c>. A derived value, never persisted and never mapped by EF Core (LLD-H54 P3:
/// get-only properties, one validating constructor, value equality). Built by <see cref="Policy.ToTerms"/>.
/// </summary>
public sealed record PolicyTerms
{
    /// <summary>
    /// Creates policy terms. A breach of the <c>ck_policies_dates</c> or <c>ck_policies_excess</c> rules is a
    /// programming or seed error, never a refusal, so it throws.
    /// </summary>
    /// <param name="policyId">The policy's id.</param>
    /// <param name="line">Line of business.</param>
    /// <param name="market">Market of the policy.</param>
    /// <param name="currency">Currency of the policy.</param>
    /// <param name="inceptionDate">First day of cover.</param>
    /// <param name="expiryDate">Last day of cover; not before <paramref name="inceptionDate"/>.</param>
    /// <param name="cancellationDate">Cancellation date, if any; not checked (the coverage rules read it).</param>
    /// <param name="excess">Policy excess, in <paramref name="currency"/>, zero or more.</param>
    /// <exception cref="ArgumentNullException"><paramref name="market"/>, <paramref name="currency"/> or <paramref name="excess"/> is null.</exception>
    /// <exception cref="ArgumentException">The excess currency differs from <paramref name="currency"/>, or <paramref name="expiryDate"/> is before <paramref name="inceptionDate"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="excess"/> is negative.</exception>
    public PolicyTerms(
        Guid policyId,
        LineOfBusiness line,
        MarketCode market,
        Currency currency,
        DateOnly inceptionDate,
        DateOnly expiryDate,
        DateOnly? cancellationDate,
        Money excess)
    {
        ArgumentNullException.ThrowIfNull(market);
        ArgumentNullException.ThrowIfNull(currency);
        ArgumentNullException.ThrowIfNull(excess);

        if (excess.Currency != currency)
        {
            throw new ArgumentException(
                $"Excess currency {excess.Currency} differs from policy currency {currency}.",
                nameof(excess));
        }

        if (expiryDate < inceptionDate)
        {
            throw new ArgumentException(
                $"Expiry date {expiryDate:yyyy-MM-dd} is before inception date {inceptionDate:yyyy-MM-dd}.",
                nameof(expiryDate));
        }

        if (excess.IsNegative())
        {
            throw new ArgumentOutOfRangeException(nameof(excess), excess.Amount, "Excess must not be negative.");
        }

        PolicyId = policyId;
        Line = line;
        Market = market;
        Currency = currency;
        InceptionDate = inceptionDate;
        ExpiryDate = expiryDate;
        CancellationDate = cancellationDate;
        Excess = excess;
    }

    /// <summary>The policy's id.</summary>
    public Guid PolicyId { get; }

    /// <summary>Line of business.</summary>
    public LineOfBusiness Line { get; }

    /// <summary>Market of the policy.</summary>
    public MarketCode Market { get; }

    /// <summary>Currency of the policy.</summary>
    public Currency Currency { get; }

    /// <summary>First day of cover.</summary>
    public DateOnly InceptionDate { get; }

    /// <summary>Last day of cover.</summary>
    public DateOnly ExpiryDate { get; }

    /// <summary>Cancellation date, if the policy was cancelled.</summary>
    public DateOnly? CancellationDate { get; }

    /// <summary>Policy excess.</summary>
    public Money Excess { get; }
}
