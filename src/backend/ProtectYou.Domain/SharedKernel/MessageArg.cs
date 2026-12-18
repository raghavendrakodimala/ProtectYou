namespace ProtectYou.Domain.SharedKernel;

/// <summary>
/// A named, typed value for a placeholder of a resource template (LLD-2.1, LD-23, H52). It carries no text of its own:
/// the Api or Infrastructure formats <see cref="Value"/> by <see cref="Kind"/> (LLD-2.11). It can only be built through
/// its eight factories, so a value is always one of the eight kinds, and <see cref="Name"/> is always a valid
/// placeholder name (<c>[A-Za-z][A-Za-z0-9]*</c>).
/// </summary>
public sealed class MessageArg
{
    private MessageArg(string name, MessageArgKind kind, object value, ReferenceLabelKind? labelKind = null)
    {
        Name = name;
        Kind = kind;
        Value = value;
        LabelKind = labelKind;
    }

    /// <summary>The placeholder name the value fills.</summary>
    public string Name { get; }

    /// <summary>The kind of <see cref="Value"/>.</summary>
    public MessageArgKind Kind { get; }

    /// <summary>
    /// The value: a <see cref="string"/> (Text, Code), a <see cref="long"/> (Number), a <see cref="Money"/> (Amount),
    /// a <see cref="DateOnly"/> (Date), a <see cref="DateTimeOffset"/> (Instant), the boxed enumeration value (Enum),
    /// or the configured code as a <see cref="string"/> (Label, with its family in <see cref="LabelKind"/>).
    /// </summary>
    public object Value { get; }

    /// <summary>The reference-label family of a <see cref="MessageArgKind.Label"/> argument; null for every other kind
    /// (LLD-2.1 r7.5, G2).</summary>
    public ReferenceLabelKind? LabelKind { get; }

    /// <summary>A data string inserted as is (a display name, a claim number).</summary>
    public static MessageArg Text(string name, string value) =>
        new(ValidName(name), MessageArgKind.Text, value ?? throw new ArgumentNullException(nameof(value)));

    /// <summary>A code inserted verbatim (market, currency).</summary>
    public static MessageArg Code(string name, string code) =>
        new(ValidName(name), MessageArgKind.Code, code ?? throw new ArgumentNullException(nameof(code)));

    /// <summary>A whole number.</summary>
    public static MessageArg Number(string name, long value) => new(ValidName(name), MessageArgKind.Number, value);

    /// <summary>An amount of money.</summary>
    public static MessageArg Amount(string name, Money value) =>
        new(ValidName(name), MessageArgKind.Amount, value ?? throw new ArgumentNullException(nameof(value)));

    /// <summary>A calendar date.</summary>
    public static MessageArg Date(string name, DateOnly value) => new(ValidName(name), MessageArgKind.Date, value);

    /// <summary>An instant.</summary>
    public static MessageArg Instant(string name, DateTimeOffset value) => new(ValidName(name), MessageArgKind.Instant, value);

    /// <summary>An enumeration value, resolved through its value-name entry (LD-26).</summary>
    public static MessageArg Enum<T>(string name, T value)
        where T : struct, System.Enum =>
        new(ValidName(name), MessageArgKind.Enum, value);

    /// <summary>A configured code whose display text is a reference label (letters only, LD-27).</summary>
    public static MessageArg Label(string name, ReferenceLabelKind kind, string code) =>
        new(ValidName(name), MessageArgKind.Label, code ?? throw new ArgumentNullException(nameof(code)), kind);

    private static string ValidName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (name.Length == 0 || !char.IsAsciiLetter(name[0]) || !name.All(char.IsAsciiLetterOrDigit))
        {
            throw new ArgumentException("A placeholder name is an ASCII letter followed by ASCII letters or digits.", nameof(name));
        }

        return name;
    }
}
