using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Policy;

/// <summary>
/// Insurance policy (LLD-2.3); reference data, read-only to the application. Persistence shape (T1.01, LD-15);
/// <see cref="ToTerms"/> projects the policy facts the claim rules read.
/// </summary>
public sealed class Policy
{
    /// <summary>For EF Core materialization only (LD-15).</summary>
    private Policy()
    {
    }

    /// <summary>
    /// Creates a policy row (LLD-2.3 "Creating persisted reference and audit rows from code"; T3.04 B-1). The eight
    /// policy facts arrive as the already-guarded <see cref="PolicyTerms"/> (its constructor owns the dates, the excess
    /// and the excess currency); this factory adds only the remaining row rules. A guard breach is a programming or
    /// seed error and throws.
    /// </summary>
    /// <param name="terms">The policy facts; <see cref="PolicyTerms.PolicyId"/> not <see cref="Guid.Empty"/>.</param>
    /// <param name="policyNumber">Policy number; not null, empty or white space.</param>
    /// <param name="policyholderId">The policyholder; not <see cref="Guid.Empty"/>.</param>
    /// <param name="riskObject">The insured risk object; its kind matches the line (Motor: vehicle, Property: property; DOM-54).</param>
    /// <param name="sumInsured">Sum insured, if any: in the policy currency and greater than zero (<c>ck_policies_sum_insured</c>).</param>
    /// <returns>The new policy; <see cref="ToTerms"/> returns a value equal to <paramref name="terms"/>.</returns>
    public static Policy Create(PolicyTerms terms, string policyNumber, Guid policyholderId, RiskObject riskObject, Money? sumInsured)
    {
        ArgumentNullException.ThrowIfNull(terms);
        if (terms.PolicyId == Guid.Empty)
        {
            throw new ArgumentException("The policy id must not be empty.", nameof(terms));
        }

        if (policyholderId == Guid.Empty)
        {
            throw new ArgumentException("The policyholder id must not be empty.", nameof(policyholderId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(policyNumber);
        ArgumentNullException.ThrowIfNull(riskObject);

        var expectedKind = terms.Line switch
        {
            LineOfBusiness.Motor => RiskObjectKind.Vehicle,
            LineOfBusiness.Property => RiskObjectKind.Property,
            _ => throw new ArgumentOutOfRangeException(nameof(terms), terms.Line, "The line of business is not defined."),
        };
        if (riskObject.Kind != expectedKind)
        {
            throw new ArgumentException(
                $"A {terms.Line} policy needs a {expectedKind} risk object, not {riskObject.Kind}.",
                nameof(riskObject));
        }

        if (sumInsured is not null)
        {
            if (sumInsured.Currency != terms.Currency)
            {
                throw new ArgumentException(
                    $"Sum insured currency {sumInsured.Currency} differs from policy currency {terms.Currency}.",
                    nameof(sumInsured));
            }

            if (!sumInsured.IsPositive())
            {
                throw new ArgumentOutOfRangeException(nameof(sumInsured), sumInsured.Amount, "Sum insured must be greater than zero.");
            }
        }

        return new Policy
        {
            Id = terms.PolicyId,
            PolicyNumber = policyNumber,
            Line = terms.Line,
            Market = terms.Market,
            Currency = terms.Currency,
            InceptionDate = terms.InceptionDate,
            ExpiryDate = terms.ExpiryDate,
            CancellationDate = terms.CancellationDate,
            Excess = terms.Excess,
            SumInsured = sumInsured,
            PolicyholderId = policyholderId,
            RiskObject = riskObject,
        };
    }

    /// <summary>Identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>Policy number (unique).</summary>
    public string PolicyNumber { get; private set; } = null!;

    /// <summary>Line of business.</summary>
    public LineOfBusiness Line { get; private set; }

    /// <summary>Market of the policy.</summary>
    public MarketCode Market { get; private set; } = null!;

    /// <summary>Currency of the policy.</summary>
    public Currency Currency { get; private set; } = null!;

    /// <summary>First day of cover.</summary>
    public DateOnly InceptionDate { get; private set; }

    /// <summary>Last day of cover.</summary>
    public DateOnly ExpiryDate { get; private set; }

    /// <summary>Cancellation date, if the policy was cancelled.</summary>
    public DateOnly? CancellationDate { get; private set; }

    /// <summary>Policy excess.</summary>
    public Money Excess { get; private set; } = null!;

    /// <summary>Sum insured, if any.</summary>
    public Money? SumInsured { get; private set; }

    /// <summary>The policyholder.</summary>
    public Guid PolicyholderId { get; private set; }

    /// <summary>The insured risk object.</summary>
    public RiskObject RiskObject { get; private set; } = null!;

    /// <summary>
    /// Projects the policy facts the claim rules read (LLD-2.3 r7.5 note, CP-4): copies the eight members
    /// (<see cref="Id"/> becomes <see cref="PolicyTerms.PolicyId"/>) and adds no rule.
    /// </summary>
    /// <returns>The policy terms.</returns>
    public PolicyTerms ToTerms() =>
        new(Id, Line, Market, Currency, InceptionDate, ExpiryDate, CancellationDate, Excess);
}
