using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// One status change of a payment (LLD-2.2); append-only. Persistence shape (T1.02, LD-15).
/// </summary>
public sealed class PaymentStateChange
{
    /// <summary>For EF Core materialization only (LD-15).</summary>
    private PaymentStateChange()
    {
    }

    /// <summary>Identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>Status before the change; null when the payment was requested.</summary>
    public PaymentStatus? From { get; private set; }

    /// <summary>Status after the change.</summary>
    public PaymentStatus To { get; private set; }

    /// <summary>The staff member who made the change.</summary>
    public Guid ActorId { get; private set; }

    /// <summary>When the change happened.</summary>
    public DateTimeOffset OccurredAt { get; private set; }

    /// <summary>Reason given for the change, if any.</summary>
    public string? Reason { get; private set; }

    /// <summary>Payment reference, if the change confirmed the payment.</summary>
    public string? Reference { get; private set; }

    /// <summary>The audit event written with the change.</summary>
    public Guid AuditEventId { get; private set; }

    /// <summary>
    /// Stretch 2: the approval threshold in force when the Claims Manager decided (FR-140, AC-66.12); null on every
    /// other change. Set together with <see cref="AmountAtDecision"/>, in the payment's currency.
    /// </summary>
    public Money? ThresholdInForce { get; private set; }

    /// <summary>Stretch 2: the payment's net amount at the decision (FR-140); null on every other change.</summary>
    public Money? AmountAtDecision { get; private set; }

    /// <summary>
    /// Creates a status change made by <paramref name="actorId"/> at the request's instant, with Id
    /// <c>Guid.CreateVersion7(ctx.Now)</c> (LD-04). Only the payment's own transitions create rows (append-only).
    /// </summary>
    /// <param name="from">The status before, or null when the payment is requested.</param>
    /// <param name="to">The status after.</param>
    /// <param name="actorId">The staff member making the change.</param>
    /// <param name="reason">The validated reason, or null.</param>
    /// <param name="reference">The payment reference when the change confirms the payment, or null.</param>
    /// <param name="auditEventId">The id the command allocated for its audit event (LLD-2.2 "Audit event id of a
    /// claim command"); never empty.</param>
    /// <param name="ctx">The command context.</param>
    /// <param name="thresholdInForce">Stretch 2: the threshold in force at an approval decision, or null.</param>
    /// <param name="amountAtDecision">Stretch 2: the net amount at an approval decision, or null; given with
    /// <paramref name="thresholdInForce"/> or not at all.</param>
    /// <returns>The state change.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="ctx"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="auditEventId"/> is empty, or only one decision amount is given.</exception>
    internal static PaymentStateChange Create(
        PaymentStatus? from,
        PaymentStatus to,
        Guid actorId,
        string? reason,
        string? reference,
        Guid auditEventId,
        CommandContext ctx,
        Money? thresholdInForce = null,
        Money? amountAtDecision = null)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        if ((thresholdInForce is null) != (amountAtDecision is null))
        {
            throw new ArgumentException("The threshold in force and the amount at decision are recorded together.", nameof(amountAtDecision));
        }

        if (auditEventId == Guid.Empty)
        {
            throw new ArgumentException("A state change carries its command's audit event id.", nameof(auditEventId));
        }

        return new PaymentStateChange
        {
            Id = Guid.CreateVersion7(ctx.Now),
            From = from,
            To = to,
            ActorId = actorId,
            OccurredAt = ctx.Now,
            Reason = reason,
            Reference = reference,
            AuditEventId = auditEventId,
            ThresholdInForce = thresholdInForce,
            AmountAtDecision = amountAtDecision,
        };
    }
}
