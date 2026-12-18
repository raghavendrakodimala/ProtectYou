namespace ProtectYou.Domain.SharedKernel;

/// <summary>
/// The kind of a <see cref="MessageArg"/> value (LLD-2.1, LD-23, H52). The kind decides how the Api or Infrastructure
/// formats the value into a resource template (LLD-2.11 "Values by kind"); the Domain only states the kind.
/// </summary>
public enum MessageArgKind
{
    /// <summary>A data string inserted as is (a display name, a claim number).</summary>
    Text,

    /// <summary>A code inserted verbatim (market, currency).</summary>
    Code,

    /// <summary>A whole number.</summary>
    Number,

    /// <summary>An amount of money.</summary>
    Amount,

    /// <summary>A calendar date.</summary>
    Date,

    /// <summary>An instant (formatted in UTC with a spec).</summary>
    Instant,

    /// <summary>An enumeration value, resolved through a value-name entry (LD-26).</summary>
    Enum,

    /// <summary>A configured code whose display text is a reference label (letters only, LD-27).</summary>
    Label,
}
