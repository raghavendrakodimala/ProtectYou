using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProtectYou.Application.Common;
using ProtectYou.Application.Reference;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Documents;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Configuration;
using ProtectYou.Infrastructure.Text;

namespace ProtectYou.Infrastructure.Persistence;

/// <summary>
/// The reference data on the request's <see cref="WorkbenchDbContext"/> (E03 to E05, LLD-10 "T3.07", LLD-2.11
/// "Configured-code labels", LD-27). Builds <see cref="ReferenceData"/> from the business defaults snapshot, the
/// adjusters query and <see cref="ReferenceLabels"/> in the request culture. Scoped; every list read is untracked.
/// </summary>
/// <param name="context">The request's context.</param>
/// <param name="defaults">The business defaults snapshot.</param>
/// <param name="options">The validated business defaults options, the source of the configured currency list (the snapshot's table is lookup only).</param>
/// <param name="labels">The reference labels.</param>
/// <param name="time">The clock; <c>businessToday</c> is the UTC calendar date of it.</param>
public sealed class EfReferenceData(
    WorkbenchDbContext context,
    IBusinessDefaults defaults,
    IOptions<BusinessDefaultsOptions> options,
    ReferenceLabels labels,
    TimeProvider time) : IReferenceData
{
    /// <inheritdoc />
    public async Task<ReferenceData> GetAsync(CultureInfo culture, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(culture);

        var snapshot = defaults.Current;

        var adjusters = await context.Users
            .AsNoTracking()
            .Where(u => u.Role == Role.Adjuster)
            .OrderBy(u => u.DisplayName)
            .ThenBy(u => u.Id)
            .Select(u => new AdjusterRecord(u.Id, u.DisplayName))
            .ToListAsync(ct);

        var currencies = options.Value.Currencies
            .Select(c => new CurrencyRecord(c.Code, c.MinorUnits))
            .ToList();

        var markets = snapshot.Markets.Values
            .OrderBy(m => m.Code.Value, StringComparer.Ordinal)
            .Select(m => new MarketRecord(
                m.Code.Value,
                m.Currency.Code,
                labels.Get(ReferenceLabelKind.MarketComplaintsBody, m.Code.Value, culture)))
            .ToList();

        var declineReasons = snapshot.DeclineReasons
            .Select(r => new DeclineReasonRecord(
                r.Code,
                labels.Get(ReferenceLabelKind.DeclineReason, r.Code, culture),
                r.ExcludedMarkets.Select(m => m.Value).Order(StringComparer.Ordinal).ToList(),
                r.RequiresCoverageAlert))
            .ToList();

        var documentTypes = snapshot.DocumentTypes
            .Select(t => new DocumentTypeRecord(t, labels.Get(ReferenceLabelKind.DocumentType, t, culture)))
            .ToList();

        // The allowed kinds map to content types through the one kind to MIME table (T2.16), never a second table.
        var contentTypes = snapshot.AllowedFileKinds
            .Select(kind => FileKindContentTypes.Of(Enum.Parse<DetectedFileKind>(kind)))
            .ToList();

        return new ReferenceData(
            DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime),
            currencies,
            markets,
            declineReasons,
            documentTypes,
            adjusters,
            new LengthRuleRecord(snapshot.Reason.Min, snapshot.Reason.Max),
            new LengthRuleRecord(snapshot.NoteText.Min, snapshot.NoteText.Max),
            new LengthRuleRecord(snapshot.MessageText.Min, snapshot.MessageText.Max),
            snapshot.MaxDocumentBytes,
            snapshot.MaxDocumentsPerMessage,
            contentTypes);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RepairerRecord>> ListRepairersAsync(string market, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(market);

        var code = new MarketCode(market);
        var rows = await context.Repairers
            .AsNoTracking()
            .Where(r => r.Market == code)
            .OrderBy(r => r.Name)
            .ThenBy(r => r.Id)
            .ToListAsync(ct);

        return rows.Select(r => new RepairerRecord(r.Id, r.Name, r.Type.ToString(), r.Market.Value)).ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<VendorRecord>> ListVendorsAsync(string market, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(market);

        var code = new MarketCode(market);
        var rows = await context.Vendors
            .AsNoTracking()
            .Where(v => v.Market == code)
            .OrderBy(v => v.Name)
            .ThenBy(v => v.Id)
            .ToListAsync(ct);

        return rows.Select(v => new VendorRecord(v.Id, v.Name, v.Type.ToString(), v.Market.Value)).ToList();
    }

    /// <inheritdoc />
    public async Task<PartnerRecord?> FindPartnerAsync(PayeeType type, Guid id, CancellationToken ct)
    {
        switch (type)
        {
            case PayeeType.Repairer:
                var repairer = await context.Repairers.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, ct);
                return repairer is null ? null : new PartnerRecord(repairer.Id, repairer.Name, repairer.Market, null);
            case PayeeType.Vendor:
                var vendor = await context.Vendors.AsNoTracking().SingleOrDefaultAsync(v => v.Id == id, ct);
                return vendor is null ? null : new PartnerRecord(vendor.Id, vendor.Name, vendor.Market, vendor.Type.ToString());
            default:
                // Claimants are not reference data, and an undefined value is a programming error (A-T2.09 P-4).
                throw new ArgumentOutOfRangeException(nameof(type), type, "Only a repairer or a vendor is looked up in reference data.");
        }
    }
}
