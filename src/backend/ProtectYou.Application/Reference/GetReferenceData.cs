using System.Globalization;
using ProtectYou.Application.Common;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Reference;

/// <summary>
/// The reference data queries (E03 to E05, LLD-10 "T3.07"): the reference data in the request language, and the
/// repairers and vendors of a configured market.
/// </summary>
/// <param name="reference">The reference data port.</param>
/// <param name="defaults">The business defaults, the source of the configured markets.</param>
public sealed class GetReferenceData(IReferenceData reference, IBusinessDefaults defaults)
{
    /// <summary>Reads the reference data (E03).</summary>
    /// <param name="culture">The request's UI culture.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The reference data.</returns>
    public Task<ReferenceData> GetAsync(CultureInfo culture, CancellationToken ct) => reference.GetAsync(culture, ct);

    /// <summary>Whether <paramref name="market"/> is a configured market code.</summary>
    /// <param name="market">The code as received.</param>
    /// <returns>True when configured.</returns>
    public bool IsConfiguredMarket(string? market) =>
        !string.IsNullOrWhiteSpace(market) && defaults.Current.Markets.ContainsKey(new MarketCode(market));

    /// <summary>Lists the repairers of a market (E04).</summary>
    /// <param name="market">A configured market code (see <see cref="IsConfiguredMarket"/>).</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The repairers.</returns>
    public Task<IReadOnlyList<RepairerRecord>> RepairersAsync(string market, CancellationToken ct) =>
        reference.ListRepairersAsync(market, ct);

    /// <summary>Lists the vendors of a market (E05).</summary>
    /// <param name="market">A configured market code (see <see cref="IsConfiguredMarket"/>).</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The vendors.</returns>
    public Task<IReadOnlyList<VendorRecord>> VendorsAsync(string market, CancellationToken ct) =>
        reference.ListVendorsAsync(market, ct);
}
