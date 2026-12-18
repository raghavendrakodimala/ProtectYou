using ProtectYou.Application.Claims;
using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Caseload;

/// <summary>
/// The history and ledger reads of one claim (E12, E13, E14; LLD-6 "History" and "Claim ledgers"). Implemented in
/// Infrastructure; each member opens its own read-only <c>REPEATABLE READ</c> transaction (LD-11, "Read snapshots and
/// transactions" (c)). The Api checks <c>order</c>, <c>cursor</c> and <c>limit</c> before any call.
/// </summary>
public interface IHistoryQueries
{
    /// <summary>E12: one page of the claim's audit events in the chosen order, keyset-paged by <paramref name="after"/>.</summary>
    /// <param name="claimId">The claim.</param>
    /// <param name="order">The order (default Newest at the Api).</param>
    /// <param name="after">The last row of the previous page, or null for the first page.</param>
    /// <param name="limit">The page size, 1 to 50 (checked by the Api).</param>
    /// <param name="ct">The abort token.</param>
    /// <returns>The page.</returns>
    Task<HistoryPage> GetHistoryAsync(Guid claimId, HistoryOrder order, HistoryCursor? after, int limit, CancellationToken ct);

    /// <summary>E13: the claim's reserve movements, <c>occurred_at</c> descending then <c>id</c> descending.</summary>
    /// <param name="claimId">The claim.</param>
    /// <param name="ct">The abort token.</param>
    /// <returns>Every movement.</returns>
    Task<IReadOnlyList<ReserveMovementRecord>> GetReserveMovementsAsync(Guid claimId, CancellationToken ct);

    /// <summary>E14: the claim's payments with their state history, <c>payment_number</c> descending.</summary>
    /// <param name="claimId">The claim.</param>
    /// <param name="ct">The abort token.</param>
    /// <returns>Every payment.</returns>
    Task<IReadOnlyList<PaymentDetailRecord>> GetPaymentDetailsAsync(Guid claimId, CancellationToken ct);
}

/// <summary>One history page: the rows and the position after the last row, or null on the last page.</summary>
/// <param name="Items">The audit events, in the requested order.</param>
/// <param name="Next">The cursor of the last row when more rows follow; the Api encodes it as <c>nextCursor</c>.</param>
public sealed record HistoryPage(IReadOnlyList<AuditEventRecord> Items, HistoryCursor? Next);

/// <summary>An audit event of the history (read record of <c>AuditEventDto</c>).</summary>
/// <param name="Id">The event id.</param>
/// <param name="EventType">The event type.</param>
/// <param name="Actor">The acting staff member; null for <c>NotificationFailed</c> (the SPA shows "System").</param>
/// <param name="OccurredAt">When it occurred.</param>
/// <param name="Changes">The before and after changes; staff and name tokens carry display names (LLD-2.10).</param>
/// <param name="Facts">The facts keyed by token; staff and name tokens carry display names.</param>
/// <param name="Reason">The free-text reason, or null.</param>
/// <param name="Link">The linked entity, or null.</param>
/// <param name="RelatedEventId">The primary event of the same command, or null.</param>
public sealed record AuditEventRecord(
    Guid Id,
    AuditEventType EventType,
    UserRef? Actor,
    DateTimeOffset OccurredAt,
    IReadOnlyList<AuditChange> Changes,
    IReadOnlyDictionary<string, string> Facts,
    string? Reason,
    LinkRecord? Link,
    Guid? RelatedEventId);

/// <summary>A linked entity as sent (read record of <c>LinkDto</c>).</summary>
/// <param name="EntityType">The kind of entity.</param>
/// <param name="EntityRef">The payment number (decimal text) for a Payment link, otherwise the entity id.</param>
public sealed record LinkRecord(LinkedEntityType EntityType, string EntityRef);

/// <summary>One change of an event as read (read record of <c>AuditChangeDto</c>).</summary>
/// <param name="Field">The field token.</param>
/// <param name="Before">The value before, or null.</param>
/// <param name="After">The value after, or null.</param>
public sealed record AuditChange(string Field, string? Before, string? After);

/// <summary>A reserve movement (read record of <c>ReserveMovementDto</c>).</summary>
/// <param name="Id">The movement id.</param>
/// <param name="CostType">The cost type.</param>
/// <param name="Kind">The movement kind.</param>
/// <param name="Delta">The change in the reserve.</param>
/// <param name="ResultingTotal">The reserve after the movement.</param>
/// <param name="Reason">The reason, or null.</param>
/// <param name="Actor">The staff member who made it.</param>
/// <param name="OccurredAt">When it occurred.</param>
public sealed record ReserveMovementRecord(
    Guid Id,
    CostType CostType,
    ReserveMovementKind Kind,
    Money Delta,
    Money ResultingTotal,
    string? Reason,
    UserRef Actor,
    DateTimeOffset OccurredAt);

/// <summary>A payment with its state history (read record of <c>PaymentDetailDto</c>).</summary>
/// <param name="Payment">The payment's summary fields.</param>
/// <param name="FailureReason">The failure reason code, or null.</param>
/// <param name="CancelReason">The cancel reason, or null.</param>
/// <param name="History">The state changes, <c>occurred_at</c> then <c>id</c> ascending.</param>
public sealed record PaymentDetailRecord(
    PaymentSummaryRecord Payment,
    string? FailureReason,
    string? CancelReason,
    IReadOnlyList<PaymentStateChangeRecord> History);

/// <summary>One state change of a payment (read record of <c>PaymentStateChangeDto</c>).</summary>
/// <param name="From">The previous status; null for the first change.</param>
/// <param name="To">The new status.</param>
/// <param name="Actor">The staff member who made the change.</param>
/// <param name="OccurredAt">When it occurred.</param>
/// <param name="Reason">The reason, or null.</param>
/// <param name="Reference">The payment reference, or null.</param>
public sealed record PaymentStateChangeRecord(
    PaymentStatus? From,
    PaymentStatus To,
    UserRef Actor,
    DateTimeOffset OccurredAt,
    string? Reason,
    string? Reference);
