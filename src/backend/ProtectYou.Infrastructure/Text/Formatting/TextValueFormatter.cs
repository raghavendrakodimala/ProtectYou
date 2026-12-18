using System.Globalization;
using System.Text;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Infrastructure.Text.Formatting;

/// <summary>
/// Formats one typed template argument by its kind (LLD-2.11 "Values by kind", LD-25, LD-29, H52). The output never
/// depends on the current culture: every format passes <see cref="CultureInfo.InvariantCulture"/> and amount
/// separators are inserted by code, so ICU data or invariant-globalization mode cannot change it.
/// </summary>
/// <remarks>
/// <list type="table">
/// <item><term>Text, Code</term><description>the string as is.</description></item>
/// <item><term>Number</term><description>invariant integer, no grouping (<c>1000</c>).</description></item>
/// <item><term>Amount</term><description><c>"{ISO code} {amount}"</c> joined by a plain space (U+0020), exactly the
/// currency's minor units, <c>.</c> decimal point, <c>,</c> grouping: Indian (3, then 2s) for <c>INR</c>, 3s otherwise;
/// a negative amount puts <c>-</c> (U+002D) right before the digits (<c>GBP -1,250.00</c>); zero never carries a
/// sign (HLD-6.7, DOM-100, R7.1-7, E-T9.03).</description></item>
/// <item><term>Date</term><description><c>d MMM yyyy</c>, invariant month abbreviations (<c>14 Dec 2026</c>).</description></item>
/// <item><term>Instant</term><description>converted to UTC, then the spec: <c>time</c> → <c>HH:mm</c>, <c>date</c> →
/// <c>d MMM yyyy</c>, <c>dateTime</c> → <c>d MMM yyyy HH:mm</c>; a missing spec is malformed.</description></item>
/// <item><term>Enum</term><description><see cref="ITextValueContext.EnumName"/>.</description></item>
/// <item><term>Label</term><description><see cref="ITextValueContext.ReferenceLabel"/> with
/// <see cref="MessageArg.LabelKind"/> and the code in <see cref="MessageArg.Value"/> (r7.5, G2).</description></item>
/// </list>
/// A spec is valid only on an instant. Part of the linked formatter set (HLD-5.3, T-LINK): pure, BCL and public
/// Domain types only.
/// </remarks>
internal static class TextValueFormatter
{
    /// <summary>The instant spec for <c>HH:mm</c>.</summary>
    internal const string TimeSpec = "time";

    /// <summary>The instant spec for <c>d MMM yyyy</c>.</summary>
    internal const string DateSpec = "date";

    /// <summary>The instant spec for <c>d MMM yyyy HH:mm</c>.</summary>
    internal const string DateTimeSpec = "dateTime";

    private const string DatePattern = "d MMM yyyy";
    private const string TimePattern = "HH:mm";
    private const string DateTimePattern = "d MMM yyyy HH:mm";
    private const string IndianRupee = "INR";

    /// <summary>Formats one argument by its kind.</summary>
    /// <param name="arg">The typed argument.</param>
    /// <param name="spec">The placeholder spec (<c>time</c>, <c>date</c>, <c>dateTime</c>), or null.</param>
    /// <param name="ctx">The host context (minor units, enum names, reference labels).</param>
    /// <returns>The formatted value.</returns>
    /// <exception cref="TemplateFormatException">The spec does not fit the argument's kind (a spec on a non-instant,
    /// or no spec on an instant); the message names the argument only, never its value.</exception>
    public static string Format(MessageArg arg, string? spec, ITextValueContext ctx)
    {
        ArgumentNullException.ThrowIfNull(arg);
        ArgumentNullException.ThrowIfNull(ctx);

        if (FitsSpec(arg.Kind, spec) is false)
        {
            throw new TemplateFormatException(spec is null
                ? $"Placeholder '{arg.Name}' is an instant and needs a format (time, date or dateTime)."
                : $"Placeholder '{arg.Name}' has format '{spec}', which a {arg.Kind} value cannot take.");
        }

        return arg.Kind switch
        {
            MessageArgKind.Text or MessageArgKind.Code => (string)arg.Value,
            MessageArgKind.Number => ((long)arg.Value).ToString(CultureInfo.InvariantCulture),
            MessageArgKind.Amount => FormatAmount((Money)arg.Value, ctx),
            MessageArgKind.Date => ((DateOnly)arg.Value).ToString(DatePattern, CultureInfo.InvariantCulture),
            MessageArgKind.Instant => FormatInstant((DateTimeOffset)arg.Value, spec!),
            MessageArgKind.Enum => ctx.EnumName((Enum)arg.Value)
                ?? throw new InvalidOperationException($"The text context returned no name for placeholder '{arg.Name}'."),
            MessageArgKind.Label => ctx.ReferenceLabel(
                    arg.LabelKind ?? throw new InvalidOperationException($"Label placeholder '{arg.Name}' has no label kind."),
                    (string)arg.Value)
                ?? throw new InvalidOperationException($"The text context returned no label for placeholder '{arg.Name}'."),
            _ => throw new InvalidOperationException($"Placeholder '{arg.Name}' has an unknown kind."),
        };
    }

    /// <summary>Whether a spec (or its absence) fits a kind: instants need one, every other kind takes none.</summary>
    internal static bool FitsSpec(MessageArgKind kind, string? spec) =>
        kind == MessageArgKind.Instant ? spec is TimeSpec or DateSpec or DateTimeSpec : spec is null;

    private static string FormatInstant(DateTimeOffset value, string spec)
    {
        var pattern = spec switch
        {
            TimeSpec => TimePattern,
            DateSpec => DatePattern,
            _ => DateTimePattern,
        };

        return value.ToUniversalTime().ToString(pattern, CultureInfo.InvariantCulture);
    }

    private static string FormatAmount(Money money, ITextValueContext ctx)
    {
        var code = money.Currency.Code;
        var minorUnits = ctx.MinorUnits(code);
        if (minorUnits is < 0 or > 4)
        {
            throw new InvalidOperationException($"Currency '{code}' has {minorUnits} minor units; expected 0 to 4.");
        }

        var digits = Math.Abs(money.Amount).ToString("F" + minorUnits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        var point = digits.IndexOf('.', StringComparison.Ordinal);
        var integer = point < 0 ? digits : digits[..point];
        var fraction = point < 0 ? string.Empty : digits[point..];

        var output = new StringBuilder(code.Length + digits.Length + 8);
        output.Append(code).Append(' ');

        if (money.Amount < 0 && digits.AsSpan().ContainsAnyExcept('0', '.'))
        {
            output.Append('-');
        }

        AppendGrouped(output, integer, indian: code == IndianRupee);
        output.Append(fraction);
        return output.ToString();
    }

    /// <summary>Appends integer digits with <c>,</c> separators: the last group has 3 digits; earlier groups have
    /// 2 (Indian grouping) or 3.</summary>
    private static void AppendGrouped(StringBuilder output, string integer, bool indian)
    {
        if (integer.Length <= 3)
        {
            output.Append(integer);
            return;
        }

        var head = integer[..^3];
        var size = indian ? 2 : 3;
        var first = head.Length % size;
        if (first == 0)
        {
            first = size;
        }

        output.Append(head, 0, first);
        for (var i = first; i < head.Length; i += size)
        {
            output.Append(',').Append(head, i, size);
        }

        output.Append(',').Append(integer, integer.Length - 3, 3);
    }
}
