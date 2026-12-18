using System.Collections.ObjectModel;
using System.Globalization;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Audit;

/// <summary>
/// Builds a non-personal <see cref="AuditSummary"/> from typed inputs only (LLD-2.3, LLD-2.10, LD-12; INV-41,
/// DOM-45, FR-112): enums, money, dates, codes, numbers, references and staff ids, never free text. Every token must
/// be in the closed list of <see cref="AuditFields"/> and be written by the method of its kind; anything else is a
/// programming error and throws <see cref="ArgumentException"/>. Changes come only from <see cref="Status"/>,
/// <see cref="Assignee"/>, <see cref="Money"/> and <see cref="Date"/>; <c>Code</c> writes only Facts. Stored values are
/// invariant: enum member names, <see cref="Guid"/> in "D" format, money as <c>"{ISO} {amount}"</c> with exactly the
/// currency's minor units (from <see cref="CurrencyTable"/>, <c>.</c> decimal point, no grouping) and dates as
/// <c>yyyy-MM-dd</c>. Each token is written at most once.
/// </summary>
public sealed class AuditSummaryBuilder
{
    private readonly CurrencyTable _currencies;
    private readonly List<AuditChange> _changes = [];
    private readonly Dictionary<string, string> _facts = new(StringComparer.Ordinal);
    private readonly HashSet<string> _written = new(StringComparer.Ordinal);

    /// <summary>Creates an empty builder.</summary>
    /// <param name="currencies">The configured currency table: the source of each currency's minor units (DOM-16).</param>
    public AuditSummaryBuilder(CurrencyTable currencies)
    {
        ArgumentNullException.ThrowIfNull(currencies);
        _currencies = currencies;
    }

    /// <summary>Records the claim status change (token <see cref="AuditFields.Status"/>).</summary>
    /// <exception cref="ArgumentOutOfRangeException">A value is not a defined <see cref="ClaimStatus"/>.</exception>
    public AuditSummaryBuilder Status(ClaimStatus before, ClaimStatus after)
    {
        var storedBefore = EnumName(before, nameof(before));
        var storedAfter = EnumName(after, nameof(after));
        var field = Mark(AuditFields.Status, AuditTokenKind.Status);
        _changes.Add(new AuditChange(field, storedBefore, storedAfter));
        return this;
    }

    /// <summary>Records the assignee change as staff ids (token <see cref="AuditFields.Assignee"/>).</summary>
    /// <param name="before">The previous assignee, or <see langword="null"/> when unassigned.</param>
    /// <param name="after">The new assignee.</param>
    public AuditSummaryBuilder Assignee(Guid? before, Guid after)
    {
        var field = Mark(AuditFields.Assignee, AuditTokenKind.Assignee);
        _changes.Add(new AuditChange(field, before?.ToString("D"), after.ToString("D")));
        return this;
    }

    /// <summary>
    /// Records a money change (tokens <see cref="AuditFields.Total"/>, <see cref="AuditFields.Delta"/>,
    /// <see cref="AuditFields.Gross"/>, <see cref="AuditFields.Excess"/>, <see cref="AuditFields.Net"/>, release amount).
    /// For a release amount (R7.5-1) <paramref name="before"/> must be <see langword="null"/> and
    /// <paramref name="after"/> the positive amount released.
    /// </summary>
    /// <param name="field">A money token from <see cref="AuditFields"/>.</param>
    /// <param name="before">The previous amount, or <see langword="null"/> when absent or recorded once.</param>
    /// <param name="after">The new amount.</param>
    /// <exception cref="ArgumentException">The token is not a money token, or a release amount breaks R7.5-1.</exception>
    /// <exception cref="InvalidOperationException">The amounts differ in currency, a currency is not configured, or an
    /// amount has more decimals than its currency's minor units (programming errors, DOM-16, DOM-17).</exception>
    public AuditSummaryBuilder Money(string field, Money? before, Money after)
    {
        ArgumentNullException.ThrowIfNull(after);
        var token = Peek(field, AuditTokenKind.Money);
        if (before is not null && before.Currency != after.Currency)
        {
            throw new InvalidOperationException(
                $"Audit money '{token}' cannot change from {before.Currency.Code} to {after.Currency.Code}.");
        }

        if (AuditFields.IsReleaseAmount(token) && (before is not null || !after.IsPositive()))
        {
            throw new ArgumentException(
                $"'{token}' records the positive amount released, with no previous amount (R7.5-1).", nameof(field));
        }

        var change = new AuditChange(token, before is null ? null : Stored(before), Stored(after));
        _changes.Add(change);
        _written.Add(token);
        return this;
    }

    /// <summary>Records a calendar date change (token <see cref="AuditFields.FollowUpDate"/>).</summary>
    /// <param name="field">A date token from <see cref="AuditFields"/>.</param>
    /// <param name="before">The previous date, or <see langword="null"/> when none.</param>
    /// <param name="after">The new date, or <see langword="null"/> when cleared.</param>
    /// <exception cref="ArgumentException">The token is not a date token, or both dates are <see langword="null"/>.</exception>
    public AuditSummaryBuilder Date(string field, DateOnly? before, DateOnly? after)
    {
        var token = Peek(field, AuditTokenKind.Date);
        if (before is null && after is null)
        {
            throw new ArgumentException($"'{token}' needs a previous or a new date.", nameof(field));
        }

        _changes.Add(new AuditChange(token, StoredDate(before), StoredDate(after)));
        _written.Add(token);
        return this;
    }

    /// <summary>
    /// Records a code fact (reference code, claim number, payment number, payment reference, failure reason). The code
    /// is a single token: empty values and values with white space or control characters are refused, so free text
    /// cannot be written (INV-41). Never produces a Change.
    /// </summary>
    /// <param name="field">A fact token from <see cref="AuditFields"/>.</param>
    /// <param name="code">The code.</param>
    /// <exception cref="ArgumentException">The token is not a fact token, or the value is not a code.</exception>
    public AuditSummaryBuilder Code(string field, string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        if (code.Length == 0 || code.Any(static c => char.IsWhiteSpace(c) || char.IsControl(c)))
        {
            throw new ArgumentException("An audit fact is a code, never text.", nameof(code));
        }

        return Fact(field, code);
    }

    /// <summary>Records an enum fact as its member name (for example <see cref="AuditFields.Outcome"/>).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a defined member.</exception>
    public AuditSummaryBuilder Code<TEnum>(string field, TEnum value)
        where TEnum : struct, Enum => Fact(field, EnumName(value, nameof(value)));

    /// <summary>Records a boolean fact as <c>true</c>/<c>false</c> (for example <see cref="AuditFields.CoverageAlert"/>).</summary>
    public AuditSummaryBuilder Code(string field, bool value) => Fact(field, value ? "true" : "false");

    /// <summary>Records a count fact, invariant (for example <see cref="AuditFields.ReopenCount"/>).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The count is negative.</exception>
    public AuditSummaryBuilder Code(string field, int value) => Code(field, (long)value);

    /// <summary>Records a count fact, invariant (for example <see cref="AuditFields.SizeBytes"/>).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The count is negative.</exception>
    public AuditSummaryBuilder Code(string field, long value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        return Fact(field, value.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Records an identifier fact in "D" format (for example <see cref="AuditFields.RepairerId"/>).</summary>
    public AuditSummaryBuilder Code(string field, Guid value) => Fact(field, value.ToString("D"));

    /// <summary>
    /// Records an identifier-list fact: ids in "D" format joined by <c>,</c> (<see cref="AuditFields.AttachmentDocumentIds"/>).
    /// An empty list is refused: callers leave the token out instead (T2.14 audit, decided by lead-engineer, 2026-12-16).
    /// </summary>
    /// <exception cref="ArgumentException">The collection is empty.</exception>
    public AuditSummaryBuilder Code(string field, IReadOnlyCollection<Guid> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (values.Count == 0)
        {
            throw new ArgumentException("An identifier list needs at least one id; leave the token out instead.", nameof(values));
        }

        return Fact(field, string.Join(',', values.Select(static id => id.ToString("D"))));
    }

    /// <summary>The summary of everything recorded so far; the builder can go on being used.</summary>
    public AuditSummary Build() =>
        new(
            _changes.ToArray().AsReadOnly(),
            new ReadOnlyDictionary<string, string>(new Dictionary<string, string>(_facts, StringComparer.Ordinal)));

    private AuditSummaryBuilder Fact(string field, string value)
    {
        var token = Mark(field, AuditTokenKind.Fact);
        _facts.Add(token, value);
        return this;
    }

    /// <summary>Checks the token and its kind, and marks it written.</summary>
    private string Mark(string field, AuditTokenKind kind)
    {
        var token = Peek(field, kind);
        _written.Add(token);
        return token;
    }

    /// <summary>Checks the token is in the closed list, has the given kind and is not yet written (INV-41).</summary>
    private string Peek(string field, AuditTokenKind kind)
    {
        ArgumentNullException.ThrowIfNull(field);
        var actual = AuditFields.KindOf(field)
            ?? throw new ArgumentException($"'{field}' is not an audit summary token.", nameof(field));
        if (actual != kind)
        {
            throw new ArgumentException($"'{field}' is a {actual} token and cannot be written as {kind}.", nameof(field));
        }

        if (_written.Contains(field))
        {
            throw new ArgumentException($"'{field}' is already in the summary.", nameof(field));
        }

        return field;
    }

    private string Stored(Money money)
    {
        var minorUnits = _currencies.MinorUnits(money.Currency);
        if (decimal.Round(money.Amount, minorUnits) != money.Amount)
        {
            throw new InvalidOperationException(
                $"An amount in {money.Currency.Code} has more than {minorUnits} decimals.");
        }

        var amount = money.Amount.ToString("F" + minorUnits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        return $"{money.Currency.Code} {amount}";
    }

    private static string? StoredDate(DateOnly? date) =>
        date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string EnumName<TEnum>(TEnum value, string paramName)
        where TEnum : struct, Enum =>
        Enum.IsDefined(value)
            ? value.ToString()
            : throw new ArgumentOutOfRangeException(paramName, value, $"Not a defined {typeof(TEnum).Name}.");
}
