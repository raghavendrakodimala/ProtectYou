using System.Globalization;

namespace ProtectYou.Infrastructure.Text;

/// <summary>
/// The checked supported languages (LD-29; LLD-2.11 "Culture wiring", R7.1-1), for Infrastructure consumers that use
/// the default language (letters, the reference-label start-up check). Built and registered as a singleton by
/// <c>Program</c> only, from the result of the Api's supported-languages check; no other Api type references it
/// (T-LINK). The Api reads the default language from <c>RequestLocalizationOptions</c> instead.
/// </summary>
public sealed class TextLanguages
{
    /// <summary>Creates the language set from the checked list.</summary>
    /// <param name="supported">The checked languages in configured order; the first is the default.</param>
    public TextLanguages(IReadOnlyList<CultureInfo> supported)
    {
        ArgumentNullException.ThrowIfNull(supported);
        ArgumentOutOfRangeException.ThrowIfZero(supported.Count);

        Supported = supported;
    }

    /// <summary>The default language: the first supported language, equal to the neutral resources language.</summary>
    public CultureInfo Default => Supported[0];

    /// <summary>Every supported language in configured order.</summary>
    public IReadOnlyList<CultureInfo> Supported { get; }
}
