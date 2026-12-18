using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Infrastructure.Text.Formatting;

/// <summary>
/// What <see cref="TextValueFormatter"/> needs from its host to format a typed argument (LLD-2.11 "Named-placeholder
/// formatter", LD-25, H52): minor units of a currency, the display name of an enumeration value and the display label
/// of a configured code.
/// </summary>
/// <remarks>
/// Part of the linked formatter set (HLD-5.3, T-LINK): BCL and public Domain types only. The implementations live
/// outside <c>Text/Formatting</c> so nothing they depend on is linked: <c>ApiTextValueContext</c> (Api; minor units
/// from <c>IBusinessDefaults</c>, enum names from <c>ErrorMessages</c>, request culture; throws for labels) and
/// <c>LetterTextValueContext</c> (Infrastructure; minor units from <c>IBusinessDefaults</c>, labels from
/// <c>ReferenceLabels</c>, default culture).
/// </remarks>
internal interface ITextValueContext
{
    /// <summary>The minor units (decimal places) of a currency (DOM-16), from configuration.</summary>
    /// <param name="currency">The ISO 4217 code.</param>
    /// <returns>The number of decimal places, 0–4.</returns>
    int MinorUnits(string currency);

    /// <summary>The display name of an enumeration value in the context's culture (LD-26).</summary>
    /// <param name="value">The enumeration value.</param>
    /// <returns>The display name.</returns>
    string EnumName(Enum value);

    /// <summary>The display label of a configured code in the context's culture (LD-27).</summary>
    /// <param name="kind">The reference-label family.</param>
    /// <param name="code">The configured code.</param>
    /// <returns>The label.</returns>
    string ReferenceLabel(ReferenceLabelKind kind, string code);
}
