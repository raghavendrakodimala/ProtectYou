namespace ProtectYou.Domain.SharedKernel;

/// <summary>
/// A free text whose length is inside a configured rule (LLD-2.1, INV-37; file notes and messages 1–4000 by default).
/// A missing, empty or too long text is refused with <c>TEXT_LENGTH_INVALID</c>, naming the field.
/// </summary>
public sealed record BoundedText
{
    private BoundedText(string value) => Value = value;

    /// <summary>The text, as entered.</summary>
    public string Value { get; }

    /// <summary>Accepts <paramref name="raw"/> when its length is inside <paramref name="rule"/>.</summary>
    /// <param name="raw">The entered text; null counts as missing.</param>
    /// <param name="rule">The configured length rule (<c>NoteText</c> or <c>MessageText</c>).</param>
    /// <param name="field">The wire field name reported in the refusal's <c>field</c> detail (for example <c>text</c>).</param>
    public static Result<BoundedText> Create(string? raw, LengthRule rule, string field)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentException.ThrowIfNullOrWhiteSpace(field);
        return raw is not null && rule.Accepts(raw.Length)
            ? Result<BoundedText>.Success(new BoundedText(raw))
            : Result<BoundedText>.Failure(DomainErrors.TextLengthInvalid(rule, field));
    }
}
