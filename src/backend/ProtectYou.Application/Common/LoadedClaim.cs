using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Policy;

namespace ProtectYou.Application.Common;

/// <summary>
/// A claim loaded for a command, preview or append, with its policy's terms (CP-4; "Port signatures of T3.08", B-2).
/// A data carrier without invariants (LLD-H54 P4).
/// </summary>
/// <param name="Claim">The tracked claim aggregate (claimant, reserve movements, payments with their state changes).</param>
/// <param name="Terms">The terms of the claim's policy.</param>
public sealed record LoadedClaim(Claim Claim, PolicyTerms Terms);
