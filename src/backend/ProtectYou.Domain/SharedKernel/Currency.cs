namespace ProtectYou.Domain.SharedKernel;

/// <summary>
/// ISO 4217 currency code (LLD-2.1, ADR-0011). Holds the code only; minor units always come from
/// <see cref="CurrencyTable"/> (configuration, DOM-16), so a 0- or 3-decimal currency needs no code change.
/// Persistence shape from T1.01 (LD-15); construction added in T2.01.
/// </summary>
public sealed record Currency
{
    /// <summary>For EF Core materialization only (LD-15).</summary>
    private Currency()
    {
    }

    /// <summary>
    /// Creates a currency from its ISO code. The code must be exactly three upper-case ASCII letters; anything else
    /// is a programming or configuration error (the configured codes are validated at start-up, HLD-6.6), so it throws.
    /// </summary>
    /// <param name="code">The three-letter ISO 4217 code, for example <c>GBP</c>.</param>
    /// <exception cref="ArgumentException">The code is not three upper-case ASCII letters.</exception>
    public Currency(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        if (!IsIsoCode(code))
        {
            throw new ArgumentException("A currency code is exactly three upper-case ASCII letters.", nameof(code));
        }

        Code = code;
    }

    /// <summary>The three-letter ISO code, stored as <c>char(3)</c>.</summary>
    public string Code { get; private set; } = null!;

    /// <inheritdoc />
    public override string ToString() => Code;

    private static bool IsIsoCode(string code) =>
        code.Length == 3 && code.All(static c => c is >= 'A' and <= 'Z');
}
