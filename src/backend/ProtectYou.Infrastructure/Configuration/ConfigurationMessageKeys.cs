using System.Collections.Frozen;

namespace ProtectYou.Infrastructure.Configuration;

/// <summary>
/// Keys of the configuration family (<c>ConfigurationMessages.resx</c>) and each key's argument names (LLD-2.11
/// "Start-up and operator texts"; LLD-4; LLD-7 root validation; LLD-2.11 "Configured-code labels"). The completeness and placeholder tests (T-COMP,
/// T-PH) read this class. Arguments are configured codes and numbers only, never a secret or a path.
/// </summary>
public static class ConfigurationMessageKeys
{
    /// <summary>An entry of a code list has no code. Args: <c>section</c> (the configuration key of the list).</summary>
    public const string CodeMissing = "BusinessDefaults.CodeMissing";

    /// <summary>A currency code is not three upper-case letters. Args: <c>code</c>.</summary>
    public const string CurrencyCodeInvalid = "BusinessDefaults.CurrencyCodeInvalid";

    /// <summary>A currency code is listed more than once. Args: <c>code</c>.</summary>
    public const string CurrencyCodeDuplicate = "BusinessDefaults.CurrencyCodeDuplicate";

    /// <summary>A currency's minor units are outside 0–4. Args: <c>code</c>, <c>minorUnits</c>.</summary>
    public const string CurrencyMinorUnitsOutOfRange = "BusinessDefaults.CurrencyMinorUnitsOutOfRange";

    /// <summary>A market code is listed more than once. Args: <c>market</c>.</summary>
    public const string MarketCodeDuplicate = "BusinessDefaults.MarketCodeDuplicate";

    /// <summary>A market's currency is not in <c>Currencies</c>. Args: <c>market</c>, <c>currency</c>.</summary>
    public const string MarketCurrencyUnknown = "BusinessDefaults.MarketCurrencyUnknown";

    /// <summary>A market's hours value is zero or less. Args: <c>market</c>, <c>setting</c>.</summary>
    public const string MarketHoursNotPositive = "BusinessDefaults.MarketHoursNotPositive";

    /// <summary>A market's reference-date rule code is not known to the business calendar. Args: <c>market</c>, <c>rule</c>.</summary>
    public const string ReferenceDateRuleUnknown = "BusinessDefaults.ReferenceDateRuleUnknown";

    /// <summary>A length range is not 1 ≤ min ≤ max. Args: <c>setting</c>, <c>min</c>, <c>max</c>.</summary>
    public const string LengthRangeInvalid = "BusinessDefaults.LengthRangeInvalid";

    /// <summary>A decline reason code is listed more than once. Args: <c>code</c>.</summary>
    public const string DeclineReasonCodeDuplicate = "BusinessDefaults.DeclineReasonCodeDuplicate";

    /// <summary>A decline reason excludes a market that is not in <c>Markets</c>. Args: <c>code</c>, <c>market</c>.</summary>
    public const string ExcludedMarketUnknown = "BusinessDefaults.ExcludedMarketUnknown";

    /// <summary><c>DocumentTypes</c> is empty.</summary>
    public const string DocumentTypesEmpty = "BusinessDefaults.DocumentTypesEmpty";

    /// <summary>A document type code is not a known document type. Args: <c>code</c>.</summary>
    public const string DocumentTypeUnknown = "BusinessDefaults.DocumentTypeUnknown";

    /// <summary><c>AllowedFileKinds</c> is empty.</summary>
    public const string AllowedFileKindsEmpty = "BusinessDefaults.AllowedFileKindsEmpty";

    /// <summary><c>MaxDocumentBytes</c> is zero or less.</summary>
    public const string MaxDocumentBytesNotPositive = "BusinessDefaults.MaxDocumentBytesNotPositive";

    /// <summary><c>MaxDocumentsPerMessage</c> is less than 1.</summary>
    public const string MaxDocumentsPerMessageTooSmall = "BusinessDefaults.MaxDocumentsPerMessageTooSmall";

    /// <summary>A notification trigger name is not known. Args: <c>trigger</c>.</summary>
    public const string NotificationTriggerUnknown = "BusinessDefaults.NotificationTriggerUnknown";

    /// <summary><c>InSettlementDays</c> is zero or less.</summary>
    public const string InSettlementDaysNotPositive = "BusinessDefaults.InSettlementDaysNotPositive";

    /// <summary><c>AgeingBuckets</c> is empty, does not start at 0, has a gap or overlap, or its last bucket is not open-ended (S1).</summary>
    public const string AgeingBucketsInvalid = "BusinessDefaults.AgeingBucketsInvalid";
    /// <summary><c>InMotorSurveyorThreshold</c> is not more than 0, or its currency is not in <c>Currencies</c>. Args: <c>currency</c>.</summary>
    public const string InMotorSurveyorThresholdInvalid = "BusinessDefaults.InMotorSurveyorThresholdInvalid";

    /// <summary><c>ReplayWindowHours</c> is shorter than <c>Auth:TokenLifetime</c>. Args: <c>hours</c>, <c>tokenHours</c>.</summary>
    public const string ReplayWindowTooShort = "BusinessDefaults.ReplayWindowTooShort";

    /// <summary><c>Auth:TokenLifetime</c> is missing, not a time span, or not positive, so the replay window cannot be checked.</summary>
    public const string TokenLifetimeInvalid = "BusinessDefaults.TokenLifetimeInvalid";

    /// <summary><c>Documents:RootPath</c> is not an absolute path (after environment-variable expansion).</summary>
    public const string RootPathNotAbsolute = "Documents.RootPath.NotAbsolute";

    /// <summary><c>Documents:RootPath</c> is a drive or file-system root.</summary>
    public const string RootPathDriveRoot = "Documents.RootPath.DriveRoot";

    /// <summary><c>Documents:RootPath</c> is the user-profile folder itself.</summary>
    public const string RootPathProfileFolder = "Documents.RootPath.ProfileFolder";

    /// <summary><c>Documents:RootPath</c> is inside a git repository (an ancestor holds <c>.git</c>).</summary>
    public const string RootPathInsideRepository = "Documents.RootPath.InsideRepository";

    /// <summary><c>Documents:RootPath</c> is the web root or inside it.</summary>
    public const string RootPathInsideWebRoot = "Documents.RootPath.InsideWebRoot";

    /// <summary>
    /// Configured codes have no default-language reference label (LD-27, <see cref="ReferenceLabelsValidator"/>).
    /// Args: <c>keys</c> (every missing <c>ReferenceLabels</c> key, comma-separated).
    /// </summary>
    public const string ReferenceLabelsMissing = "ReferenceLabels.Missing";

    /// <summary>An approval threshold names a currency that is not in <c>Currencies</c>. Args: <c>currency</c>.</summary>
    public const string ApprovalThresholdCurrencyUnknown = "BusinessDefaults.ApprovalThresholdCurrencyUnknown";

    /// <summary>A listed currency has no approval threshold (LLD-4: one per configured currency). Args: <c>currency</c>.</summary>
    public const string ApprovalThresholdMissing = "BusinessDefaults.ApprovalThresholdMissing";

    /// <summary>A currency has more than one approval threshold. Args: <c>currency</c>.</summary>
    public const string ApprovalThresholdDuplicate = "BusinessDefaults.ApprovalThresholdDuplicate";

    /// <summary>An approval threshold amount is not a positive decimal within the currency's minor units. Args: <c>currency</c>.</summary>
    public const string ApprovalThresholdAmountInvalid = "BusinessDefaults.ApprovalThresholdAmountInvalid";

    /// <summary>Every key of the family with its argument names (the placeholders its English text must have).</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> ArgumentNames { get; } =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            [CodeMissing] = ["section"],
            [CurrencyCodeInvalid] = ["code"],
            [CurrencyCodeDuplicate] = ["code"],
            [CurrencyMinorUnitsOutOfRange] = ["code", "minorUnits"],
            [MarketCodeDuplicate] = ["market"],
            [MarketCurrencyUnknown] = ["market", "currency"],
            [MarketHoursNotPositive] = ["market", "setting"],
            [ReferenceDateRuleUnknown] = ["market", "rule"],
            [LengthRangeInvalid] = ["setting", "min", "max"],
            [DeclineReasonCodeDuplicate] = ["code"],
            [ExcludedMarketUnknown] = ["code", "market"],
            [DocumentTypesEmpty] = [],
            [DocumentTypeUnknown] = ["code"],
            [AllowedFileKindsEmpty] = [],
            [MaxDocumentBytesNotPositive] = [],
            [MaxDocumentsPerMessageTooSmall] = [],
            [NotificationTriggerUnknown] = ["trigger"],
            [InSettlementDaysNotPositive] = [],
            [AgeingBucketsInvalid] = [],
            [InMotorSurveyorThresholdInvalid] = ["currency"],
            [ReplayWindowTooShort] = ["hours", "tokenHours"],
            [TokenLifetimeInvalid] = [],
            [RootPathNotAbsolute] = [],
            [RootPathDriveRoot] = [],
            [RootPathProfileFolder] = [],
            [RootPathInsideRepository] = [],
            [RootPathInsideWebRoot] = [],
            [ReferenceLabelsMissing] = ["keys"],
            [ApprovalThresholdCurrencyUnknown] = ["currency"],
            [ApprovalThresholdMissing] = ["currency"],
            [ApprovalThresholdDuplicate] = ["currency"],
            [ApprovalThresholdAmountInvalid] = ["currency"],
        }.ToFrozenDictionary(StringComparer.Ordinal);
}
