using ProtectYou.Domain.Communications;

namespace ProtectYou.Application.Communications;

/// <summary>
/// Port that turns a text-free <see cref="LetterDraft"/> into the stored wording of a letter (LLD-2.9 "Content rules and
/// wording are split" step 3, LLD-2.11, LD-23, H52). Implemented in Infrastructure by <c>ResxLetterRenderer</c>, which
/// reads the <c>LetterTemplates</c> resources in the default language (HLD-6.15). Called only by <c>LetterWriter</c>.
/// </summary>
public interface ILetterRenderer
{
    /// <summary>Renders the subject and body of one draft.</summary>
    /// <param name="draft">The draft returned by <see cref="ILetterComposer"/>.</param>
    /// <returns>The rendered subject and body.</returns>
    /// <remarks>
    /// Any exception (a missing entry, an unknown placeholder or a missing argument) is a render failure: the caller
    /// adds no letter of that event and writes <c>NotificationFailed</c> instead (LLD-2.9 step 2, R7.1-8, R7.2-2).
    /// </remarks>
    RenderedLetter Render(LetterDraft draft);
}

/// <summary>
/// The rendered wording of one letter (LLD-2.9 step 2): stored as <c>letters.subject</c> and <c>letters.body</c> and never
/// re-rendered (DOM-75, LD-28). LLD-H54 P4: a positional data carrier without invariants.
/// </summary>
/// <param name="Subject">The rendered subject.</param>
/// <param name="Body">The rendered body.</param>
public sealed record RenderedLetter(string Subject, string Body);
