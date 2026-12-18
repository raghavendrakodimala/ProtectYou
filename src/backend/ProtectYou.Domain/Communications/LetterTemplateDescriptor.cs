namespace ProtectYou.Domain.Communications;

/// <summary>
/// One entry of <see cref="LetterTemplates.Catalogue"/> (LLD-2.3 r7, LD-23): a template key, its parts and the argument
/// names its drafts supply. The server resource tests read it (LLD-2.11, T-COMP, T-PH). LLD-H54 P3; its members are
/// collections, so the record's equality is never relied on (R8-7).
/// </summary>
public sealed record LetterTemplateDescriptor
{
    /// <summary>Creates a catalogue entry.</summary>
    /// <param name="key">The template key.</param>
    /// <param name="parts">The parts (<c>Subject</c>, <c>Body</c>).</param>
    /// <param name="argNames">The argument names, in the order the composer supplies them.</param>
    /// <exception cref="ArgumentNullException"><paramref name="parts"/> or <paramref name="argNames"/> is null.</exception>
    public LetterTemplateDescriptor(LetterTemplateKey key, IEnumerable<string> parts, IEnumerable<string> argNames)
    {
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentNullException.ThrowIfNull(argNames);
        Key = key;
        Parts = Array.AsReadOnly([.. parts]);
        ArgNames = Array.AsReadOnly([.. argNames]);
    }

    /// <summary>The template key.</summary>
    public LetterTemplateKey Key { get; }

    /// <summary>The parts of the template.</summary>
    public IReadOnlyList<string> Parts { get; }

    /// <summary>The argument names, in the order the composer supplies them.</summary>
    public IReadOnlyList<string> ArgNames { get; }
}
