using System.Globalization;
using ProtectYou.Api.Common;
using ProtectYou.Api.Common.Text;
using ProtectYou.Application.Caseload;
using ProtectYou.Application.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.Claims;

/// <summary>E12 response.</summary>
/// <param name="Items">The page's events.</param>
/// <param name="NextCursor">The base64url cursor of the last row when more follow, else null.</param>
public sealed record HistoryPageDto(IReadOnlyList<AuditEventDto> Items, string? NextCursor)
{
    /// <summary>Maps a read record.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The wire value.</returns>
    public static HistoryPageDto From(HistoryPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return new HistoryPageDto([.. page.Items.Select(AuditEventDto.From)], page.Next?.Format());
    }
}

/// <summary>An audit event on the wire.</summary>
/// <param name="Id">The event id.</param>
/// <param name="EventType">The event type name.</param>
/// <param name="Actor">The actor; null for a system event.</param>
/// <param name="OccurredAt">When it occurred.</param>
/// <param name="Changes">The changes.</param>
/// <param name="Facts">The facts.</param>
/// <param name="Reason">The reason.</param>
/// <param name="Link">The linked entity.</param>
/// <param name="RelatedEventId">The related event.</param>
public sealed record AuditEventDto(
    Guid Id,
    string EventType,
    UserRefDto? Actor,
    DateTimeOffset OccurredAt,
    IReadOnlyList<AuditChangeDto> Changes,
    IReadOnlyDictionary<string, string> Facts,
    string? Reason,
    LinkDto? Link,
    Guid? RelatedEventId)
{
    /// <summary>Maps a read record, field for field.</summary>
    /// <param name="record">The record.</param>
    /// <returns>The wire value.</returns>
    public static AuditEventDto From(AuditEventRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return new AuditEventDto(
            record.Id,
            record.EventType.ToString(),
            record.Actor is null ? null : UserRefDto.From(record.Actor),
            record.OccurredAt,
            [.. record.Changes.Select(c => new AuditChangeDto(c.Field, c.Before, c.After))],
            record.Facts,
            record.Reason,
            record.Link is null ? null : new LinkDto(record.Link.EntityType.ToString(), record.Link.EntityRef),
            record.RelatedEventId);
    }
}

/// <summary>One change of an event on the wire.</summary>
/// <param name="Field">The field token.</param>
/// <param name="Before">The value before.</param>
/// <param name="After">The value after.</param>
public sealed record AuditChangeDto(string Field, string? Before, string? After);

/// <summary>A linked entity on the wire.</summary>
/// <param name="EntityType">The entity type name.</param>
/// <param name="EntityRef">The entity id.</param>
public sealed record LinkDto(string EntityType, string EntityRef);

/// <summary>A reserve movement on the wire (E13).</summary>
/// <param name="Id">The movement id.</param>
/// <param name="CostType">The cost type name.</param>
/// <param name="Kind">The kind name.</param>
/// <param name="Delta">The change.</param>
/// <param name="ResultingTotal">The reserve after the movement.</param>
/// <param name="Reason">The reason.</param>
/// <param name="Actor">The staff member.</param>
/// <param name="OccurredAt">When it occurred.</param>
public sealed record ReserveMovementDto(
    Guid Id,
    string CostType,
    string Kind,
    MoneyDto Delta,
    MoneyDto ResultingTotal,
    string? Reason,
    UserRefDto Actor,
    DateTimeOffset OccurredAt)
{
    /// <summary>Maps a read record, field for field.</summary>
    /// <param name="record">The record.</param>
    /// <param name="currencies">The configured currencies.</param>
    /// <returns>The wire value.</returns>
    public static ReserveMovementDto From(ReserveMovementRecord record, CurrencyTable currencies)
    {
        ArgumentNullException.ThrowIfNull(record);
        return new ReserveMovementDto(
            record.Id,
            record.CostType.ToString(),
            record.Kind.ToString(),
            MoneyDto.From(record.Delta, currencies),
            MoneyDto.From(record.ResultingTotal, currencies),
            record.Reason,
            UserRefDto.From(record.Actor),
            record.OccurredAt);
    }
}

/// <summary>A payment with its state history on the wire (E14).</summary>
/// <param name="Payment">The summary fields.</param>
/// <param name="FailureReason">The failure reason code.</param>
/// <param name="CancelReason">The cancel reason.</param>
/// <param name="History">The state changes.</param>
public sealed record PaymentDetailDto(
    PaymentSummaryDto Payment,
    string? FailureReason,
    string? CancelReason,
    IReadOnlyList<PaymentStateChangeDto> History)
{
    /// <summary>Maps a read record, field for field.</summary>
    /// <param name="record">The record.</param>
    /// <param name="currencies">The configured currencies.</param>
    /// <param name="text">The display-text resolver (LD-28).</param>
    /// <param name="culture">The request UI culture.</param>
    /// <returns>The wire value.</returns>
    public static PaymentDetailDto From(PaymentDetailRecord record, CurrencyTable currencies, ApiText text, CultureInfo? culture)
    {
        ArgumentNullException.ThrowIfNull(record);

        return new PaymentDetailDto(
            PaymentSummaryDto.From(record.Payment, currencies, text, culture),
            record.FailureReason,
            record.CancelReason,
            [.. record.History.Select(h => PaymentStateChangeDto.FromRecord(h))]);
    }
}

/// <summary>One state change of a payment on the wire.</summary>
/// <param name="From">The previous status name.</param>
/// <param name="To">The new status name.</param>
/// <param name="Actor">The staff member.</param>
/// <param name="OccurredAt">When it occurred.</param>
/// <param name="Reason">The reason.</param>
/// <param name="Reference">The reference.</param>
public sealed record PaymentStateChangeDto(
    string? From,
    string To,
    UserRefDto Actor,
    DateTimeOffset OccurredAt,
    string? Reason,
    string? Reference)
{
    /// <summary>Maps a read record, field for field. Named <c>FromRecord</c>: the wire member <c>From</c> takes the name <c>From</c>.</summary>
    /// <param name="record">The record.</param>
    /// <returns>The wire value.</returns>
    public static PaymentStateChangeDto FromRecord(PaymentStateChangeRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return new PaymentStateChangeDto(
            record.From?.ToString(),
            record.To.ToString(),
            UserRefDto.From(record.Actor),
            record.OccurredAt,
            record.Reason,
            record.Reference);
    }
}
