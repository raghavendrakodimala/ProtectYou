using System.Globalization;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.Common;

/// <summary>
/// <c>MoneyDto</c>, the wire money shape (API contracts "DTOs"; HLD-6.7): the amount as a decimal string with the
/// currency's minor units, and the ISO currency code.
/// </summary>
/// <param name="Amount">The amount as a decimal string, for example <c>"2000.00"</c>.</param>
/// <param name="Currency">The ISO currency code.</param>
public sealed record MoneyDto(string Amount, string Currency)
{
    /// <summary>Maps a Domain <see cref="Money"/> field for field, with the currency's minor units.</summary>
    /// <param name="money">The money.</param>
    /// <param name="currencies">The configured currency table.</param>
    /// <returns>The wire money.</returns>
    public static MoneyDto From(Money money, CurrencyTable currencies)
    {
        ArgumentNullException.ThrowIfNull(money);
        ArgumentNullException.ThrowIfNull(currencies);

        return new MoneyDto(
            money.Amount.ToString("F" + currencies.MinorUnits(money.Currency), CultureInfo.InvariantCulture),
            money.Currency.Code);
    }

    /// <summary>Maps an optional money.</summary>
    /// <param name="money">The money, or null.</param>
    /// <param name="currencies">The configured currency table.</param>
    /// <returns>The wire money, or null.</returns>
    public static MoneyDto? FromOrNull(Money? money, CurrencyTable currencies) =>
        money is null ? null : From(money, currencies);
}
