using ProtectYou.Api.Claims;
using ProtectYou.Application.Reference;

namespace ProtectYou.Api.Reference;

/// <summary>E03 response (design.md "DTOs", HLD-9.12): every limit and configured list the SPA reads.</summary>
public sealed record ReferenceDataDto(
    DateOnly BusinessToday,
    IReadOnlyList<CurrencyDto> Currencies,
    IReadOnlyList<MarketDto> Markets,
    IReadOnlyList<DeclineReasonDto> DeclineReasons,
    IReadOnlyList<DocumentTypeDto> DocumentTypes,
    IReadOnlyList<UserRefDto> Adjusters,
    LengthRuleDto Reason,
    LengthRuleDto NoteText,
    LengthRuleDto MessageText,
    long MaxDocumentBytes,
    int MaxDocumentsPerMessage,
    IReadOnlyList<string> AllowedContentTypes)
{
    /// <summary>Maps the Application read record field for field.</summary>
    /// <param name="data">The read record.</param>
    /// <returns>The wire record.</returns>
    public static ReferenceDataDto From(ReferenceData data)
    {
        ArgumentNullException.ThrowIfNull(data);

        return new ReferenceDataDto(
            data.BusinessToday,
            [.. data.Currencies.Select(CurrencyDto.From)],
            [.. data.Markets.Select(MarketDto.From)],
            [.. data.DeclineReasons.Select(DeclineReasonDto.From)],
            [.. data.DocumentTypes.Select(DocumentTypeDto.From)],
            [.. data.Adjusters.Select(a => new UserRefDto(a.Id, a.DisplayName))],
            LengthRuleDto.From(data.Reason),
            LengthRuleDto.From(data.NoteText),
            LengthRuleDto.From(data.MessageText),
            data.MaxDocumentBytes,
            data.MaxDocumentsPerMessage,
            data.AllowedContentTypes);
    }
}

/// <summary>A configured currency.</summary>
public sealed record CurrencyDto(string Code, int MinorUnits)
{
    /// <summary>Maps the Application read record.</summary>
    /// <param name="record">The read record.</param>
    /// <returns>The wire record.</returns>
    public static CurrencyDto From(CurrencyRecord record) => new(record.Code, record.MinorUnits);
}

/// <summary>A configured market; <c>ComplaintsBody</c> is the reference label in the request language.</summary>
public sealed record MarketDto(string Code, string Currency, string ComplaintsBody)
{
    /// <summary>Maps the Application read record.</summary>
    /// <param name="record">The read record.</param>
    /// <returns>The wire record.</returns>
    public static MarketDto From(MarketRecord record) => new(record.Code, record.Currency, record.ComplaintsBody);
}

/// <summary>A configured decline reason; <c>Label</c> is the reference label in the request language.</summary>
public sealed record DeclineReasonDto(string Code, string Label, IReadOnlyList<string> ExcludedMarkets, bool RequiresCoverageAlert)
{
    /// <summary>Maps the Application read record.</summary>
    /// <param name="record">The read record.</param>
    /// <returns>The wire record.</returns>
    public static DeclineReasonDto From(DeclineReasonRecord record) =>
        new(record.Code, record.Label, record.ExcludedMarkets, record.RequiresCoverageAlert);
}

/// <summary>A configured document type; <c>Code</c> is sent back as <c>documentType</c>.</summary>
public sealed record DocumentTypeDto(string Code, string Label)
{
    /// <summary>Maps the Application read record.</summary>
    /// <param name="record">The read record.</param>
    /// <returns>The wire record.</returns>
    public static DocumentTypeDto From(DocumentTypeRecord record) => new(record.Code, record.Label);
}

/// <summary>A configured length range.</summary>
public sealed record LengthRuleDto(int Min, int Max)
{
    /// <summary>Maps the Application read record.</summary>
    /// <param name="record">The read record.</param>
    /// <returns>The wire record.</returns>
    public static LengthRuleDto From(LengthRuleRecord record) => new(record.Min, record.Max);
}

/// <summary>A repairer (E04).</summary>
public sealed record RepairerDto(Guid Id, string Name, string Type, string Market)
{
    /// <summary>Maps the Application read record.</summary>
    /// <param name="record">The read record.</param>
    /// <returns>The wire record.</returns>
    public static RepairerDto From(RepairerRecord record) => new(record.Id, record.Name, record.Type, record.Market);
}

/// <summary>A vendor (E05).</summary>
public sealed record VendorDto(Guid Id, string Name, string Type, string Market)
{
    /// <summary>Maps the Application read record.</summary>
    /// <param name="record">The read record.</param>
    /// <returns>The wire record.</returns>
    public static VendorDto From(VendorRecord record) => new(record.Id, record.Name, record.Type, record.Market);
}
