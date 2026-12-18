using System.Globalization;
using System.Resources;
using ProtectYou.Api.Resources;
using ProtectYou.Infrastructure.Text.Formatting;

namespace ProtectYou.Api.Common.Text;

/// <summary>
/// Start-up and operator texts (LLD-2.11 "Start-up and operator texts" and "Resolution"; H52, HLD-6.15, ADR-0015).
/// Reads <c>StartupMessages.resx</c> before DI exists, always from the neutral (default-language) resources.
/// </summary>
/// <remarks>
/// Every lookup calls <see cref="ResourceManager.GetString(string, CultureInfo)"/> with
/// <see cref="CultureInfo.InvariantCulture"/>, which resolves to the neutral resources whatever the process culture;
/// the culture-less overload is never used (R7.1-6). A missing key is a programming error and throws
/// <see cref="InvalidOperationException"/> (prevented by T-COMP). Templates are filled by the Api's linked copy of
/// <see cref="TemplateFormatter"/> (LD-25).
/// </remarks>
public static class StartupText
{
    /// <summary>
    /// Base name of the start-up resources, for tests that open them with
    /// <c>new ResourceManager(StartupText.ResourceBaseName, typeof(StartupText).Assembly)</c> (R7.1-9).
    /// </summary>
    public const string ResourceBaseName = "ProtectYou.Api.Resources.StartupMessages";

    private static readonly ResourceManager Resources = new(typeof(StartupMessages));

    /// <summary>The neutral text of a key that takes no arguments.</summary>
    /// <param name="key">A <see cref="StartupMessageKeys"/> constant.</param>
    /// <returns>The text.</returns>
    public static string Get(string key)
    {
        ArgumentNullException.ThrowIfNull(key);

        return Resources.GetString(key, CultureInfo.InvariantCulture)
            ?? throw new InvalidOperationException($"Start-up resource key '{key}' is missing from {ResourceBaseName}.");
    }

    /// <summary>The neutral text of a key, with its named placeholders filled in one pass.</summary>
    /// <param name="key">A <see cref="StartupMessageKeys"/> constant.</param>
    /// <param name="arguments">One value per placeholder, by name.</param>
    /// <returns>The filled text.</returns>
    public static string Format(string key, params (string Name, string Value)[] arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        var values = new Dictionary<string, string>(arguments.Length, StringComparer.Ordinal);
        foreach (var (name, value) in arguments)
        {
            values.Add(name, value);
        }

        return TemplateFormatter.Fill(key, Get(key), values);
    }

    /// <summary>Joins items with <c>Startup.ListSeparator</c> (", ").</summary>
    /// <param name="items">The items.</param>
    /// <returns>The joined list.</returns>
    public static string Join(IEnumerable<string> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        return string.Join(Get(StartupMessageKeys.ListSeparator), items);
    }

    /// <summary>
    /// Joins alternatives with <c>Startup.ListSeparator</c> and puts <c>Startup.ListSeparator.Last</c> before the
    /// last item, so <c>[Development, Demo]</c> gives "Development or Demo".
    /// </summary>
    /// <param name="items">The alternatives.</param>
    /// <returns>The joined list.</returns>
    public static string JoinOr(IReadOnlyList<string> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        if (items.Count <= 1)
        {
            return items.Count == 0 ? string.Empty : items[0];
        }

        return string.Join(Get(StartupMessageKeys.ListSeparator), items.Take(items.Count - 1))
            + Get(StartupMessageKeys.ListSeparatorLast)
            + items[^1];
    }
}
