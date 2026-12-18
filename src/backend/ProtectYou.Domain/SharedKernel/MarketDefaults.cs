namespace ProtectYou.Domain.SharedKernel;

/// <summary>
/// The configured defaults of one market (LLD-2.1, LLD-4 <c>Markets[]</c>). Codes and values only (H52, LD-27): the
/// complaints-body line and the reference-date rule label are reference labels in Infrastructure resources.
/// </summary>
public sealed record MarketDefaults
{
    /// <summary>Creates the defaults of a market.</summary>
    /// <param name="code">The market code.</param>
    /// <param name="currency">The market's currency.</param>
    /// <param name="referenceDateRule">The reference-date rule code (<c>Utc</c>, the only implemented rule, DOM-101).</param>
    /// <param name="pickUpOverdueHours">Clock hours after reporting before a <c>Lodged</c> claim is overdue (flag c).</param>
    /// <param name="paymentNeedsActionHours">Clock hours a payment may wait before it needs action (flag i).</param>
    public MarketDefaults(
        MarketCode code,
        Currency currency,
        string referenceDateRule,
        int pickUpOverdueHours,
        int paymentNeedsActionHours)
    {
        ArgumentNullException.ThrowIfNull(code);
        ArgumentNullException.ThrowIfNull(currency);
        ArgumentException.ThrowIfNullOrWhiteSpace(referenceDateRule);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pickUpOverdueHours);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(paymentNeedsActionHours);
        Code = code;
        Currency = currency;
        ReferenceDateRule = referenceDateRule;
        PickUpOverdueHours = pickUpOverdueHours;
        PaymentNeedsActionHours = paymentNeedsActionHours;
    }

    /// <summary>The market code.</summary>
    public MarketCode Code { get; }

    /// <summary>The market's currency.</summary>
    public Currency Currency { get; }

    /// <summary>The reference-date rule code (<c>Utc</c>).</summary>
    public string ReferenceDateRule { get; }

    /// <summary>Clock hours after reporting before a <c>Lodged</c> claim is overdue.</summary>
    public int PickUpOverdueHours { get; }

    /// <summary>Clock hours a payment may wait before it needs action.</summary>
    public int PaymentNeedsActionHours { get; }
}
