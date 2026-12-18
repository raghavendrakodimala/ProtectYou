using System.Globalization;
using System.Resources;
using ProtectYou.Infrastructure.Resources;
using ProtectYou.Infrastructure.Text.Formatting;

namespace ProtectYou.Infrastructure.Configuration;

/// <summary>
/// Configuration validation texts (LLD-2.11 "Resource families and files", "Start-up and operator texts" and
/// "Resolution"; H52, HLD-6.15, ADR-0015). Reads <c>ConfigurationMessages.resx</c>, always from the neutral
/// (default-language) resources, for <see cref="BusinessDefaultsValidator"/> and the document root validator.
/// </summary>
/// <remarks>
/// Every lookup calls <see cref="ResourceManager.GetString(string, CultureInfo)"/> with
/// <see cref="CultureInfo.InvariantCulture"/>, which resolves to the neutral resources whatever the process culture;
/// the culture-less overload is never used (R7.1-6). A missing key is a programming error and throws
/// <see cref="InvalidOperationException"/> (prevented by T-COMP). Templates are filled by
/// <see cref="TemplateFormatter"/> (LD-25), single pass and strict.
/// </remarks>
public static class ConfigurationText
{
    /// <summary>
    /// Base name of the configuration resources, for tests that open them with
    /// <c>new ResourceManager(ConfigurationText.ResourceBaseName, typeof(ConfigurationText).Assembly)</c> (R7.1-9).
    /// </summary>
    public const string ResourceBaseName = "ProtectYou.Infrastructure.Resources.ConfigurationMessages";

    private static readonly ResourceManager Resources = new(typeof(ConfigurationMessages));

    /// <summary>The neutral text of a key that takes no arguments.</summary>
    /// <param name="key">A <see cref="ConfigurationMessageKeys"/> constant.</param>
    /// <returns>The text.</returns>
    public static string Get(string key)
    {
        ArgumentNullException.ThrowIfNull(key);

        return Resources.GetString(key, CultureInfo.InvariantCulture)
            ?? throw new InvalidOperationException($"Configuration resource key '{key}' is missing from {ResourceBaseName}.");
    }

    /// <summary>The neutral text of a key, with its named placeholders filled in one pass.</summary>
    /// <param name="key">A <see cref="ConfigurationMessageKeys"/> constant.</param>
    /// <param name="arguments">One value per placeholder, by name.</param>
    /// <returns>The filled text.</returns>
    public static string Format(string key, params ReadOnlySpan<(string Name, string Value)> arguments)
    {
        var values = new Dictionary<string, string>(arguments.Length, StringComparer.Ordinal);
        foreach (var (name, value) in arguments)
        {
            values.Add(name, value);
        }

        return TemplateFormatter.Fill(key, Get(key), values);
    }
}
