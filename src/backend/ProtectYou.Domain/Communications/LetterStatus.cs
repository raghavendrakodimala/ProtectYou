namespace ProtectYou.Domain.Communications;

/// <summary>Letter status code (LLD-2.3, LD-28): a code, not display text; stored as text (HLD-9.11).</summary>
public enum LetterStatus
{
    /// <summary>Sent through the simulated channel.</summary>
    SentSimulated,
}
