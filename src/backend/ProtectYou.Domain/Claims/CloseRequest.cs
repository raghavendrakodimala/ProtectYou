namespace ProtectYou.Domain.Claims;

/// <summary>
/// What the assignee asks when closing a claim (LLD-2.2; FR-29…FR-33): the input of <c>Claim.Close</c>, mapped one to
/// one from the Api's <c>CloseRequestDto</c> (E28). Which members matter depends on <see cref="Outcome"/>: Declined
/// uses the decline reason code and the customer explanation, Withdrawn and Duplicate use the closure text, and
/// Duplicate names its original by number (Application loads it as a <see cref="DuplicateCandidate"/>). A data carrier
/// without invariants (LLD-H54 P4); <see cref="ClosureDetails"/> and the claim apply the rules (INV-13…INV-16).
/// </summary>
/// <param name="Outcome">The closure outcome asked for.</param>
/// <param name="DeclineReason">The configured decline reason code (Declined), or null.</param>
/// <param name="CustomerExplanation">The explanation for the customer (Declined), or null.</param>
/// <param name="ReasonText">The closure text (Withdrawn and Duplicate), or null.</param>
/// <param name="OriginalClaimNumber">The number of the original claim as entered (Duplicate), or null.</param>
public sealed record CloseRequest(
    ClosureOutcome Outcome,
    string? DeclineReason,
    string? CustomerExplanation,
    string? ReasonText,
    string? OriginalClaimNumber);
