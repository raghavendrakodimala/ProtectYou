namespace ProtectYou.Infrastructure.Text.Formatting;

/// <summary>
/// A resource template could not be filled (LLD-2.11 "Named-placeholder formatter", LD-25): the template is
/// malformed, a placeholder has no argument, or an argument is not used by any placeholder.
/// </summary>
/// <remarks>
/// The message holds the resource key and placeholder <b>names</b> only, never argument values or filled text
/// (HLD-6.11). Part of the linked formatter set: BCL only, no state (HLD-5.3, T-LINK).
/// </remarks>
internal sealed class TemplateFormatException : FormatException
{
    /// <summary>Creates the exception with a message that names the key and placeholders only.</summary>
    /// <param name="message">The diagnostic message (key and placeholder names, never values).</param>
    public TemplateFormatException(string message)
        : base(message)
    {
    }
}
