using System.Collections.Frozen;
using System.Globalization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.Documents;
using ProtectYou.Domain.SharedKernel;
using static ProtectYou.Infrastructure.Configuration.BusinessDefaultsOptions;

namespace ProtectYou.Infrastructure.Configuration;

/// <summary>
/// Start-up validation of the <c>BusinessDefaults</c> section (LLD-4, HLD-6.6, SA-Q4, FR-125). Registered with
/// <c>ValidateOnStart</c>, so any failed rule refuses to start the host. Checks <b>consistency only</b>: no rule names
/// a fixed market list, and configured values themselves (which reason needs an alert, which market a reason
/// excludes) are configuration, not rules. Every message is read through <see cref="ConfigurationText"/> from
/// <c>ConfigurationMessages</c> (<c>BusinessDefaults.&lt;Rule&gt;</c>, H52) and names codes and numbers only.
/// </summary>
/// <param name="configuration">The host configuration, read for <c>Auth:TokenLifetime</c> (the replay window must be at least as long).</param>
public sealed class BusinessDefaultsValidator(IConfiguration configuration) : IValidateOptions<BusinessDefaultsOptions>
{
    /// <summary>The configuration key of the bearer token lifetime (Security "Token").</summary>
    public const string TokenLifetimeKey = "Auth:TokenLifetime";

    private const int MaxMinorUnits = 4;

    /// <summary>The reference-date rule codes the business calendar implements (DOM-101).</summary>
    private static readonly FrozenSet<string> KnownReferenceDateRules =
        FrozenSet.Create(StringComparer.Ordinal, BusinessCalendar.UtcRule);

    private static readonly FrozenSet<string> KnownDocumentTypes =
        Enum.GetNames<DocumentType>().ToFrozenSet(StringComparer.Ordinal);

    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, BusinessDefaultsOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var failures = new List<string>();
        var currencies = ValidateCurrencies(options, failures);
        var markets = ValidateMarkets(options, currencies, failures);
        ValidateLength(nameof(options.Reason), options.Reason, failures);
        ValidateLength(nameof(options.NoteText), options.NoteText, failures);
        ValidateLength(nameof(options.MessageText), options.MessageText, failures);
        ValidateDeclineReasons(options, markets, failures);
        ValidateDocuments(options, failures);
        ValidateTriggers(options, failures);
        ValidateApprovalThresholds(options, currencies, failures);

        if (options.InSettlementDays <= 0)
        {
            failures.Add(ConfigurationText.Get(ConfigurationMessageKeys.InSettlementDaysNotPositive));
        }

        ValidateAgeingBuckets(options, failures);
        var threshold = options.InMotorSurveyorThreshold;
        if (threshold is null || threshold.Amount <= 0m || !currencies.Contains(threshold.Currency ?? string.Empty))
        {
            failures.Add(ConfigurationText.Format(
                ConfigurationMessageKeys.InMotorSurveyorThresholdInvalid,
                ("currency", threshold?.Currency ?? string.Empty)));
        }

        ValidateReplayWindow(options, failures);

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static HashSet<string> ValidateCurrencies(BusinessDefaultsOptions options, List<string> failures)
    {
        var codes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var currency in options.Currencies)
        {
            var code = currency.Code ?? string.Empty;
            if (!IsIsoCurrencyCode(code))
            {
                failures.Add(ConfigurationText.Format(ConfigurationMessageKeys.CurrencyCodeInvalid, ("code", code)));
            }
            else if (!codes.Add(code))
            {
                failures.Add(ConfigurationText.Format(ConfigurationMessageKeys.CurrencyCodeDuplicate, ("code", code)));
            }

            if (currency.MinorUnits is < 0 or > MaxMinorUnits)
            {
                failures.Add(ConfigurationText.Format(
                    ConfigurationMessageKeys.CurrencyMinorUnitsOutOfRange,
                    ("code", code),
                    ("minorUnits", Number(currency.MinorUnits))));
            }
        }

        return codes;
    }

    private static HashSet<string> ValidateMarkets(BusinessDefaultsOptions options, HashSet<string> currencies, List<string> failures)
    {
        var codes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var market in options.Markets)
        {
            var code = market.Code ?? string.Empty;
            if (string.IsNullOrWhiteSpace(code))
            {
                failures.Add(ConfigurationText.Format(ConfigurationMessageKeys.CodeMissing, ("section", Section(nameof(options.Markets)))));
            }
            else if (!codes.Add(code))
            {
                failures.Add(ConfigurationText.Format(ConfigurationMessageKeys.MarketCodeDuplicate, ("market", code)));
            }

            var currency = market.Currency ?? string.Empty;
            if (!currencies.Contains(currency))
            {
                failures.Add(ConfigurationText.Format(
                    ConfigurationMessageKeys.MarketCurrencyUnknown,
                    ("market", code),
                    ("currency", currency)));
            }

            ValidateHours(code, nameof(MarketSettings.PickUpOverdueHours), market.PickUpOverdueHours, failures);
            ValidateHours(code, nameof(MarketSettings.PaymentNeedsActionHours), market.PaymentNeedsActionHours, failures);

            var rule = market.ReferenceDateRule ?? string.Empty;
            if (!KnownReferenceDateRules.Contains(rule))
            {
                failures.Add(ConfigurationText.Format(
                    ConfigurationMessageKeys.ReferenceDateRuleUnknown,
                    ("market", code),
                    ("rule", rule)));
            }
        }

        return codes;
    }

    private static void ValidateHours(string market, string setting, int hours, List<string> failures)
    {
        if (hours <= 0)
        {
            failures.Add(ConfigurationText.Format(
                ConfigurationMessageKeys.MarketHoursNotPositive,
                ("market", market),
                ("setting", setting)));
        }
    }

    private static void ValidateLength(string setting, LengthSettings? length, List<string> failures)
    {
        var min = length?.Min ?? 0;
        var max = length?.Max ?? 0;
        if (min < 1 || min > max)
        {
            failures.Add(ConfigurationText.Format(
                ConfigurationMessageKeys.LengthRangeInvalid,
                ("setting", Section(setting)),
                ("min", Number(min)),
                ("max", Number(max))));
        }
    }

    private static void ValidateDeclineReasons(BusinessDefaultsOptions options, HashSet<string> markets, List<string> failures)
    {
        var codes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var reason in options.DeclineReasons)
        {
            var code = reason.Code ?? string.Empty;
            if (string.IsNullOrWhiteSpace(code))
            {
                failures.Add(ConfigurationText.Format(ConfigurationMessageKeys.CodeMissing, ("section", Section(nameof(options.DeclineReasons)))));
            }
            else if (!codes.Add(code))
            {
                failures.Add(ConfigurationText.Format(ConfigurationMessageKeys.DeclineReasonCodeDuplicate, ("code", code)));
            }

            foreach (var excluded in reason.ExcludedMarkets ?? [])
            {
                if (!markets.Contains(excluded ?? string.Empty))
                {
                    failures.Add(ConfigurationText.Format(
                        ConfigurationMessageKeys.ExcludedMarketUnknown,
                        ("code", code),
                        ("market", excluded ?? string.Empty)));
                }
            }
        }
    }

    private static void ValidateDocuments(BusinessDefaultsOptions options, List<string> failures)
    {
        if (options.DocumentTypes is not { Count: > 0 })
        {
            failures.Add(ConfigurationText.Get(ConfigurationMessageKeys.DocumentTypesEmpty));
        }
        else
        {
            foreach (var code in options.DocumentTypes)
            {
                if (!KnownDocumentTypes.Contains(code ?? string.Empty))
                {
                    failures.Add(ConfigurationText.Format(ConfigurationMessageKeys.DocumentTypeUnknown, ("code", code ?? string.Empty)));
                }
            }
        }

        if (options.AllowedFileKinds is not { Count: > 0 })
        {
            failures.Add(ConfigurationText.Get(ConfigurationMessageKeys.AllowedFileKindsEmpty));
        }

        if (options.MaxDocumentBytes <= 0)
        {
            failures.Add(ConfigurationText.Get(ConfigurationMessageKeys.MaxDocumentBytesNotPositive));
        }

        if (options.MaxDocumentsPerMessage < 1)
        {
            failures.Add(ConfigurationText.Get(ConfigurationMessageKeys.MaxDocumentsPerMessageTooSmall));
        }
    }

    /// <summary>
    /// Checks the configured triggers against the one source of truth, <see cref="LetterTriggers.All"/> (the
    /// <c>Trigger</c> values of the <c>LetterFacts</c> subtypes; LLD-2.9, LLD-4 "known trigger names only", R2-4).
    /// </summary>
    private static void ValidateTriggers(BusinessDefaultsOptions options, List<string> failures)
    {
        foreach (var trigger in options.NotificationTriggers ?? [])
        {
            if (!LetterTriggers.All.Contains(trigger ?? string.Empty))
            {
                failures.Add(ConfigurationText.Format(ConfigurationMessageKeys.NotificationTriggerUnknown, ("trigger", trigger ?? string.Empty)));
            }
        }
    }

    /// <summary>
    /// Stretch 2 (LLD-4 "one per configured currency"): every entry names a listed currency once with a positive amount within the
    /// currency's minor units, and every listed currency has exactly one entry.
    /// </summary>
    private static void ValidateApprovalThresholds(BusinessDefaultsOptions options, HashSet<string> currencies, List<string> failures)
    {
        var thresholds = options.ApprovalThresholds ?? [];
        var minorUnits = (options.Currencies ?? []).Where(c => c.Code is not null).GroupBy(c => c.Code!).ToDictionary(g => g.Key, g => g.First().MinorUnits, StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var threshold in thresholds)
        {
            var currency = threshold.Currency ?? string.Empty;
            if (!currencies.Contains(currency))
            {
                failures.Add(ConfigurationText.Format(ConfigurationMessageKeys.ApprovalThresholdCurrencyUnknown, ("currency", currency)));
                continue;
            }

            if (!seen.Add(currency))
            {
                failures.Add(ConfigurationText.Format(ConfigurationMessageKeys.ApprovalThresholdDuplicate, ("currency", currency)));
            }

            var parsed = Money.Parse(threshold.Amount ?? string.Empty, new Currency(currency), minorUnits[currency]);
            if (!parsed.IsSuccess || !parsed.Value.IsPositive())
            {
                failures.Add(ConfigurationText.Format(ConfigurationMessageKeys.ApprovalThresholdAmountInvalid, ("currency", currency)));
            }
        }

        foreach (var currency in currencies.Order(StringComparer.Ordinal).Where(c => !seen.Contains(c)))
        {
            failures.Add(ConfigurationText.Format(ConfigurationMessageKeys.ApprovalThresholdMissing, ("currency", currency)));
        }
    }

    /// <summary>S1 (LLD-4): the first bucket starts at 0, each next starts the day after the previous ends, only the last is open-ended.</summary>
    private static void ValidateAgeingBuckets(BusinessDefaultsOptions options, List<string> failures)
    {
        var buckets = options.AgeingBuckets ?? [];
        var valid = buckets.Count > 0 && buckets[0].FromDays == 0;
        for (var i = 0; valid && i < buckets.Count; i++)
        {
            var last = i == buckets.Count - 1;
            var bucket = buckets[i];
            valid = last
                ? bucket.ToDays is null
                : bucket.ToDays is { } to && to >= bucket.FromDays && buckets[i + 1].FromDays == to + 1;
        }

        if (!valid)
        {
            failures.Add(ConfigurationText.Get(ConfigurationMessageKeys.AgeingBucketsInvalid));
        }
    }

    private void ValidateReplayWindow(BusinessDefaultsOptions options, List<string> failures)
    {
        if (!TimeSpan.TryParse(configuration[TokenLifetimeKey], CultureInfo.InvariantCulture, out var tokenLifetime)
            || tokenLifetime <= TimeSpan.Zero)
        {
            failures.Add(ConfigurationText.Get(ConfigurationMessageKeys.TokenLifetimeInvalid));
            return;
        }

        if (TimeSpan.FromHours(options.ReplayWindowHours) < tokenLifetime)
        {
            failures.Add(ConfigurationText.Format(
                ConfigurationMessageKeys.ReplayWindowTooShort,
                ("hours", Number(options.ReplayWindowHours)),
                ("tokenHours", tokenLifetime.TotalHours.ToString("0.##", CultureInfo.InvariantCulture))));
        }
    }

    private static bool IsIsoCurrencyCode(string code) =>
        code.Length == 3 && code.All(static c => c is >= 'A' and <= 'Z');

    private static string Section(string key) => $"{SectionName}:{key}";

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
}
