namespace ProtectYou.Api.Common.Text;

/// <summary>
/// Keys of the display-text family (<c>DisplayText.resx</c>; LLD-2.7 "Display text in DTOs", R7.1-5) and each key's
/// argument names. The completeness, orphan and placeholder tests (T-COMP, T-ORPH, T-PH) read this class.
/// </summary>
public static class DisplayTextKeys
{
    /// <summary>The masked payee label of a payment (LD-17). Args: <c>digits</c> (Code).</summary>
    public const string PayeeMaskedLabel = "PayeeMaskedLabel";

    /// <summary>The argument name of <see cref="PayeeMaskedLabel"/>.</summary>
    public const string DigitsArg = "digits";

    /// <summary>Every key of the family with its argument names (the placeholders its English text must have).</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> ArgumentNames { get; } =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            [PayeeMaskedLabel] = [DigitsArg],
        };
}
