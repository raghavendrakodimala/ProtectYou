namespace ProtectYou.Domain.SharedKernel;

/// <summary>
/// The configured currency table: ISO code → minor units (LLD-2.1, HLD-6.6, DOM-16, ADR-0011). Built from the
/// <c>BusinessDefaults</c> configuration (validated at start-up: codes unique, three upper-case letters, minor units
/// 0–4) and handed to the Domain inside the business defaults snapshot. Immutable.
/// </summary>
public sealed class CurrencyTable
{
    /// <summary>The largest scale the <c>numeric(18,4)</c> money columns store.</summary>
    private const int MaxMinorUnits = 4;

    private readonly Dictionary<string, int> _minorUnits;

    /// <summary>Creates the table from configured entries.</summary>
    /// <param name="minorUnitsByCode">Minor units per ISO code.</param>
    /// <exception cref="ArgumentException">A code is not three upper-case ASCII letters.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Minor units are outside 0–4.</exception>
    public CurrencyTable(IReadOnlyDictionary<string, int> minorUnitsByCode)
    {
        ArgumentNullException.ThrowIfNull(minorUnitsByCode);
        _minorUnits = new Dictionary<string, int>(minorUnitsByCode.Count, StringComparer.Ordinal);
        foreach (var (code, minorUnits) in minorUnitsByCode)
        {
            var currency = new Currency(code);
            ArgumentOutOfRangeException.ThrowIfNegative(minorUnits, nameof(minorUnitsByCode));
            ArgumentOutOfRangeException.ThrowIfGreaterThan(minorUnits, MaxMinorUnits, nameof(minorUnitsByCode));
            _minorUnits.Add(currency.Code, minorUnits);
        }
    }

    /// <summary>The minor units (ISO 4217 decimal places) of a configured currency.</summary>
    /// <exception cref="InvalidOperationException">The currency is not in the table (a programming error: every
    /// claim's currency comes from a configured market, HLD-6.6).</exception>
    public int MinorUnits(Currency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        return _minorUnits.TryGetValue(currency.Code, out var minorUnits)
            ? minorUnits
            : throw new InvalidOperationException($"Currency {currency.Code} is not in the currency table.");
    }

    /// <summary>Whether the ISO code is a configured currency (ordinal, case-sensitive).</summary>
    public bool Contains(string code) => code is not null && _minorUnits.ContainsKey(code);
}
