using ProtectYou.Application.Common;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Text.Formatting;

namespace ProtectYou.Infrastructure.Text;

/// <summary>
/// The letters' <see cref="ITextValueContext"/> (LLD-2.11 "Values by kind", LD-24, LD-25, LD-27; H52): minor units from
/// <see cref="IBusinessDefaults"/>, reference labels from <see cref="ReferenceLabels"/> in the default language from
/// <see cref="TextLanguages"/> (letters are always in the default language, HLD-6.15), and no enumeration names (no
/// letter template takes one, LLD-2.9). Lives outside <c>Text/Formatting</c>, so nothing it uses is linked (T-LINK).
/// </summary>
/// <param name="defaults">The business defaults (currency minor units).</param>
/// <param name="labels">The configured-code labels.</param>
/// <param name="languages">The checked languages (the default language).</param>
internal sealed class LetterTextValueContext(IBusinessDefaults defaults, ReferenceLabels labels, TextLanguages languages) : ITextValueContext
{
    private readonly IBusinessDefaults defaults = defaults ?? throw new ArgumentNullException(nameof(defaults));
    private readonly ReferenceLabels labels = labels ?? throw new ArgumentNullException(nameof(labels));
    private readonly TextLanguages languages = languages ?? throw new ArgumentNullException(nameof(languages));

    /// <inheritdoc />
    public int MinorUnits(string currency) => defaults.Current.Currencies.MinorUnits(new Currency(currency));

    /// <inheritdoc />
    /// <exception cref="NotSupportedException">Always: no letter template takes an enumeration value (LLD-2.9).</exception>
    public string EnumName(Enum value) =>
        throw new NotSupportedException("Letter templates take no enumeration value (LLD-2.9).");

    /// <inheritdoc />
    /// <exception cref="LetterRenderException">The default-language label is missing or blank (key named, never a value).</exception>
    public string ReferenceLabel(ReferenceLabelKind kind, string code)
    {
        if (labels.TryGet(kind, code, languages.Default, out var label))
        {
            return label;
        }

        var key = ReferenceLabels.Key(kind, code);
        throw new LetterRenderException($"Reference label '{key}' is missing.", key, innerException: null);
    }
}
