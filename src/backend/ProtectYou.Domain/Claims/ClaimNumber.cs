namespace ProtectYou.Domain.Claims;

/// <summary>
/// Claim number, for example <c>AU-MOT-000123</c> (LLD-2.2, FR-124), stored as <c>text</c>. The public identifier in
/// every route; matched exactly after normalisation (trim, upper case; LD-01, FR-11, DOM-107).
/// Persistence shape (T1.02, LD-15); normalisation added in T2.02.
/// </summary>
public sealed record ClaimNumber
{
    /// <summary>For EF Core materialization only (LD-15).</summary>
    private ClaimNumber()
    {
    }

    private ClaimNumber(string value) => Value = value;

    /// <summary>The claim number.</summary>
    public string Value { get; private set; } = null!;

    /// <summary>Normalises an entered claim number: trims it and upper-cases it (culture-invariant, LD-01).</summary>
    /// <param name="raw">The entered or routed claim number.</param>
    public static ClaimNumber Normalize(string raw)
    {
        ArgumentNullException.ThrowIfNull(raw);
        return new ClaimNumber(raw.Trim().ToUpperInvariant());
    }

    /// <inheritdoc />
    public override string ToString() => Value;
}
