using ProtectYou.Domain.Policy;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Tests.Support;

/// <summary>
/// Builds <see cref="PolicyTerms"/> for Domain tests (T2.02a; LLD-2.2 r7.5 note) through its public constructor.
/// Defaults: a UK Motor policy in GBP, cover 2025-06-01 to 2026-05-31, not cancelled, excess GBP 250.00.
/// </summary>
internal sealed class PolicyTermsBuilder
{
    /// <summary>Default market code.</summary>
    public const string DefaultMarket = "UK";

    /// <summary>Default currency code.</summary>
    public const string DefaultCurrency = "GBP";

    /// <summary>Default excess amount.</summary>
    public const decimal DefaultExcess = 250.00m;

    /// <summary>Default first day of cover.</summary>
    public static readonly DateOnly DefaultInception = new(2025, 6, 1);

    /// <summary>Default last day of cover.</summary>
    public static readonly DateOnly DefaultExpiry = new(2026, 5, 31);

    private Guid policyId = Guid.CreateVersion7();
    private LineOfBusiness line = LineOfBusiness.Motor;
    private MarketCode market = new(DefaultMarket);
    private Currency currency = new(DefaultCurrency);
    private DateOnly inception = DefaultInception;
    private DateOnly expiry = DefaultExpiry;
    private DateOnly? cancellation;
    private decimal excess = DefaultExcess;

    /// <summary>Sets the policy id.</summary>
    /// <param name="value">The policy id.</param>
    /// <returns>This builder.</returns>
    public PolicyTermsBuilder WithPolicyId(Guid value)
    {
        policyId = value;
        return this;
    }

    /// <summary>Sets the line of business.</summary>
    /// <param name="value">The line.</param>
    /// <returns>This builder.</returns>
    public PolicyTermsBuilder WithLine(LineOfBusiness value)
    {
        line = value;
        return this;
    }

    /// <summary>Sets the market and the currency together (a claim's currency is its market's currency).</summary>
    /// <param name="marketCode">The market code.</param>
    /// <param name="currencyCode">The currency code.</param>
    /// <returns>This builder.</returns>
    public PolicyTermsBuilder WithMarket(string marketCode, string currencyCode)
    {
        market = new MarketCode(marketCode);
        currency = new Currency(currencyCode);
        return this;
    }

    /// <summary>Sets the period of cover.</summary>
    /// <param name="inceptionDate">First day of cover.</param>
    /// <param name="expiryDate">Last day of cover.</param>
    /// <returns>This builder.</returns>
    public PolicyTermsBuilder WithCover(DateOnly inceptionDate, DateOnly expiryDate)
    {
        inception = inceptionDate;
        expiry = expiryDate;
        return this;
    }

    /// <summary>Sets the cancellation date.</summary>
    /// <param name="value">The cancellation date, or null.</param>
    /// <returns>This builder.</returns>
    public PolicyTermsBuilder WithCancellation(DateOnly? value)
    {
        cancellation = value;
        return this;
    }

    /// <summary>Sets the excess amount, in the policy currency.</summary>
    /// <param name="amount">The excess amount.</param>
    /// <returns>This builder.</returns>
    public PolicyTermsBuilder WithExcess(decimal amount)
    {
        excess = amount;
        return this;
    }

    /// <summary>Builds the terms.</summary>
    /// <returns>The policy terms.</returns>
    public PolicyTerms Build() =>
        new(policyId, line, market, currency, inception, expiry, cancellation, new Money(excess, currency));
}
