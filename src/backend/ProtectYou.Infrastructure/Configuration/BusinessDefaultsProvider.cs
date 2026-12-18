using System.Collections.Frozen;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ProtectYou.Application.Common;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Logging;

namespace ProtectYou.Infrastructure.Configuration;

/// <summary>
/// Converts the validated <c>BusinessDefaults</c> options once into the Domain's immutable
/// <see cref="BusinessDefaultsSnapshot"/> (LLD-4, HLD-6.6, ADR-0012) and exposes it through the port
/// <see cref="IBusinessDefaults"/>. Registered as a singleton: one snapshot per configuration load, shared by
/// reference (LLD-H54 P7). Every dictionary and set handed to the snapshot is a frozen collection (H54-2).
/// Each snapshot load is logged once as <see cref="ConfigurationLog.BusinessDefaultsLoaded"/> with counts only (QH54-03).
/// </summary>
public sealed class BusinessDefaultsProvider : IBusinessDefaults
{
    /// <summary>Builds the snapshot once and logs the load.</summary>
    /// <param name="options">The options; reading <c>Value</c> runs the start-up validators, so an invalid section never reaches the Domain.</param>
    /// <param name="logger">The logger for <see cref="ConfigurationLog.BusinessDefaultsLoaded"/>.</param>
    public BusinessDefaultsProvider(IOptions<BusinessDefaultsOptions> options, ILogger<BusinessDefaultsProvider> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);

        var value = options.Value;
        Current = Build(value);
        ConfigurationLog.BusinessDefaultsLoaded(
            logger,
            value.Currencies.Count,
            Current.Markets.Count,
            Current.DeclineReasons.Count,
            Current.DocumentTypes.Count,
            Current.AllowedFileKinds.Count,
            Current.NotificationTriggers.Count);
    }

    /// <inheritdoc />
    public BusinessDefaultsSnapshot Current { get; }

    private static BusinessDefaultsSnapshot Build(BusinessDefaultsOptions options)
    {
        var currencies = new CurrencyTable(
            options.Currencies.ToFrozenDictionary(c => c.Code, c => c.MinorUnits, StringComparer.Ordinal));

        var markets = options.Markets
            .Select(m => new MarketDefaults(
                new MarketCode(m.Code),
                new Currency(m.Currency),
                m.ReferenceDateRule,
                m.PickUpOverdueHours,
                m.PaymentNeedsActionHours))
            .ToFrozenDictionary(m => m.Code);

        DeclineReasonDefinition[] declineReasons =
        [
            .. options.DeclineReasons.Select(r => new DeclineReasonDefinition(
                r.Code,
                r.ExcludedMarkets.Select(code => new MarketCode(code)).ToFrozenSet(),
                r.RequiresCoverageAlert)),
        ];

        var approvalThresholds = options.ApprovalThresholds.ToFrozenDictionary(
            t => new Currency(t.Currency),
            t => Money.Parse(t.Amount, new Currency(t.Currency), options.Currencies.First(c => c.Code == t.Currency).MinorUnits).Value);

        return new BusinessDefaultsSnapshot(
            currencies,
            markets,
            new LengthRule(options.Reason.Min, options.Reason.Max),
            new LengthRule(options.MessageText.Min, options.MessageText.Max),
            new LengthRule(options.NoteText.Min, options.NoteText.Max),
            declineReasons,
            [.. options.DocumentTypes],
            [.. options.AllowedFileKinds],
            options.MaxDocumentBytes,
            options.MaxDocumentsPerMessage,
            options.NotificationTriggers.ToFrozenSet(StringComparer.Ordinal),
            options.InSettlementDays,
            new Money(options.InMotorSurveyorThreshold.Amount, new Currency(options.InMotorSurveyorThreshold.Currency)),
            [.. options.AgeingBuckets.Select(b => new AgeingBucket(b.FromDays, b.ToDays))],
            approvalThresholds);
    }
}
