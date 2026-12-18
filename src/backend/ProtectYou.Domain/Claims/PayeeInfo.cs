using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// The payee of a payment as loaded by Application (LLD-2.2; CP-4, SQ-04): its type, its id, its market and, for a
/// vendor, its vendor type. <see cref="PayeeRules.Check"/> reads it (INV-27). A data carrier without invariants
/// (LLD-H54 P4).
/// </summary>
/// <param name="Type">The type of payee.</param>
/// <param name="Id">The payee's id.</param>
/// <param name="Market">The payee's market (for the claimant, the claim's market).</param>
/// <param name="VendorType">The vendor type code (vendors only), or null.</param>
public sealed record PayeeInfo(PayeeType Type, Guid Id, MarketCode Market, string? VendorType);
