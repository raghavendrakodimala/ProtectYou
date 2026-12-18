using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// A payment on a claim (LLD-2.2). <see cref="Number"/> is the per-claim payment number (LD-02).
/// Persistence shape (T1.02, LD-15); behaviour is added in G2.
/// </summary>
public sealed class Payment
{
    /// <summary>The failure reason code of a simulated bank rejection (LLD-3.2 P3; a code, never text, H52).</summary>
    private const string SimulatedRejection = "SimulatedRejection";

    private readonly List<PaymentStateChange> history = [];

    /// <summary>For EF Core materialization only (LD-15).</summary>
    private Payment()
    {
    }

    /// <summary>Identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>Per-claim payment number, starting at 1, never reused (LD-02).</summary>
    public int Number { get; private set; }

    /// <summary>Cost type of the payment.</summary>
    public CostType CostType { get; private set; }

    /// <summary>Type of payee.</summary>
    public PayeeType PayeeType { get; private set; }

    /// <summary>The payee.</summary>
    public Guid PayeeId { get; private set; }

    /// <summary>Expense label (Expense payments only).</summary>
    public ExpenseLabel? ExpenseLabel { get; private set; }

    /// <summary>Gross amount.</summary>
    public Money Gross { get; private set; } = null!;

    /// <summary>Policy excess deducted from the gross amount.</summary>
    public Money ExcessApplied { get; private set; } = null!;

    /// <summary>Net amount paid.</summary>
    public Money Net { get; private set; } = null!;

    /// <summary>Payment status.</summary>
    public PaymentStatus Status { get; private set; }

    /// <summary>When the payment was requested.</summary>
    public DateTimeOffset RequestedAt { get; private set; }

    /// <summary>The staff member who requested the payment.</summary>
    public Guid RequestedBy { get; private set; }

    /// <summary>When the payment was confirmed, if it was.</summary>
    public DateTimeOffset? ConfirmedAt { get; private set; }

    /// <summary>Simulated bank reference, once confirmed.</summary>
    public string? Reference { get; private set; }

    /// <summary>Failure reason, if the payment failed.</summary>
    public string? FailureReason { get; private set; }

    /// <summary>Cancel reason, if the payment was cancelled.</summary>
    public string? CancelReason { get; private set; }

    /// <summary>The failed payment this payment retries, if any.</summary>
    public Guid? RetryOfPaymentId { get; private set; }

    /// <summary>
    /// Stretch 2: whether the payment needed the Claims Manager's approval, decided once at request time and kept
    /// (INV-43). False for every MVP payment.
    /// </summary>
    public bool RequiresApproval { get; private set; }

    /// <summary>Stretch 2: the check that made the payment need approval; null when it needed none.</summary>
    public ApprovalTrigger? ApprovalTrigger { get; private set; }

    /// <summary>Status changes of the payment, oldest first.</summary>
    public IReadOnlyList<PaymentStateChange> History => history;

    /// <summary>
    /// Whether the payment is waiting to be sent, so it holds money not yet paid (DOM-68): status
    /// <see cref="PaymentStatus.Requested"/>, awaiting approval included, or <see cref="PaymentStatus.Authorised"/>
    /// (INV-45).
    /// </summary>
    /// <returns>True while the payment waits.</returns>
    public bool IsWaiting() => Status is PaymentStatus.Requested or PaymentStatus.Authorised;

    /// <summary>
    /// Stretch 2: whether the payment waits for the Claims Manager's decision (LLD-3.2 P5, P6): status
    /// <see cref="PaymentStatus.Requested"/> with <see cref="RequiresApproval"/>.
    /// </summary>
    /// <returns>True while the payment awaits approval.</returns>
    public bool IsAwaitingApproval() => Status == PaymentStatus.Requested && RequiresApproval;

    /// <summary>
    /// Whether the payment is in a final state (LLD-3.2 final-state row, INV-31): <see cref="PaymentStatus.Confirmed"/>,
    /// <see cref="PaymentStatus.Failed"/>, <see cref="PaymentStatus.Cancelled"/> or <see cref="PaymentStatus.Rejected"/>.
    /// </summary>
    /// <returns>True when no further transition is allowed.</returns>
    public bool IsFinal() =>
        Status is PaymentStatus.Confirmed or PaymentStatus.Failed or PaymentStatus.Cancelled or PaymentStatus.Rejected;

    /// <summary>
    /// Records a requested payment (LLD-3.2 P1; LD-02, LD-04, LD-19): called only by <c>Claim.RequestPayment</c> after
    /// <c>Claim.EvaluatePayment</c> passed, with the evaluated figures unchanged. The id is a Guid version 7 at the
    /// request's instant; the status is <see cref="PaymentStatus.Requested"/>, and the history holds its first state
    /// change (null → <c>Requested</c>) carrying the command's audit event id.
    /// </summary>
    /// <param name="number">The per-claim payment number (count + 1, LD-02).</param>
    /// <param name="instruction">What was asked to pay (cost type, payee, Expense label).</param>
    /// <param name="figures">The evaluated gross, excess applied and net.</param>
    /// <param name="retryOfPaymentId">The failed payment this request retries (INV-30), or null.</param>
    /// <param name="requestedBy">The requesting staff member.</param>
    /// <param name="auditEventId">The id allocated for the command's audit event (LLD-2.2).</param>
    /// <param name="ctx">The command context (the request's instant).</param>
    /// <returns>The new payment.</returns>
    internal static Payment Request(
        int number,
        PaymentInstruction instruction,
        PaymentPreview figures,
        Guid? retryOfPaymentId,
        Guid requestedBy,
        Guid auditEventId,
        CommandContext ctx)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        ArgumentNullException.ThrowIfNull(instruction);
        ArgumentNullException.ThrowIfNull(figures);
        ArgumentNullException.ThrowIfNull(ctx);

        var payment = new Payment
        {
            Id = Guid.CreateVersion7(ctx.Now),
            Number = number,
            CostType = instruction.CostType,
            PayeeType = instruction.PayeeType,
            PayeeId = instruction.PayeeId,
            ExpenseLabel = instruction.ExpenseLabel,
            Gross = figures.Gross,
            ExcessApplied = figures.ExcessApplied,
            Net = figures.Net,
            Status = PaymentStatus.Requested,
            RequestedAt = ctx.Now,
            RequestedBy = requestedBy,
            RetryOfPaymentId = retryOfPaymentId,
            RequiresApproval = figures.RequiresApproval,
            ApprovalTrigger = figures.ApprovalTrigger,
        };
        payment.history.Add(PaymentStateChange.Create(null, PaymentStatus.Requested, requestedBy, null, null, auditEventId, ctx));
        return payment;
    }

    /// <summary>
    /// The state rule of a payment step towards <paramref name="target"/> (LLD-3.2 P2–P4 and the final-state row;
    /// INV-31, INV-32, LD-09), shared by <see cref="Confirm"/>, <see cref="Fail"/>, <see cref="Cancel"/> and by
    /// <c>Claim</c>, which must know the outcome before its later guards and before it allocates the audit event id
    /// (LLD-2.2 "Payment commands"). A waiting payment may take the step (true). Repeating Send on a
    /// <see cref="PaymentStatus.Confirmed"/> payment or Cancel on a <see cref="PaymentStatus.Cancelled"/> one changes
    /// nothing (false). Anything else is refused with <c>PAYMENT_INVALID_TRANSITION</c> (variant <c>Final</c> for a
    /// final status).
    /// </summary>
    /// <param name="target">The status the step leads to.</param>
    /// <returns>True when the step changes the payment, false for an LD-09 repeat, or the refusal.</returns>
    internal Result<bool> CheckStep(PaymentStatus target)
    {
        if (Status == target && target is (PaymentStatus.Confirmed or PaymentStatus.Cancelled))
        {
            return Result<bool>.Success(false);
        }

        return IsWaiting()
            ? Result<bool>.Success(true)
            : Result<bool>.Failure(DomainErrors.PaymentInvalidTransition(Status));
    }

    /// <summary>
    /// Confirms the payment as sent (LLD-3.2 P2; INV-31, INV-32): a waiting payment becomes
    /// <see cref="PaymentStatus.Confirmed"/> with <paramref name="reference"/> and the request's instant as
    /// <see cref="ConfirmedAt"/>, and appends one state change carrying the command's audit event id. Called only by
    /// <c>Claim.SendPayment</c> after its guards.
    /// </summary>
    /// <param name="actor">The sending staff member.</param>
    /// <param name="reference">The simulated bank reference.</param>
    /// <param name="auditEventId">The id allocated for the command's audit event (LLD-2.2).</param>
    /// <param name="ctx">The command context (the request's instant).</param>
    /// <returns>True when confirmed; false when already <see cref="PaymentStatus.Confirmed"/> (LD-09, no change); or
    /// <c>PAYMENT_INVALID_TRANSITION</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="actor"/> or <paramref name="ctx"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="reference"/> is null, empty or white space.</exception>
    internal Result<bool> Confirm(Actor actor, string reference, Guid auditEventId, CommandContext ctx)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentException.ThrowIfNullOrWhiteSpace(reference);
        ArgumentNullException.ThrowIfNull(ctx);

        var step = CheckStep(PaymentStatus.Confirmed);
        if (!step.IsSuccess || !step.Value)
        {
            return step;
        }

        ConfirmedAt = ctx.Now;
        Reference = reference;
        return MoveTo(PaymentStatus.Confirmed, actor, null, reference, auditEventId, ctx);
    }

    /// <summary>
    /// Records a simulated bank rejection (LLD-3.2 P3; INV-31): a waiting payment becomes
    /// <see cref="PaymentStatus.Failed"/> with the failure reason code <c>SimulatedRejection</c>, and appends one state
    /// change carrying the command's audit event id. Its amount and excess are freed by derivation. Called only by
    /// <c>Claim.SimulateBankRejection</c> after its guards.
    /// </summary>
    /// <param name="actor">The staff member simulating the rejection.</param>
    /// <param name="auditEventId">The id allocated for the command's audit event (LLD-2.2).</param>
    /// <param name="ctx">The command context (the request's instant).</param>
    /// <returns>True when failed, or <c>PAYMENT_INVALID_TRANSITION</c> (a repeat is not an LD-09 case).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="actor"/> or <paramref name="ctx"/> is null.</exception>
    internal Result<bool> Fail(Actor actor, Guid auditEventId, CommandContext ctx)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(ctx);

        var step = CheckStep(PaymentStatus.Failed);
        if (!step.IsSuccess)
        {
            return step;
        }

        FailureReason = SimulatedRejection;
        return MoveTo(PaymentStatus.Failed, actor, null, null, auditEventId, ctx);
    }

    /// <summary>
    /// Cancels the payment (LLD-3.2 P4; INV-31, INV-32): a waiting payment becomes
    /// <see cref="PaymentStatus.Cancelled"/> with the cancel reason, and appends one state change carrying the reason
    /// and the command's audit event id. Its amount and excess are freed by derivation. Called only by
    /// <c>Claim.CancelPayment</c> after its guards.
    /// </summary>
    /// <param name="actor">The cancelling staff member.</param>
    /// <param name="reason">The validated cancel reason (INV-36).</param>
    /// <param name="auditEventId">The id allocated for the command's audit event (LLD-2.2).</param>
    /// <param name="ctx">The command context (the request's instant).</param>
    /// <returns>True when cancelled; false when already <see cref="PaymentStatus.Cancelled"/> (LD-09, no change); or
    /// <c>PAYMENT_INVALID_TRANSITION</c>.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal Result<bool> Cancel(Actor actor, ReasonText reason, Guid auditEventId, CommandContext ctx)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(reason);
        ArgumentNullException.ThrowIfNull(ctx);

        var step = CheckStep(PaymentStatus.Cancelled);
        if (!step.IsSuccess || !step.Value)
        {
            return step;
        }

        CancelReason = reason.Value;
        return MoveTo(PaymentStatus.Cancelled, actor, reason.Value, null, auditEventId, ctx);
    }

    /// <summary>
    /// Stretch 2: approves a payment awaiting approval (LLD-3.2 P5; INV-44): <see cref="PaymentStatus.Requested"/> →
    /// <see cref="PaymentStatus.Authorised"/>, and appends one state change carrying the approver, the threshold in
    /// force, the net amount at the decision and the command's audit event id. Called only by
    /// <c>Claim.ApprovePayment</c> after its guards.
    /// </summary>
    /// <param name="manager">The approving Claims Manager.</param>
    /// <param name="threshold">The threshold in force now, kept on the state change (AC-66.12).</param>
    /// <param name="auditEventId">The id allocated for the command's audit event (LLD-2.2).</param>
    /// <param name="ctx">The command context (the request's instant).</param>
    /// <returns>True when authorised, or <c>PAYMENT_NOT_AWAITING_APPROVAL</c>.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal Result<bool> Authorise(Actor manager, Money threshold, Guid auditEventId, CommandContext ctx)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(threshold);
        ArgumentNullException.ThrowIfNull(ctx);

        if (!IsAwaitingApproval())
        {
            return Result<bool>.Failure(DomainErrors.PaymentNotAwaitingApproval());
        }

        return MoveTo(PaymentStatus.Authorised, manager, null, null, auditEventId, ctx, threshold, Net);
    }

    /// <summary>
    /// Stretch 2: rejects a payment awaiting approval (LLD-3.2 P6; INV-44): <see cref="PaymentStatus.Requested"/> →
    /// <see cref="PaymentStatus.Rejected"/> (final), and appends one state change carrying the reason, the approver's
    /// decision figures and the command's audit event id. Its amount and excess are freed by derivation. Called only by
    /// <c>Claim.RejectPayment</c> after its guards.
    /// </summary>
    /// <param name="manager">The rejecting Claims Manager.</param>
    /// <param name="reason">The validated reason (10–1000 characters).</param>
    /// <param name="threshold">The threshold in force now, kept on the state change.</param>
    /// <param name="auditEventId">The id allocated for the command's audit event (LLD-2.2).</param>
    /// <param name="ctx">The command context (the request's instant).</param>
    /// <returns>True when rejected, or <c>PAYMENT_NOT_AWAITING_APPROVAL</c>.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal Result<bool> Reject(Actor manager, ReasonText reason, Money threshold, Guid auditEventId, CommandContext ctx)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(reason);
        ArgumentNullException.ThrowIfNull(threshold);
        ArgumentNullException.ThrowIfNull(ctx);

        if (!IsAwaitingApproval())
        {
            return Result<bool>.Failure(DomainErrors.PaymentNotAwaitingApproval());
        }

        return MoveTo(PaymentStatus.Rejected, manager, reason.Value, null, auditEventId, ctx, threshold, Net);
    }

    /// <summary>Sets the new status and appends its one state change row (LD-08).</summary>
    private Result<bool> MoveTo(
        PaymentStatus to,
        Actor actor,
        string? reason,
        string? reference,
        Guid auditEventId,
        CommandContext ctx,
        Money? thresholdInForce = null,
        Money? amountAtDecision = null)
    {
        var from = Status;
        Status = to;
        history.Add(PaymentStateChange.Create(from, to, actor.UserId, reason, reference, auditEventId, ctx, thresholdInForce, amountAtDecision));
        return Result<bool>.Success(true);
    }
}
