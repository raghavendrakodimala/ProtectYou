namespace ProtectYou.Domain.SharedKernel;

/// <summary>
/// A required reason whose length is inside the configured <c>Reason</c> rule (LLD-2.1, INV-36, FR-39; 10–1000 by
/// default). A missing, too short or too long reason is refused with <c>REASON_LENGTH_INVALID</c>, naming the field.
/// </summary>
public sealed record ReasonText
{
    private ReasonText(string value) => Value = value;

    /// <summary>The reason, as entered.</summary>
    public string Value { get; }

    /// <summary>Accepts <paramref name="raw"/> when its length is inside <paramref name="rule"/>.</summary>
    /// <param name="raw">The entered reason; null counts as missing.</param>
    /// <param name="rule">The configured reason length rule.</param>
    /// <param name="field">The camelCase request property that carried the text, reported in the refusal's
    /// <c>field</c> detail: <c>reason</c>, <c>coverageOverrideReason</c>, <c>customerExplanation</c> or <c>text</c>
    /// (LLD-2.1 r7.5, G1).</param>
    public static Result<ReasonText> Create(string? raw, LengthRule rule, string field)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentException.ThrowIfNullOrWhiteSpace(field);
        return raw is not null && rule.Accepts(raw.Length)
            ? Result<ReasonText>.Success(new ReasonText(raw))
            : Result<ReasonText>.Failure(DomainErrors.ReasonLengthInvalid(rule, field));
    }
}
