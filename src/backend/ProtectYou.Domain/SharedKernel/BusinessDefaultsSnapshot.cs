using System.Collections.Frozen;

namespace ProtectYou.Domain.SharedKernel;

/// <summary>
/// The immutable business defaults one command or read works with (LLD-2.1, LLD-4, HLD-6.6, FR-125). Built once from
/// the validated <c>BusinessDefaults</c> configuration by Infrastructure and passed in through the command context.
/// MVP members only (LD-18); codes, structure and values only, no display text (H52, LD-27).
/// </summary>
public sealed class BusinessDefaultsSnapshot
{
    /// <summary>Creates a snapshot; collections are copied so the snapshot stays immutable.</summary>
    /// <param name="currencies">The configured currency table.</param>
    /// <param name="markets">The configured markets, by code.</param>
    /// <param name="reason">The reason length rule.</param>
    /// <param name="messageText">The message length rule.</param>
    /// <param name="noteText">The file note length rule.</param>
    /// <param name="declineReasons">The configured decline reasons.</param>
    /// <param name="documentTypes">The configured document type codes.</param>
    /// <param name="allowedFileKinds">The accepted file kinds (<c>Pdf</c>, <c>Jpeg</c>, <c>Png</c>).</param>
    /// <param name="maxDocumentBytes">The largest accepted document size in bytes.</param>
    /// <param name="maxDocumentsPerMessage">The most documents one repairer message may carry (H49).</param>
    /// <param name="notificationTriggers">The letter triggers that are switched on.</param>
    /// <param name="inSettlementDays">The India settlement days value (H20).</param>
    /// <param name="ageingBuckets">The S1 dashboard ageing buckets (LLD-4 <c>AgeingBuckets[]</c>); none when omitted.</param>
    /// <param name="inMotorSurveyorThreshold">S4: the India motor surveyor advisory threshold; <c>null</c> switches the advisory off.</param>
    /// <param name="approvalThresholds">Stretch 2: the large-payment approval threshold per currency (FR-139); null
    /// or empty when none is configured, so no payment needs approval.</param>
    public BusinessDefaultsSnapshot(
        CurrencyTable currencies,
        IReadOnlyDictionary<MarketCode, MarketDefaults> markets,
        LengthRule reason,
        LengthRule messageText,
        LengthRule noteText,
        IReadOnlyList<DeclineReasonDefinition> declineReasons,
        IReadOnlyList<string> documentTypes,
        IReadOnlyList<string> allowedFileKinds,
        long maxDocumentBytes,
        int maxDocumentsPerMessage,
        IReadOnlySet<string> notificationTriggers,
        int inSettlementDays,
        Money? inMotorSurveyorThreshold = null,

        IReadOnlyList<AgeingBucket>? ageingBuckets = null,
        IReadOnlyDictionary<Currency, Money>? approvalThresholds = null)
    {
        ArgumentNullException.ThrowIfNull(currencies);
        ArgumentNullException.ThrowIfNull(markets);
        ArgumentNullException.ThrowIfNull(reason);
        ArgumentNullException.ThrowIfNull(messageText);
        ArgumentNullException.ThrowIfNull(noteText);
        ArgumentNullException.ThrowIfNull(declineReasons);
        ArgumentNullException.ThrowIfNull(documentTypes);
        ArgumentNullException.ThrowIfNull(allowedFileKinds);
        ArgumentNullException.ThrowIfNull(notificationTriggers);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxDocumentBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxDocumentsPerMessage);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(inSettlementDays);

        Currencies = currencies;
        Markets = markets.ToFrozenDictionary();
        Reason = reason;
        MessageText = messageText;
        NoteText = noteText;
        DeclineReasons = Array.AsReadOnly(declineReasons.ToArray());
        DocumentTypes = Array.AsReadOnly(documentTypes.ToArray());
        AllowedFileKinds = Array.AsReadOnly(allowedFileKinds.ToArray());
        MaxDocumentBytes = maxDocumentBytes;
        MaxDocumentsPerMessage = maxDocumentsPerMessage;
        NotificationTriggers = notificationTriggers.ToFrozenSet(StringComparer.Ordinal);
        InSettlementDays = inSettlementDays;
        AgeingBuckets = Array.AsReadOnly((ageingBuckets ?? []).ToArray());
        InMotorSurveyorThreshold = inMotorSurveyorThreshold;
        ApprovalThresholds = (approvalThresholds ?? new Dictionary<Currency, Money>()).ToFrozenDictionary();
    }

    /// <summary>The configured currency table.</summary>
    public CurrencyTable Currencies { get; }

    /// <summary>The configured markets, by code.</summary>
    public IReadOnlyDictionary<MarketCode, MarketDefaults> Markets { get; }

    /// <summary>The reason length rule (10–1000 by default).</summary>
    public LengthRule Reason { get; }

    /// <summary>The message length rule (1–4000 by default).</summary>
    public LengthRule MessageText { get; }

    /// <summary>The file note length rule (1–4000 by default).</summary>
    public LengthRule NoteText { get; }

    /// <summary>The configured decline reasons.</summary>
    public IReadOnlyList<DeclineReasonDefinition> DeclineReasons { get; }

    /// <summary>The configured document type codes.</summary>
    public IReadOnlyList<string> DocumentTypes { get; }

    /// <summary>The accepted file kinds.</summary>
    public IReadOnlyList<string> AllowedFileKinds { get; }

    /// <summary>The largest accepted document size in bytes.</summary>
    public long MaxDocumentBytes { get; }

    /// <summary>The most documents one repairer message may carry.</summary>
    public int MaxDocumentsPerMessage { get; }

    /// <summary>The letter triggers that are switched on.</summary>
    public IReadOnlySet<string> NotificationTriggers { get; }

    /// <summary>The India settlement days value.</summary>
    public int InSettlementDays { get; }

    /// <summary>The S1 dashboard ageing buckets, ascending and contiguous (DOM-95).</summary>
    public IReadOnlyList<AgeingBucket> AgeingBuckets { get; }
    /// <summary>S4: the India motor surveyor advisory threshold (INR 50,000.00 by default); <c>null</c> when not configured.</summary>
    public Money? InMotorSurveyorThreshold { get; }

    /// <summary>Stretch 2: the large-payment approval threshold per currency (FR-139); empty when none is configured.</summary>
    public IReadOnlyDictionary<Currency, Money> ApprovalThresholds { get; }
}
