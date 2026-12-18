namespace ProtectYou.Api.Documents;

/// <summary>
/// A multipart body that breaks the field rules of LLD-7 "Streaming upload" after the file has started streaming (a section
/// after the file section). Thrown from the file stream so the use case deletes the partly written file before it
/// propagates; the endpoint answers 400 <c>VALIDATION_FAILED</c> from <see cref="Field"/> and <see cref="Rule"/>. Carries
/// tokens only, never the submitted value (SEC-11).
/// </summary>
public sealed class MalformedUploadException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="field">The wire field the refusal names (<c>body</c> when none fits).</param>
    /// <param name="rule">The <c>ValidationRules</c> token.</param>
    public MalformedUploadException(string field, string rule)
        : base("The multipart body is malformed.")
    {
        Field = field;
        Rule = rule;
    }

    /// <summary>The wire field name.</summary>
    public string Field { get; }

    /// <summary>The <c>ValidationRules</c> token.</summary>
    public string Rule { get; }
}
