using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Resources;

namespace ProtectYou.Api.Common.Text;

/// <summary>
/// Supported-languages check (LD-29; LLD-2.11 "Culture wiring"; LLD-4 "Localization key"; Security "Environments,
/// binding and start-up checks" step 2b; HLD-6.15, NFR-16, SEC-02). Runs before the host is built and reads
/// <c>Localization:SupportedLanguages</c>; the first entry is the default language.
/// </summary>
/// <remarks>
/// BCL types only (R7.1-1): the check knows no Infrastructure type. <c>Program</c>, the composition root, passes the
/// resource families (the Api families present plus <c>InfrastructureResources.All</c>) and alone turns the result into
/// <c>TextLanguages</c> and <c>RequestLocalizationOptions</c>. Refusal texts are the <c>Startup.*</c> language entries
/// of <c>StartupMessages.resx</c>, read through <see cref="StartupText"/>.
/// </remarks>
public static class SupportedLanguagesCheck
{
    /// <summary>Process exit code when start-up is refused.</summary>
    public const int RefusedExitCode = 1;

    /// <summary>The configuration key of the language list (LLD-4 "Localization key").</summary>
    public const string ConfigurationKey = "Localization:SupportedLanguages";

    /// <summary>
    /// Reads and checks the supported languages. Refuses an empty list, an entry that is not a predefined culture
    /// name, a duplicate (case-insensitive), a first entry other than the neutral resources language, and a
    /// non-default language without a satellite resource set for any family.
    /// </summary>
    /// <param name="configuration">The application configuration (<c>builder.Configuration</c>).</param>
    /// <param name="families">Every resource family of the Api and Infrastructure.</param>
    /// <param name="languages">The checked languages in configured order, <c>languages[0]</c> the default; empty when refused.</param>
    /// <param name="refusal">The start-up refusal message when the check fails; otherwise <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the host may start.</returns>
    public static bool TryLoad(
        IConfiguration configuration,
        IReadOnlyList<ResourceManager> families,
        out IReadOnlyList<CultureInfo> languages,
        [NotNullWhen(false)] out string? refusal)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(families);

        languages = [];

        var entries = configuration.GetSection(ConfigurationKey).GetChildren().Select(child => child.Value ?? string.Empty).ToList();
        if (entries.Count == 0)
        {
            refusal = StartupText.Get(StartupMessageKeys.SupportedLanguagesEmpty);
            return false;
        }

        var checkedLanguages = new List<CultureInfo>(entries.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            if (!TryGetPredefinedCulture(entry, out var culture))
            {
                refusal = StartupText.Format(StartupMessageKeys.SupportedLanguageInvalid, ("language", entry));
                return false;
            }

            if (!seen.Add(culture.Name))
            {
                refusal = StartupText.Format(StartupMessageKeys.SupportedLanguageDuplicate, ("language", entry));
                return false;
            }

            checkedLanguages.Add(culture);
        }

        var neutral = NeutralLanguage();
        if (!string.Equals(checkedLanguages[0].Name, neutral.Name, StringComparison.OrdinalIgnoreCase))
        {
            refusal = StartupText.Format(
                StartupMessageKeys.DefaultLanguageMismatch,
                ("language", entries[0]),
                ("neutralLanguage", neutral.Name));
            return false;
        }

        foreach (var culture in checkedLanguages.Skip(1))
        {
            foreach (var family in families)
            {
                if (family.GetResourceSet(culture, createIfNotExists: true, tryParents: false) is null)
                {
                    refusal = StartupText.Format(
                        StartupMessageKeys.LanguageResourcesMissing,
                        ("language", culture.Name),
                        ("family", family.BaseName));
                    return false;
                }
            }
        }

        languages = checkedLanguages.AsReadOnly();
        refusal = null;
        return true;
    }

    /// <summary>
    /// A predefined culture for the name. A blank name is refused here, because the empty name is the invariant culture.
    /// </summary>
    private static bool TryGetPredefinedCulture(string name, [NotNullWhen(true)] out CultureInfo? culture)
    {
        culture = null;
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        try
        {
            culture = CultureInfo.GetCultureInfo(name, predefinedOnly: true);
            return true;
        }
        catch (CultureNotFoundException)
        {
            return false;
        }
    }

    /// <summary>
    /// The neutral resources language of the Api (<c>&lt;NeutralLanguage&gt;</c>, emitted as
    /// <see cref="NeutralResourcesLanguageAttribute"/>; Api and Infrastructure both set <c>en</c>, LLD-2.11).
    /// </summary>
    private static CultureInfo NeutralLanguage()
    {
        var attribute = typeof(SupportedLanguagesCheck).Assembly.GetCustomAttribute<NeutralResourcesLanguageAttribute>()
            ?? throw new InvalidOperationException("The Api assembly has no NeutralResourcesLanguageAttribute; set <NeutralLanguage> in its project file.");

        return CultureInfo.GetCultureInfo(attribute.CultureName);
    }
}
