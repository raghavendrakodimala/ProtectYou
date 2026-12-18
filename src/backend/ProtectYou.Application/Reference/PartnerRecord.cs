using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Reference;

/// <summary>A repairer or vendor found by <see cref="IReferenceData.FindPartnerAsync"/> (A-T2.09 P-2).</summary>
/// <param name="Id">The partner's id.</param>
/// <param name="Name">The partner's name.</param>
/// <param name="Market">The partner's market.</param>
/// <param name="VendorType">The vendor type name for a vendor; null for a repairer.</param>
public sealed record PartnerRecord(Guid Id, string Name, MarketCode Market, string? VendorType);
