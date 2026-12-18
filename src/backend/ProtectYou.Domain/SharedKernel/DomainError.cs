namespace ProtectYou.Domain.SharedKernel;

/// <summary>
/// A business refusal, without text (LLD-2.1, LD-23, H52): a stable <see cref="Code"/>, an optional
/// <see cref="Variant"/>, the named typed <see cref="Args"/> the wording's placeholders use, and structured
/// <see cref="Details"/> the Api maps to <c>ProblemDetails</c> extension members. The wording lives only in the Api
/// error resources (<c>&lt;CODE&gt;.Detail[.&lt;Variant&gt;]</c>, LLD-2.7, LLD-2.11). Built by <see cref="DomainErrors"/>
/// (and, for transport codes, by the Api's <c>ApiErrors</c>).
/// </summary>
public sealed class DomainError
{
    /// <summary>Creates a refusal.</summary>
    /// <param name="code">The stable <c>UPPER_SNAKE</c> code.</param>
    /// <param name="variant">Null, or one of the named variants of LLD-2.7.</param>
    /// <param name="args">The placeholder values; names are the placeholder names.</param>
    /// <param name="details">Values for the <c>ProblemDetails</c> extension members (never display strings).</param>
    public DomainError(
        string code,
        string? variant,
        IReadOnlyList<MessageArg> args,
        IReadOnlyDictionary<string, object> details)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(details);
        if (variant is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(variant);
        }

        Code = code;
        Variant = variant;
        Args = Array.AsReadOnly(args.ToArray());
        Details = new Dictionary<string, object>(details, StringComparer.Ordinal).AsReadOnly();
    }

    /// <summary>The stable <c>UPPER_SNAKE</c> code.</summary>
    public string Code { get; }

    /// <summary>Null, or one of the named variants of LLD-2.7 (<c>OwnSend</c>, <c>Final</c>, <c>Vendor</c>, ...).</summary>
    public string? Variant { get; }

    /// <summary>The named, typed placeholder values.</summary>
    public IReadOnlyList<MessageArg> Args { get; }

    /// <summary>Structured values for the <c>ProblemDetails</c> extension members.</summary>
    public IReadOnlyDictionary<string, object> Details { get; }
}
