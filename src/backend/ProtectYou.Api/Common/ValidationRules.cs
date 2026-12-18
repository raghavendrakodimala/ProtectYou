namespace ProtectYou.Api.Common;

/// <summary>
/// Validation rule tokens (LLD-2.7 "Validation field messages", LLD-2.11 "<c>ProblemDetailsMapper</c> and validation";
/// r7.1; H52). A token is used as the DataAnnotations <c>ErrorMessage</c> value on request records and by the multipart
/// reader and the query checks; it is never text. <c>ApiText.FieldMessage</c> turns a (field, token) pair into the
/// message <c>VALIDATION_FAILED.Field.&lt;field&gt;.&lt;Rule&gt;</c>, else <c>VALIDATION_FAILED.Field.&lt;Rule&gt;</c>;
/// an unknown token reads as <see cref="Invalid"/>. Messages never echo the submitted value (SEC-11).
/// </summary>
public static class ValidationRules
{
    /// <summary>A value is required.</summary>
    public const string Required = nameof(Required);

    /// <summary>The value is not valid.</summary>
    public const string Invalid = nameof(Invalid);

    /// <summary>The value is too long.</summary>
    public const string TooLong = nameof(TooLong);

    /// <summary>The field is not recognised.</summary>
    public const string Unexpected = nameof(Unexpected);

    /// <summary>Every rule token; each has a generic message <c>VALIDATION_FAILED.Field.&lt;Rule&gt;</c>.</summary>
    public static IReadOnlyList<string> All { get; } = [Required, Invalid, TooLong, Unexpected];

    /// <summary>
    /// The (wire field, rule) pairs with a field-specific message <c>VALIDATION_FAILED.Field.&lt;field&gt;.&lt;Rule&gt;</c>
    /// (the two fixed by AC-17.2 and AC-43.2). The resource tests read this list (T-COMP, T-ORPH).
    /// </summary>
    public static IReadOnlyList<(string Field, string Rule)> FieldOverrides { get; } =
    [
        ("followUpDate", Required),
        ("documentType", Required),
    ];

    /// <summary>True when the token is one of <see cref="All"/> (ordinal).</summary>
    /// <param name="rule">The token.</param>
    /// <returns>Whether the token is known.</returns>
    public static bool IsKnown(string? rule) => rule is Required or Invalid or TooLong or Unexpected;
}
