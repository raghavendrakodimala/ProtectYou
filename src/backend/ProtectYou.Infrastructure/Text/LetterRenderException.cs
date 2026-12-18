namespace ProtectYou.Infrastructure.Text;

/// <summary>
/// A letter could not be rendered (LLD-2.9 step 3, LLD-2.11 "Resolution": letters; R7.2-2): a template entry is missing
/// or malformed, a placeholder has no argument, an argument is used by no placeholder, or a reference label is missing.
/// <c>LetterWriter</c> treats it, like any render exception, as a render failure and writes <c>NotificationFailed</c>.
/// </summary>
/// <remarks>The message holds resource keys and placeholder names only, never argument values or text (HLD-6.11).</remarks>
public sealed class LetterRenderException : Exception
{
    /// <summary>Creates the exception.</summary>
    public LetterRenderException()
    {
    }

    /// <summary>Creates the exception with a message that names keys and placeholders only.</summary>
    /// <param name="message">The diagnostic message.</param>
    public LetterRenderException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with a message that names keys and placeholders only, and its cause.</summary>
    /// <param name="message">The diagnostic message.</param>
    /// <param name="innerException">The cause.</param>
    public LetterRenderException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Creates the exception and records the failing key or placeholder names for the renderer's log line.</summary>
    /// <param name="message">The diagnostic message (keys and placeholder names only).</param>
    /// <param name="failing">The failing resource key or placeholder names.</param>
    /// <param name="innerException">The cause, or null.</param>
    internal LetterRenderException(string message, string failing, Exception? innerException)
        : base(message, innerException)
    {
        Failing = failing;
    }

    /// <summary>The failing resource key or placeholder names (keys and names only), or null when not recorded.</summary>
    internal string? Failing { get; }
}
