namespace ProtectYou.Domain.SharedKernel;

/// <summary>
/// Market code (LLD-2.1, HLD-6.6, ADR-0012). Table-driven: no check constraint lists a market (SA-Q4), and no market
/// list is fixed in code; the configured markets are validated at start-up.
/// Persistence shape (T1.01, LD-15); construction added in T2.02 (the business defaults snapshot is keyed by it).
/// </summary>
public sealed record MarketCode
{
    /// <summary>For EF Core materialization only (LD-15).</summary>
    private MarketCode()
    {
    }

    /// <summary>Creates a market code from its configured value (verbatim, case-sensitive).</summary>
    /// <param name="value">The market code, for example <c>UK</c>.</param>
    /// <exception cref="ArgumentException">The value is empty or white space.</exception>
    public MarketCode(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        Value = value;
    }

    /// <summary>The market code, stored as <c>text</c>.</summary>
    public string Value { get; private set; } = null!;

    /// <inheritdoc />
    public override string ToString() => Value;
}
