namespace ProtectYou.Api.Common;

/// <summary>
/// Enum names in a request body that is bound as text ("Enums on input"): a defined member name only, spelled exactly,
/// never a number, so an unknown or numeric value is a 400 and never reaches Application or Domain code.
/// </summary>
public static class RequestEnums
{
    /// <summary>Parses a defined member name.</summary>
    /// <typeparam name="TEnum">The enum.</typeparam>
    /// <param name="value">The text.</param>
    /// <returns>The member, or null when the text is not a defined member name.</returns>
    public static TEnum? TryParse<TEnum>(string value)
        where TEnum : struct, Enum =>
        Array.Exists(Enum.GetNames<TEnum>(), name => string.Equals(name, value, StringComparison.Ordinal))
            ? Enum.Parse<TEnum>(value)
            : null;
}
