using System.Globalization;
using System.Text.RegularExpressions;

namespace ProtectYou.Domain.SharedKernel;

/// <summary>
/// An exact amount in one currency (LLD-2.1, HLD-6.7, ADR-0011), stored as <c>numeric(18,4)</c> plus <c>char(3)</c>.
/// Arithmetic and comparison are defined only between amounts in the same currency; a mismatch is a programming
/// error and throws <see cref="InvalidOperationException"/>, never a refusal (DOM-17). <c>decimal</c> only: no
/// <c>double</c>/<c>float</c> in any money path (DOM-14).
/// Persistence shape from T1.01 (LD-15); behaviour added in T2.01; <see cref="Parse"/> added in T2.02.
/// </summary>
public sealed partial record Money
{
    /// <summary>The most integer digits an amount may have: the <c>numeric(18,4)</c> column bound (SAR-1-19).</summary>
    private const int MaxIntegerDigits = 14;

    /// <summary>For EF Core materialization only (LD-15).</summary>
    private Money()
    {
    }

    /// <summary>Creates an amount in a currency (HLD-6.7). Input text is parsed through <c>Parse</c>, never here.</summary>
    /// <param name="amount">The exact amount.</param>
    /// <param name="currency">The currency of the amount.</param>
    public Money(decimal amount, Currency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        Amount = amount;
        Currency = currency;
    }

    /// <summary>The amount.</summary>
    public decimal Amount { get; private set; }

    /// <summary>The currency of <see cref="Amount"/>.</summary>
    public Currency Currency { get; private set; } = null!;

    /// <summary>
    /// Parses an entered amount (INV-25, DOM-16, DOM-100, FR-120): only digits with at most one decimal point
    /// (<c>^[0-9]+(\.[0-9]+)?$</c>), at most 14 integer digits, and no more decimals than the currency's minor units.
    /// Signs, spaces, group separators, exponents and anything else are refused with <c>AMOUNT_INVALID</c>
    /// (arguments <c>currency</c>, <c>minorUnits</c>). Culture-independent (LD-29).
    /// </summary>
    /// <param name="raw">The entered amount.</param>
    /// <param name="currency">The claim's currency.</param>
    /// <param name="minorUnits">The currency's minor units, from <see cref="CurrencyTable"/> (0–4).</param>
    public static Result<Money> Parse(string raw, Currency currency, int minorUnits)
    {
        ArgumentNullException.ThrowIfNull(currency);
        ArgumentOutOfRangeException.ThrowIfNegative(minorUnits);

        var match = raw is null ? Match.Empty : AmountPattern().Match(raw);
        if (!match.Success
            || match.Groups["integer"].Length > MaxIntegerDigits
            || match.Groups["fraction"].Length > minorUnits)
        {
            return Result<Money>.Failure(DomainErrors.AmountInvalid(currency, minorUnits));
        }

        var amount = decimal.Parse(raw!, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        return Result<Money>.Success(new Money(amount, currency));
    }

    /// <summary>Zero in the given currency.</summary>
    public static Money Zero(Currency currency) => new(0m, currency);

    /// <summary>The sum of this amount and <paramref name="other"/>.</summary>
    /// <exception cref="InvalidOperationException">The currencies differ (DOM-17).</exception>
    public Money Add(Money other)
    {
        EnsureSameCurrency(other);
        return new Money(Amount + other.Amount, Currency);
    }

    /// <summary>This amount minus <paramref name="other"/>.</summary>
    /// <exception cref="InvalidOperationException">The currencies differ (DOM-17).</exception>
    public Money Subtract(Money other)
    {
        EnsureSameCurrency(other);
        return new Money(Amount - other.Amount, Currency);
    }

    /// <summary>The smaller of this amount and <paramref name="other"/> (this one when equal).</summary>
    /// <exception cref="InvalidOperationException">The currencies differ (DOM-17).</exception>
    public Money Min(Money other) => CompareTo(other) <= 0 ? this : other;

    /// <summary>Whether the amount is above zero.</summary>
    public bool IsPositive() => Amount > 0m;

    /// <summary>Whether the amount is below zero.</summary>
    public bool IsNegative() => Amount < 0m;

    /// <summary>Compares the amounts: negative when this is smaller, zero when equal, positive when larger.</summary>
    /// <exception cref="InvalidOperationException">The currencies differ (DOM-17).</exception>
    public int CompareTo(Money other)
    {
        EnsureSameCurrency(other);
        return Amount.CompareTo(other.Amount);
    }

    private void EnsureSameCurrency(Money other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (other.Currency != Currency)
        {
            throw new InvalidOperationException(
                $"Money in {Currency.Code} cannot be combined with money in {other.Currency.Code}.");
        }
    }

    /// <summary>ASCII digits only; <c>\z</c> so a trailing line break is refused too.</summary>
    [GeneratedRegex(@"^(?<integer>[0-9]+)(\.(?<fraction>[0-9]+))?\z", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture)]
    private static partial Regex AmountPattern();
}
