using System.Globalization;
using System.Resources;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.Options;
using ProtectYou.Api.Resources;
using ProtectYou.Application.Common;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Text.Formatting;

namespace ProtectYou.Api.Common.Text;

/// <summary>
/// The Api's <see cref="ITextValueContext"/> (LLD-2.11 "Values by kind", LD-25, LD-26; H52): minor units from
/// <see cref="IBusinessDefaults"/>, enumeration names from <c>Value.&lt;EnumType&gt;.&lt;Value&gt;</c> in
/// <c>ErrorMessages</c> in the request culture, and no reference labels (no Api template uses one, T-PH).
/// </summary>
/// <remarks>
/// One instance per resolution, for one culture. A null culture means the default language, read from
/// <see cref="RequestLocalizationOptions.DefaultRequestCulture"/>, the Api's only source of it (R7.1-1; never
/// <c>TextLanguages</c>). <see cref="ITextValueContext"/> here is the Api's linked copy, not an Infrastructure type (T-LINK).
/// </remarks>
internal sealed class ApiTextValueContext : ITextValueContext
{
    private static readonly ResourceManager Resources = new(typeof(ErrorMessages));

    private readonly IBusinessDefaults defaults;
    private readonly CultureInfo culture;

    /// <summary>Creates the context for a culture.</summary>
    /// <param name="defaults">The business defaults (currency minor units).</param>
    /// <param name="localization">Request localization options (the default language).</param>
    /// <param name="culture">The request UI culture, or null for the default language.</param>
    public ApiTextValueContext(IBusinessDefaults defaults, IOptions<RequestLocalizationOptions> localization, CultureInfo? culture)
    {
        ArgumentNullException.ThrowIfNull(defaults);
        ArgumentNullException.ThrowIfNull(localization);

        this.defaults = defaults;
        this.culture = culture ?? localization.Value.DefaultRequestCulture.UICulture;
    }

    /// <inheritdoc />
    public int MinorUnits(string currency) => defaults.Current.Currencies.MinorUnits(new Currency(currency));

    /// <inheritdoc />
    /// <exception cref="TemplateFormatException">The value-name entry is missing (key named, never a value).</exception>
    public string EnumName(Enum value)
    {
        ArgumentNullException.ThrowIfNull(value);

        var key = ValueKey(value);
        var name = Resources.GetString(key, culture);
        return string.IsNullOrEmpty(name)
            ? throw new TemplateFormatException($"Value name '{key}' is missing from {ApiText.ErrorMessagesBaseName}.")
            : name;
    }

    /// <inheritdoc />
    /// <exception cref="NotSupportedException">Always: no Api template takes a reference label (LLD-2.11).</exception>
    public string ReferenceLabel(ReferenceLabelKind kind, string code) =>
        throw new NotSupportedException("Api templates take no reference label (LLD-2.11); labels are letter-only (LD-27).");

    /// <summary>The value-name key of an enumeration value: <c>Value.&lt;EnumType&gt;.&lt;Value&gt;</c> (LD-26).</summary>
    internal static string ValueKey(Enum value) =>
        string.Create(CultureInfo.InvariantCulture, $"Value.{value.GetType().Name}.{value}");
}
