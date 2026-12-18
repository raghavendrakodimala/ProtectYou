namespace ProtectYou.Application.Reference;

/// <summary>
/// The reference data read record behind E03 (LLD-10 "T3.07", HLD-9.12): every limit and configured list the SPA reads,
/// with the labels already resolved in the request language by <c>EfReferenceData</c> (LD-27). Fields match
/// <c>ReferenceDataDto</c> one for one; the Api maps it with a static <c>From(...)</c>.
/// </summary>
/// <param name="BusinessToday">The UTC calendar date of the clock (the demo's reference date).</param>
/// <param name="Currencies">The configured currencies.</param>
/// <param name="Markets">The configured markets, each with its complaints-body line.</param>
/// <param name="DeclineReasons">The configured decline reasons, each with its label.</param>
/// <param name="DocumentTypes">The configured document types, each with its label.</param>
/// <param name="Adjusters">The users with the adjuster role, by display name.</param>
/// <param name="Reason">The reason length rule.</param>
/// <param name="NoteText">The file note length rule.</param>
/// <param name="MessageText">The message length rule.</param>
/// <param name="MaxDocumentBytes">The largest accepted document size in bytes.</param>
/// <param name="MaxDocumentsPerMessage">The most documents one repairer message may carry.</param>
/// <param name="AllowedContentTypes">The accepted content types (the kind to MIME table applied to the allowed file kinds).</param>
public sealed record ReferenceData(
    DateOnly BusinessToday,
    IReadOnlyList<CurrencyRecord> Currencies,
    IReadOnlyList<MarketRecord> Markets,
    IReadOnlyList<DeclineReasonRecord> DeclineReasons,
    IReadOnlyList<DocumentTypeRecord> DocumentTypes,
    IReadOnlyList<AdjusterRecord> Adjusters,
    LengthRuleRecord Reason,
    LengthRuleRecord NoteText,
    LengthRuleRecord MessageText,
    long MaxDocumentBytes,
    int MaxDocumentsPerMessage,
    IReadOnlyList<string> AllowedContentTypes);

/// <summary>A configured currency.</summary>
/// <param name="Code">The ISO code.</param>
/// <param name="MinorUnits">The number of minor unit digits.</param>
public sealed record CurrencyRecord(string Code, int MinorUnits);

/// <summary>A configured market.</summary>
/// <param name="Code">The market code.</param>
/// <param name="Currency">The market's currency code.</param>
/// <param name="ComplaintsBody">The complaints-body line, the reference label <c>Market.&lt;code&gt;.ComplaintsBody</c>.</param>
public sealed record MarketRecord(string Code, string Currency, string ComplaintsBody);

/// <summary>A configured decline reason.</summary>
/// <param name="Code">The reason code.</param>
/// <param name="Label">The reference label <c>DeclineReason.&lt;code&gt;</c>.</param>
/// <param name="ExcludedMarkets">The market codes where the reason may not be used.</param>
/// <param name="RequiresCoverageAlert">Whether the reason needs an active coverage alert.</param>
public sealed record DeclineReasonRecord(string Code, string Label, IReadOnlyList<string> ExcludedMarkets, bool RequiresCoverageAlert);

/// <summary>A configured document type.</summary>
/// <param name="Code">The code the SPA sends back as <c>documentType</c>.</param>
/// <param name="Label">The reference label <c>DocumentType.&lt;code&gt;</c>.</param>
public sealed record DocumentTypeRecord(string Code, string Label);

/// <summary>An adjuster, as the SPA lists one.</summary>
/// <param name="Id">The user id.</param>
/// <param name="DisplayName">The display name.</param>
public sealed record AdjusterRecord(Guid Id, string DisplayName);

/// <summary>A configured length range in characters.</summary>
/// <param name="Min">The smallest accepted length.</param>
/// <param name="Max">The largest accepted length.</param>
public sealed record LengthRuleRecord(int Min, int Max);

/// <summary>A repairer of the network (E04).</summary>
/// <param name="Id">The repairer id.</param>
/// <param name="Name">The name.</param>
/// <param name="Type">The repairer type name.</param>
/// <param name="Market">The market code.</param>
public sealed record RepairerRecord(Guid Id, string Name, string Type, string Market);

/// <summary>A vendor (E05).</summary>
/// <param name="Id">The vendor id.</param>
/// <param name="Name">The name.</param>
/// <param name="Type">The vendor type name.</param>
/// <param name="Market">The market code.</param>
public sealed record VendorRecord(Guid Id, string Name, string Type, string Market);
