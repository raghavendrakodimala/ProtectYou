namespace ProtectYou.Domain.Claims;

/// <summary>
/// The facts of a new claim, input of the public claim factory on <see cref="Claim"/>, called only by the seeder (LLD-2.2 notes,
/// SAR-2-06 (a); INV-42; there is no intake, H4). The policy's <see cref="Policy.PolicyTerms"/> are passed alongside.
/// A data carrier without invariants (LLD-H54 P4); the claim factory applies the rules (DOM-20, DOM-21).
/// </summary>
/// <param name="Number">The claim number.</param>
/// <param name="PolicyId">The policy the claim is made under; must be the policy of the terms passed alongside.</param>
/// <param name="Claimant">The claimant (name, phone, email, address).</param>
/// <param name="Loss">The loss event (description, date of loss, location).</param>
/// <param name="ReportedAt">When the claim was reported.</param>
public sealed record LodgeFacts(
    ClaimNumber Number,
    Guid PolicyId,
    Claimant Claimant,
    LossEvent Loss,
    DateTimeOffset ReportedAt);
