using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Tests.Support;

/// <summary>
/// Arranges a <see cref="Payment"/> for Domain tests (T2.02a; LLD-2.2 r7.5 note) through <see cref="PrivateAccess"/>.
/// Used by <see cref="ClaimBuilder.WithPayment"/>, which supplies the payment number (count + 1), the claim currency,
/// the requester and the time. Defaults: an Indemnity payment to the claimant, gross 100.00, excess applied 0,
/// status <see cref="PaymentStatus.Requested"/>. Net is always gross − excess applied. The history holds one change
/// <c>null → Requested</c>, plus one <c>Requested → status</c> for a later status. A confirmed payment carries a
/// reference and a confirmation time (<c>ck_pay_confirmed</c>). Builders arrange state only; behaviour is tested
/// through the real <see cref="Claim"/> methods.
/// </summary>
internal sealed class PaymentBuilder
{
    /// <summary>Name of the private backing list of <see cref="Payment.History"/>.</summary>
    public const string HistoryField = "history";

    /// <summary>Default gross amount.</summary>
    public const decimal DefaultGross = 100.00m;

    /// <summary>Time between the request and a later status change.</summary>
    public static readonly TimeSpan StatusChangeDelay = TimeSpan.FromHours(1);

    private CostType costType = CostType.Indemnity;
    private PayeeType payeeType = PayeeType.Claimant;
    private Guid? payeeId;
    private decimal gross = DefaultGross;
    private decimal excessApplied;
    private PaymentStatus status = PaymentStatus.Requested;
    private Guid? retryOfPaymentId;
    private ApprovalTrigger? approvalTrigger;

    /// <summary>Sets the cost type.</summary>
    /// <param name="value">The cost type.</param>
    /// <returns>This builder.</returns>
    public PaymentBuilder WithCostType(CostType value)
    {
        costType = value;
        return this;
    }

    /// <summary>Sets the payee. Without it the payee is the claimant (the claim's claimant id).</summary>
    /// <param name="type">The payee type.</param>
    /// <param name="id">The payee id.</param>
    /// <returns>This builder.</returns>
    public PaymentBuilder WithPayee(PayeeType type, Guid id)
    {
        payeeType = type;
        payeeId = id;
        return this;
    }

    /// <summary>Sets the gross amount, in the claim currency.</summary>
    /// <param name="amount">The gross amount.</param>
    /// <returns>This builder.</returns>
    public PaymentBuilder WithGross(decimal amount)
    {
        gross = amount;
        return this;
    }

    /// <summary>Sets the excess applied, in the claim currency.</summary>
    /// <param name="amount">The excess applied.</param>
    /// <returns>This builder.</returns>
    public PaymentBuilder WithExcessApplied(decimal amount)
    {
        excessApplied = amount;
        return this;
    }

    /// <summary>Sets the payment status.</summary>
    /// <param name="value">The status.</param>
    /// <returns>This builder.</returns>
    public PaymentBuilder WithStatus(PaymentStatus value)
    {
        status = value;
        return this;
    }

    /// <summary>Links the payment as the retry of a failed payment (T2.08; INV-30). Without it there is no link.</summary>
    /// <param name="failedPaymentId">The id of the failed payment this payment retries.</param>
    /// <returns>This builder.</returns>
    public PaymentBuilder WithRetryOf(Guid failedPaymentId)
    {
        retryOfPaymentId = failedPaymentId;
        return this;
    }

    /// <summary>Marks the payment as one that needed the Claims Manager's approval at request time (Stretch 2, INV-43).</summary>
    /// <param name="trigger">The check that triggered the approval.</param>
    /// <returns>This builder.</returns>
    public PaymentBuilder RequiringApproval(ApprovalTrigger trigger = ApprovalTrigger.PaymentAmount)
    {
        approvalTrigger = trigger;
        return this;
    }

    /// <summary>Builds the payment.</summary>
    /// <param name="number">Per-claim payment number.</param>
    /// <param name="currency">The claim currency.</param>
    /// <param name="claimantId">The claim's claimant id, the default payee.</param>
    /// <param name="requestedBy">The requester, also the actor of every status change.</param>
    /// <param name="requestedAt">When the payment was requested.</param>
    /// <returns>The payment.</returns>
    public Payment Build(int number, Currency currency, Guid claimantId, Guid requestedBy, DateTimeOffset requestedAt)
    {
        var payment = PrivateAccess.Create<Payment>();
        PrivateAccess.Set(payment, nameof(Payment.Id), Guid.CreateVersion7());
        PrivateAccess.Set(payment, nameof(Payment.Number), number);
        PrivateAccess.Set(payment, nameof(Payment.CostType), costType);
        PrivateAccess.Set(payment, nameof(Payment.PayeeType), payeeType);
        PrivateAccess.Set(payment, nameof(Payment.PayeeId), payeeId ?? claimantId);
        PrivateAccess.Set(payment, nameof(Payment.Gross), new Money(gross, currency));
        PrivateAccess.Set(payment, nameof(Payment.ExcessApplied), new Money(excessApplied, currency));
        PrivateAccess.Set(payment, nameof(Payment.Net), new Money(gross - excessApplied, currency));
        PrivateAccess.Set(payment, nameof(Payment.Status), status);
        PrivateAccess.Set(payment, nameof(Payment.RequestedAt), requestedAt);
        PrivateAccess.Set(payment, nameof(Payment.RequestedBy), requestedBy);
        if (retryOfPaymentId is not null)
        {
            PrivateAccess.Set(payment, nameof(Payment.RetryOfPaymentId), retryOfPaymentId);
        }

        if (approvalTrigger is { } trigger)
        {
            PrivateAccess.Set(payment, nameof(Payment.RequiresApproval), true);
            PrivateAccess.Set(payment, nameof(Payment.ApprovalTrigger), (ApprovalTrigger?)trigger);
        }

        PrivateAccess.Append(payment, HistoryField, StateChange(null, PaymentStatus.Requested, requestedBy, requestedAt, reference: null));

        if (status != PaymentStatus.Requested)
        {
            var changedAt = requestedAt + StatusChangeDelay;
            string? reference = null;
            if (status == PaymentStatus.Confirmed)
            {
                reference = Reference(number);
                PrivateAccess.Set(payment, nameof(Payment.ConfirmedAt), (DateTimeOffset?)changedAt);
                PrivateAccess.Set(payment, nameof(Payment.Reference), reference);
            }

            PrivateAccess.Append(payment, HistoryField, StateChange(PaymentStatus.Requested, status, requestedBy, changedAt, reference));
        }

        return payment;
    }

    /// <summary>The simulated bank reference a confirmed payment of this number carries (test data only).</summary>
    /// <param name="number">The payment number.</param>
    /// <returns>The reference.</returns>
    public static string Reference(int number) => $"SIM-TEST-{number:D4}";

    private static PaymentStateChange StateChange(PaymentStatus? from, PaymentStatus to, Guid actorId, DateTimeOffset occurredAt, string? reference)
    {
        var change = PrivateAccess.Create<PaymentStateChange>();
        PrivateAccess.Set(change, nameof(PaymentStateChange.Id), Guid.CreateVersion7());
        PrivateAccess.Set(change, nameof(PaymentStateChange.From), from);
        PrivateAccess.Set(change, nameof(PaymentStateChange.To), to);
        PrivateAccess.Set(change, nameof(PaymentStateChange.ActorId), actorId);
        PrivateAccess.Set(change, nameof(PaymentStateChange.OccurredAt), occurredAt);
        PrivateAccess.Set(change, nameof(PaymentStateChange.Reference), reference);
        PrivateAccess.Set(change, nameof(PaymentStateChange.AuditEventId), Guid.CreateVersion7());
        return change;
    }
}
