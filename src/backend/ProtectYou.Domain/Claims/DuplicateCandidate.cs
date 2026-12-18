namespace ProtectYou.Domain.Claims;

/// <summary>
/// The claim named as the original of a Duplicate close, as loaded by Application (LLD-2.2, INV-16; A-T2.04): its id,
/// its policy (same-policy rule), its current closure outcome (not itself a Duplicate) and its number (audit fact
/// <c>originalClaimNumber</c>). A data carrier without invariants (LLD-H54 P4); <c>ClosureDetails.CreateDuplicate</c>
/// applies the rules.
/// </summary>
/// <param name="ClaimId">The candidate original's id.</param>
/// <param name="PolicyId">The candidate original's policy id.</param>
/// <param name="CurrentOutcome">The candidate original's closure outcome, or null when it is open.</param>
/// <param name="Number">The candidate original's claim number.</param>
public sealed record DuplicateCandidate(Guid ClaimId, Guid PolicyId, ClosureOutcome? CurrentOutcome, ClaimNumber Number);
