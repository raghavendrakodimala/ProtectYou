namespace ProtectYou.Domain.Communications;

/// <summary>
/// Letter content rules (LLD-2.3, LLD-2.9 step 1, DOM-75…DOM-77, INV-40): which letter, for which recipient and with
/// which facts. Called by the Application <c>LetterWriter</c> for an event that carries <see cref="LetterFacts"/>.
/// </summary>
public interface ILetterComposer
{
    /// <summary>Composes the drafts for one event: one per recipient, or none (a vendor payment).</summary>
    /// <param name="facts">The event's letter facts.</param>
    /// <returns>The drafts, without text.</returns>
    IReadOnlyList<LetterDraft> Compose(LetterFacts facts);
}
