using System.Globalization;
using ProtectYou.Domain.Claims;

namespace ProtectYou.Application.Reference;

/// <summary>
/// Port to the reference data (E03 to E05, LLD-10 "T3.07", HLD-9.12). Implemented in Infrastructure by
/// <c>EfReferenceData</c>. Repairers and vendors are reference data, so this port owns their reads (T6.05 added <c>FindPartnerAsync</c>).
/// </summary>
public interface IReferenceData
{
    /// <summary>Builds the reference data record, with every configured-code label in <paramref name="culture"/>.</summary>
    /// <param name="culture">The request's UI culture.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The reference data.</returns>
    Task<ReferenceData> GetAsync(CultureInfo culture, CancellationToken ct);

    /// <summary>Lists the repairers of a market, by name.</summary>
    /// <param name="market">The market code (already checked as configured).</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The repairers.</returns>
    Task<IReadOnlyList<RepairerRecord>> ListRepairersAsync(string market, CancellationToken ct);

    /// <summary>Lists the vendors of a market, by name.</summary>
    /// <param name="market">The market code (already checked as configured).</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The vendors.</returns>
    Task<IReadOnlyList<VendorRecord>> ListVendorsAsync(string market, CancellationToken ct);

    /// <summary>
    /// Finds the repairer or vendor with that id (A-T2.09 P-2, P-4). <paramref name="type"/> <see cref="PayeeType.Repairer"/>
    /// reads only <c>repairer_network.repairers</c> and <see cref="PayeeType.Vendor"/> only <c>vendors</c>, so a vendor id
    /// passed as a repairer, or the reverse, is not found.
    /// </summary>
    /// <param name="type">Repairer or Vendor.</param>
    /// <param name="id">The partner's id.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The record, or null for an unknown id.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> is <see cref="PayeeType.Claimant"/> or not a defined value.</exception>
    Task<PartnerRecord?> FindPartnerAsync(PayeeType type, Guid id, CancellationToken ct);
}
