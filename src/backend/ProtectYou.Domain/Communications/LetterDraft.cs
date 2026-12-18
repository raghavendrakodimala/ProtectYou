using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Communications;

/// <summary>
/// What a letter says, without its wording (LLD-2.3, LLD-2.9 step 1, LD-23, H52): the recipient, the template key and
/// the named typed arguments. Returned by <see cref="ILetterComposer"/>; rendered by the Application port
/// <c>ILetterRenderer</c>; stored through <see cref="Letter.Create"/>. LLD-H54 P3 (get-only, validating constructor);
/// <see cref="Args"/> is a collection, so the record's equality is never relied on (R8-7).
/// </summary>
public sealed record LetterDraft
{
    /// <summary>Creates a letter draft.</summary>
    /// <param name="recipientType">The recipient type.</param>
    /// <param name="recipientId">The recipient's id.</param>
    /// <param name="recipientName">The recipient's name.</param>
    /// <param name="templateKey">The template key.</param>
    /// <param name="args">The named arguments, in the order of the template's catalogue entry.</param>
    /// <exception cref="ArgumentNullException"><paramref name="recipientName"/>, <paramref name="args"/> or an argument is null.</exception>
    public LetterDraft(
        RecipientType recipientType,
        Guid recipientId,
        string recipientName,
        LetterTemplateKey templateKey,
        IEnumerable<MessageArg> args)
    {
        ArgumentNullException.ThrowIfNull(recipientName);
        ArgumentNullException.ThrowIfNull(args);
        MessageArg[] copy = [.. args];
        foreach (var arg in copy)
        {
            ArgumentNullException.ThrowIfNull(arg, nameof(args));
        }

        RecipientType = recipientType;
        RecipientId = recipientId;
        RecipientName = recipientName;
        TemplateKey = templateKey;
        Args = Array.AsReadOnly(copy);
    }

    /// <summary>The recipient type.</summary>
    public RecipientType RecipientType { get; }

    /// <summary>The recipient's id.</summary>
    public Guid RecipientId { get; }

    /// <summary>The recipient's name.</summary>
    public string RecipientName { get; }

    /// <summary>The template key.</summary>
    public LetterTemplateKey TemplateKey { get; }

    /// <summary>The named arguments.</summary>
    public IReadOnlyList<MessageArg> Args { get; }
}
