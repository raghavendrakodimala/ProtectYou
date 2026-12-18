namespace ProtectYou.Infrastructure.Configuration;

/// <summary>
/// The <c>BusinessDefaults</c> configuration section (LLD-4, HLD-6.6, ADR-0012, FR-125, NFR-15): codes, structure
/// and values only, never display text (H52, LD-27). MVP keys and the S1 key <c>AgeingBuckets</c> (no S2 or S4 keys yet). Validated at start-up
/// by <see cref="BusinessDefaultsValidator"/> and turned into the Domain snapshot by
/// <see cref="BusinessDefaultsProvider"/>. Settable properties for the configuration binder (LLD-H54 P7).
/// </summary>
public sealed class BusinessDefaultsOptions
{
    /// <summary>The configuration section name.</summary>
    public const string SectionName = "BusinessDefaults";

    /// <summary>The currency table: ISO code and minor units.</summary>
    public List<CurrencySettings> Currencies { get; set; } = [];

    /// <summary>The markets (table-driven, SA-Q4: no market list in code).</summary>
    public List<MarketSettings> Markets { get; set; } = [];

    /// <summary>The reason length range (10–1000 by default).</summary>
    public LengthSettings Reason { get; set; } = new();

    /// <summary>The file note length range (1–4000 by default).</summary>
    public LengthSettings NoteText { get; set; } = new();

    /// <summary>The message length range (1–4000 by default).</summary>
    public LengthSettings MessageText { get; set; } = new();

    /// <summary>The decline reasons (codes only; labels are reference labels, LD-27).</summary>
    public List<DeclineReasonSettings> DeclineReasons { get; set; } = [];

    /// <summary>The document type codes (each a <c>DocumentType</c> value).</summary>
    public List<string> DocumentTypes { get; set; } = [];

    /// <summary>The accepted file kinds (<c>Pdf</c>, <c>Jpeg</c>, <c>Png</c>).</summary>
    public List<string> AllowedFileKinds { get; set; } = [];

    /// <summary>The largest accepted document size in bytes.</summary>
    public long MaxDocumentBytes { get; set; }

    /// <summary>The most documents one repairer message may carry (H49).</summary>
    public int MaxDocumentsPerMessage { get; set; }

    /// <summary>The letter triggers that are switched on (<c>Approved</c>, <c>Declined</c>, <c>PaymentConfirmed</c>).</summary>
    public List<string> NotificationTriggers { get; set; } = [];

    /// <summary>The India settlement days value (held, not enforced, H20).</summary>
    public int InSettlementDays { get; set; }

    /// <summary>The S1 dashboard ageing buckets (LLD-4 <c>AgeingBuckets[]</c>, DOM-95): contiguous and ascending, the last open-ended.</summary>
    public List<AgeingBucketSettings> AgeingBuckets { get; set; } = [];
    /// <summary>S4: the India motor surveyor advisory threshold (amount and currency, DOM-102).</summary>
    public ThresholdSettings InMotorSurveyorThreshold { get; set; } = new();
    /// <summary>Stretch 2: the large-payment approval threshold per currency (FR-139); exactly one entry for every listed currency (LLD-4).</summary>
    public List<ApprovalThresholdSettings> ApprovalThresholds { get; set; } = [];

    /// <summary>How long idempotency records are kept, in hours (at least <c>Auth:TokenLifetime</c>, SA-02).</summary>
    public int ReplayWindowHours { get; set; }

    /// <summary>One entry of <c>AgeingBuckets[]</c>.</summary>
    public sealed class AgeingBucketSettings
    {
        /// <summary>The first day of the bucket (the first bucket starts at 0).</summary>
        public int FromDays { get; set; }

        /// <summary>The last day of the bucket; absent (null) for the last, open-ended bucket.</summary>
        public int? ToDays { get; set; }
    }

    /// <summary>An amount with its currency (<c>InMotorSurveyorThreshold</c>).</summary>
    public sealed class ThresholdSettings
    {
        /// <summary>The amount (more than 0).</summary>
        public decimal Amount { get; set; }

        /// <summary>The currency code (listed in <c>Currencies</c>).</summary>
        public string Currency { get; set; } = string.Empty;
    }

    /// <summary>One entry of <c>Currencies[]</c>.</summary>
    public sealed class CurrencySettings
    {
        /// <summary>The ISO 4217 code (three upper-case letters).</summary>
        public string Code { get; set; } = string.Empty;

        /// <summary>The minor units (0–4).</summary>
        public int MinorUnits { get; set; }
    }

    /// <summary>One entry of <c>ApprovalThresholds[]</c> (Stretch 2).</summary>
    public sealed class ApprovalThresholdSettings
    {
        /// <summary>The currency code (listed in <c>Currencies</c>).</summary>
        public string Currency { get; set; } = string.Empty;

        /// <summary>The threshold amount as a decimal string with at most the currency's minor units (for example <c>5000.00</c>).</summary>
        public string Amount { get; set; } = string.Empty;
    }

    /// <summary>One entry of <c>Markets[]</c>.</summary>
    public sealed class MarketSettings
    {
        /// <summary>The market code.</summary>
        public string Code { get; set; } = string.Empty;

        /// <summary>The market's currency code (listed in <c>Currencies</c>).</summary>
        public string Currency { get; set; } = string.Empty;

        /// <summary>The reference-date rule code (<c>Utc</c>, DOM-101).</summary>
        public string ReferenceDateRule { get; set; } = string.Empty;

        /// <summary>Clock hours after reporting before a <c>Lodged</c> claim is overdue (flag c).</summary>
        public int PickUpOverdueHours { get; set; }

        /// <summary>Clock hours a payment may wait before it needs action (flag i).</summary>
        public int PaymentNeedsActionHours { get; set; }
    }

    /// <summary>A length range in characters.</summary>
    public sealed class LengthSettings
    {
        /// <summary>The smallest accepted length.</summary>
        public int Min { get; set; }

        /// <summary>The largest accepted length.</summary>
        public int Max { get; set; }
    }

    /// <summary>One entry of <c>DeclineReasons[]</c>.</summary>
    public sealed class DeclineReasonSettings
    {
        /// <summary>The decline reason code.</summary>
        public string Code { get; set; } = string.Empty;

        /// <summary>The market codes where the reason may not be used (each listed in <c>Markets</c>).</summary>
        public List<string> ExcludedMarkets { get; set; } = [];

        /// <summary>Whether the reason needs an active coverage alert.</summary>
        public bool RequiresCoverageAlert { get; set; }
    }
}
