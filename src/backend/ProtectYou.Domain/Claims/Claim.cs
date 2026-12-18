using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.Policy;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// The claim aggregate root (LLD-2.2). Identifiers are Guid version 7 (LD-04); <see cref="Version"/> is the
/// optimistic concurrency token. Persistence shape (T1.02, LD-15); behaviour is added in G2.
/// </summary>
public sealed class Claim
{
    /// <summary>The wire field a refused reason names (<c>reason</c>, E-G1).</summary>
    private const string ReasonField = "reason";

    private readonly List<ReserveMovement> reserveMovements = [];
    private readonly List<Payment> payments = [];

    /// <summary>For EF Core materialization only (LD-15).</summary>
    private Claim()
    {
    }

    /// <summary>Identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>Claim number (unique).</summary>
    public ClaimNumber Number { get; private set; } = null!;

    /// <summary>The policy the claim is made under.</summary>
    public Guid PolicyId { get; private set; }

    /// <summary>Market of the claim.</summary>
    public MarketCode Market { get; private set; } = null!;

    /// <summary>Line of business.</summary>
    public LineOfBusiness Line { get; private set; }

    /// <summary>Currency of every amount on the claim.</summary>
    public Currency Currency { get; private set; } = null!;

    /// <summary>Claim status.</summary>
    public ClaimStatus Status { get; private set; }

    /// <summary>How the claim was closed; present only when closed.</summary>
    public ClosureDetails? Closure { get; private set; }

    /// <summary>The assigned adjuster; null only while lodged.</summary>
    public Guid? AssigneeId { get; private set; }

    /// <summary>Follow-up date, if set.</summary>
    public DateOnly? FollowUpDate { get; private set; }

    /// <summary>Number of times the claim was reopened.</summary>
    public int ReopenCount { get; private set; }

    /// <summary>When the claim was reported.</summary>
    public DateTimeOffset ReportedAt { get; private set; }

    /// <summary>The loss event.</summary>
    public LossEvent Loss { get; private set; } = null!;

    /// <summary>The claimant.</summary>
    public Claimant Claimant { get; private set; } = null!;

    /// <summary>Optimistic concurrency token.</summary>
    public int Version { get; private set; }

    /// <summary>Reserve movements, append-only.</summary>
    public IReadOnlyList<ReserveMovement> ReserveMovements => reserveMovements;

    /// <summary>Payments, never deleted.</summary>
    public IReadOnlyList<Payment> Payments => payments;

    /// <summary>
    /// Picks up an unassigned <c>Lodged</c> claim (LLD-3.1 T1, INV-06, INV-02; FR-24, AC-16.1…16.4): the claim becomes
    /// <c>InAssessment</c> with the actor as assignee. Open to any adjuster (LLD-2.5 step 3 does not apply). Guards in
    /// LLD-2.5 order: role (<c>ROLE_NOT_PERMITTED</c>) → closed (<c>CLAIM_CLOSED</c>, A2-T2.04) → status <c>Lodged</c>
    /// and unassigned (<c>INVALID_TRANSITION</c>).
    /// </summary>
    /// <param name="actor">The signed-in staff member.</param>
    /// <param name="ctx">The command context.</param>
    /// <returns>A <see cref="ClaimPickedUp"/> event, or the refusal (nothing changed).</returns>
    public Result<ClaimDomainEvent> PickUp(Actor actor, CommandContext ctx)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(ctx);

        var refusal = EnsureAdjuster(actor)
            ?? EnsureOpen()
            ?? (ClaimLifecycle.IsAllowed(Status, ClaimAction.PickUp) && AssigneeId is null ? null : InvalidTransition(actor));
        if (refusal is not null)
        {
            return Result<ClaimDomainEvent>.Failure(refusal);
        }

        var before = Status;
        Status = ClaimStatus.InAssessment;
        AssigneeId = actor.UserId;
        Touch();

        var auditEventId = Guid.CreateVersion7(ctx.Now);
        var summary = new AuditSummaryBuilder(ctx.Defaults.Currencies)
            .Status(before, Status)
            .Assignee(null, actor.UserId)
            .Build();
        return Result<ClaimDomainEvent>.Success(new ClaimPickedUp(before, Status, summary, LinkToSelf()) { AuditEventId = auditEventId });
    }

    /// <summary>
    /// Asks for information (LLD-3.1 T2, INV-07; FR-25, AC-17.1…17.3): <c>InAssessment</c> →
    /// <c>AwaitingInformation</c> with the follow-up date set. Guards in LLD-2.5 order: role → closed → assignee →
    /// status → reason of the configured length (<c>REASON_LENGTH_INVALID</c>, field <c>reason</c>) → follow-up date
    /// of business today or later (<c>FOLLOW_UP_DATE_IN_PAST</c>).
    /// </summary>
    /// <param name="actor">The signed-in staff member.</param>
    /// <param name="reason">The reason entered; null counts as missing.</param>
    /// <param name="followUp">The follow-up date.</param>
    /// <param name="ctx">The command context.</param>
    /// <returns>An <see cref="InformationRequested"/> event, or the refusal (nothing changed).</returns>
    public Result<ClaimDomainEvent> AskForInformation(Actor actor, string? reason, DateOnly followUp, CommandContext ctx)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(ctx);

        var refusal = EnsureAdjuster(actor)
            ?? EnsureOpen()
            ?? EnsureAssignee(actor, ctx)
            ?? EnsureStatusAllows(ClaimAction.AskForInformation, actor);
        if (refusal is not null)
        {
            return Result<ClaimDomainEvent>.Failure(refusal);
        }

        var reasonText = ReasonText.Create(reason, ctx.Defaults.Reason, ReasonField);
        if (!reasonText.IsSuccess)
        {
            return Result<ClaimDomainEvent>.Failure(reasonText.Error);
        }

        if (followUp < ctx.Today)
        {
            return Result<ClaimDomainEvent>.Failure(DomainErrors.FollowUpDateInPast());
        }

        var before = Status;
        var followUpBefore = FollowUpDate;
        Status = ClaimStatus.AwaitingInformation;
        FollowUpDate = followUp;
        Touch();

        var auditEventId = Guid.CreateVersion7(ctx.Now);
        var summary = new AuditSummaryBuilder(ctx.Defaults.Currencies)
            .Status(before, Status)
            .Date(AuditFields.FollowUpDate, followUpBefore, followUp)
            .Build();
        return Result<ClaimDomainEvent>.Success(
            new InformationRequested(before, Status, reasonText.Value.Value, summary, LinkToSelf()) { AuditEventId = auditEventId });
    }

    /// <summary>
    /// Records that the requested information arrived (LLD-3.1 T3, INV-08; FR-26, AC-17.4): <c>AwaitingInformation</c>
    /// → <c>InAssessment</c>; no condition, the follow-up date is kept. Guards in LLD-2.5 order: role → closed →
    /// assignee → status.
    /// </summary>
    /// <param name="actor">The signed-in staff member.</param>
    /// <param name="ctx">The command context.</param>
    /// <returns>An <see cref="InformationReceived"/> event, or the refusal (nothing changed).</returns>
    public Result<ClaimDomainEvent> RecordInformationReceived(Actor actor, CommandContext ctx)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(ctx);

        var refusal = EnsureAdjuster(actor)
            ?? EnsureOpen()
            ?? EnsureAssignee(actor, ctx)
            ?? EnsureStatusAllows(ClaimAction.RecordInformationReceived, actor);
        if (refusal is not null)
        {
            return Result<ClaimDomainEvent>.Failure(refusal);
        }

        var before = Status;
        Status = ClaimStatus.InAssessment;
        Touch();

        var auditEventId = Guid.CreateVersion7(ctx.Now);
        var summary = new AuditSummaryBuilder(ctx.Defaults.Currencies)
            .Status(before, Status)
            .Build();
        return Result<ClaimDomainEvent>.Success(new InformationReceived(before, Status, summary, LinkToSelf()) { AuditEventId = auditEventId });
    }

    /// <summary>
    /// Sets the follow-up date (INV-20; FR-38, §4.13): only in <c>InAssessment</c>, <c>AwaitingInformation</c> and
    /// <c>Approved</c>, business today or later, no reason; the status does not change. Guards in LLD-2.5 order: role →
    /// closed → assignee → status (<c>INVALID_TRANSITION</c>) → date (<c>FOLLOW_UP_DATE_IN_PAST</c>).
    /// </summary>
    /// <param name="actor">The signed-in staff member.</param>
    /// <param name="date">The new follow-up date.</param>
    /// <param name="ctx">The command context.</param>
    /// <returns>A <see cref="FollowUpDateSet"/> event, or the refusal (nothing changed).</returns>
    public Result<ClaimDomainEvent> SetFollowUpDate(Actor actor, DateOnly date, CommandContext ctx)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(ctx);

        var refusal = EnsureAdjuster(actor)
            ?? EnsureOpen()
            ?? EnsureAssignee(actor, ctx)
            ?? EnsureStatusAllows(ClaimAction.SetFollowUpDate, actor);
        if (refusal is not null)
        {
            return Result<ClaimDomainEvent>.Failure(refusal);
        }

        if (date < ctx.Today)
        {
            return Result<ClaimDomainEvent>.Failure(DomainErrors.FollowUpDateInPast());
        }

        var before = FollowUpDate;
        FollowUpDate = date;
        Touch();

        var auditEventId = Guid.CreateVersion7(ctx.Now);
        var summary = new AuditSummaryBuilder(ctx.Defaults.Currencies)
            .Date(AuditFields.FollowUpDate, before, date)
            .Build();
        return Result<ClaimDomainEvent>.Success(new FollowUpDateSet(summary, LinkToSelf()) { AuditEventId = auditEventId });
    }

    /// <summary>
    /// Approves the claim (LLD-3.1 T4, INV-09, INV-10; SQ-02; FR-27, AC-18.1…18.6): <c>InAssessment</c> →
    /// <c>Approved</c>. Guards in LLD-2.5 order: role → closed → assignee → status → while the coverage alert is active
    /// (<see cref="CoveragePolicy.IsAlertActive"/>), an override reason (<c>COVERAGE_OVERRIDE_REQUIRED</c> when
    /// missing, <c>REASON_LENGTH_INVALID</c> with field <c>coverageOverrideReason</c> when outside the configured
    /// length) → Indemnity outstanding above zero, except (H50) on a reopened claim whose net Confirmed Indemnity paid
    /// is above zero (<c>INDEMNITY_OUTSTANDING_REQUIRED</c>). Without an alert no reason is taken: any text given is
    /// ignored and not recorded.
    /// </summary>
    /// <param name="actor">The signed-in staff member.</param>
    /// <param name="terms">The claim's policy terms (cover dates and the policy excess).</param>
    /// <param name="overrideReason">The coverage override reason entered; null or white space counts as missing.</param>
    /// <param name="ctx">The command context.</param>
    /// <returns>A <see cref="ClaimApproved"/> event carrying <see cref="ApprovedLetterFacts"/>, or the refusal (nothing
    /// changed).</returns>
    public Result<ClaimDomainEvent> Approve(Actor actor, PolicyTerms terms, string? overrideReason, CommandContext ctx)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(terms);
        ArgumentNullException.ThrowIfNull(ctx);

        var refusal = EnsureAdjuster(actor)
            ?? EnsureOpen()
            ?? EnsureAssignee(actor, ctx)
            ?? EnsureStatusAllows(ClaimAction.Approve, actor);
        if (refusal is not null)
        {
            return Result<ClaimDomainEvent>.Failure(refusal);
        }

        // INV-10, DOM-22: the override reason is asked for, checked and recorded only while the alert is active.
        // The refused field is the E26 wire field of ApproveRequest (E-G1).
        const string CoverageOverrideReasonField = "coverageOverrideReason";
        var coverageAlert = CoveragePolicy.IsAlertActive(terms, Loss.DateOfLoss);
        string? recordedReason = null;
        if (coverageAlert)
        {
            if (string.IsNullOrWhiteSpace(overrideReason))
            {
                return Result<ClaimDomainEvent>.Failure(DomainErrors.CoverageOverrideRequired());
            }

            var reasonText = ReasonText.Create(overrideReason, ctx.Defaults.Reason, CoverageOverrideReasonField);
            if (!reasonText.IsSuccess)
            {
                return Result<ClaimDomainEvent>.Failure(reasonText.Error);
            }

            recordedReason = reasonText.Value.Value;
        }

        // INV-09 with the H50 exception: a reopened claim with net Confirmed Indemnity paid needs nothing outstanding.
        var indemnity = Financials(terms).Indemnity;
        var reapprovalAfterPayment = ReopenCount > 0 && indemnity.Paid.IsPositive();
        if (!indemnity.Outstanding.IsPositive() && !reapprovalAfterPayment)
        {
            return Result<ClaimDomainEvent>.Failure(DomainErrors.IndemnityOutstandingRequired());
        }

        var before = Status;
        Status = ClaimStatus.Approved;
        Touch();

        var auditEventId = Guid.CreateVersion7(ctx.Now);
        var summary = new AuditSummaryBuilder(ctx.Defaults.Currencies)
            .Status(before, Status)
            .Code(AuditFields.CoverageAlert, coverageAlert)
            .Build();
        var letter = new ApprovedLetterFacts(Number, Market, Claimant.Id, Claimant.Name, terms.Excess);
        return Result<ClaimDomainEvent>.Success(
            new ClaimApproved(before, Status, recordedReason, summary, LinkToSelf(), letter) { AuditEventId = auditEventId });
    }

    /// <summary>
    /// Moves an approved claim back to assessment (LLD-3.1 T5, INV-11; FR-28, AC-19.1…19.3, EC-47): <c>Approved</c> →
    /// <c>InAssessment</c>; no letter (S23). Guards in LLD-2.5 order: role → closed → assignee → status → reason of the
    /// configured length (<c>REASON_LENGTH_INVALID</c>, field <c>reason</c>) → no Indemnity payment waiting
    /// (<c>PAYMENT_PENDING</c>; a waiting Expense payment does not block, DOM-73).
    /// </summary>
    /// <param name="actor">The signed-in staff member.</param>
    /// <param name="reason">The reason entered; null counts as missing.</param>
    /// <param name="ctx">The command context.</param>
    /// <returns>A <see cref="MovedBackToAssessment"/> event, or the refusal (nothing changed).</returns>
    public Result<ClaimDomainEvent> BackToAssessment(Actor actor, string? reason, CommandContext ctx)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(ctx);

        var refusal = EnsureAdjuster(actor)
            ?? EnsureOpen()
            ?? EnsureAssignee(actor, ctx)
            ?? EnsureStatusAllows(ClaimAction.BackToAssessment, actor);
        if (refusal is not null)
        {
            return Result<ClaimDomainEvent>.Failure(refusal);
        }

        var reasonText = ReasonText.Create(reason, ctx.Defaults.Reason, ReasonField);
        if (!reasonText.IsSuccess)
        {
            return Result<ClaimDomainEvent>.Failure(reasonText.Error);
        }

        // INV-11: waiting as Payment.IsWaiting() defines it (Requested, awaiting approval included, or Authorised).
        if (payments.Exists(p => p.CostType == CostType.Indemnity && p.IsWaiting()))
        {
            return Result<ClaimDomainEvent>.Failure(DomainErrors.PaymentPending());
        }

        var before = Status;
        Status = ClaimStatus.InAssessment;
        Touch();

        var auditEventId = Guid.CreateVersion7(ctx.Now);
        var summary = new AuditSummaryBuilder(ctx.Defaults.Currencies)
            .Status(before, Status)
            .Build();
        return Result<ClaimDomainEvent>.Success(
            new MovedBackToAssessment(before, Status, reasonText.Value.Value, summary, LinkToSelf()) { AuditEventId = auditEventId });
    }

    /// <summary>
    /// Previews a new reserve total for one cost type (E21, D-09; LD-06, LD-19; FR-50, FR-52): the same evaluation as
    /// <see cref="SetReserve"/> with the same guards, so a refusal here is the refusal the command would give. Nothing
    /// changes and no version is bumped.
    /// </summary>
    /// <param name="actor">The signed-in staff member.</param>
    /// <param name="type">The cost type.</param>
    /// <param name="newTotal">The new reserve total as entered.</param>
    /// <param name="ctx">The command context.</param>
    /// <returns>The movement that would be recorded and the floor, or the refusal.</returns>
    public Result<ReservePreview> PreviewReserve(Actor actor, CostType type, string newTotal, CommandContext ctx)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(ctx);
        return EvaluateReserve(actor, type, newTotal, ctx);
    }

    /// <summary>
    /// Sets the reserve of one cost type from a new total (INV-21…INV-23; FR-49…FR-52, AC-32.x). Guards in LLD-2.5
    /// order: role → closed → assignee → status (<c>INVALID_TRANSITION</c> outside <c>InAssessment</c>,
    /// <c>AwaitingInformation</c> and <c>Approved</c>) → reason of the configured length (<c>REASON_LENGTH_INVALID</c>,
    /// field <c>reason</c>) → amount (<c>AMOUNT_INVALID</c>, negatives included) → floor (<c>RESERVE_BELOW_FLOOR</c>
    /// with <c>floor</c>). Then it records exactly the movement <see cref="EvaluateReserve"/> gives (LD-19): the
    /// first movement of a cost type is <c>Initial</c>, later ones <c>Adjustment</c>. The current total again is a
    /// success that records nothing: no movement, no event, no version change (INV-21, SME-06).
    /// </summary>
    /// <param name="actor">The signed-in staff member.</param>
    /// <param name="type">The cost type.</param>
    /// <param name="newTotal">The new reserve total as entered.</param>
    /// <param name="reason">The reason entered; null counts as missing.</param>
    /// <param name="ctx">The command context.</param>
    /// <returns>A <see cref="ReserveSet"/> event; null when the total is unchanged; or the refusal (nothing
    /// changed).</returns>
    public Result<ClaimDomainEvent?> SetReserve(Actor actor, CostType type, string newTotal, string? reason, CommandContext ctx)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(ctx);

        var refusal = EnsureMayChangeReserve(actor, ctx);
        if (refusal is not null)
        {
            return Result<ClaimDomainEvent?>.Failure(refusal);
        }

        var reasonText = ReasonText.Create(reason, ctx.Defaults.Reason, ReasonField);
        if (!reasonText.IsSuccess)
        {
            return Result<ClaimDomainEvent?>.Failure(reasonText.Error);
        }

        var evaluation = EvaluateReserve(actor, type, newTotal, ctx);
        if (!evaluation.IsSuccess)
        {
            return Result<ClaimDomainEvent?>.Failure(evaluation.Error);
        }

        var preview = evaluation.Value;
        if (preview.Kind is not { } kind || preview.Delta is not { } delta)
        {
            return Result<ClaimDomainEvent?>.Success(null);
        }

        var before = kind == ReserveMovementKind.Initial ? null : preview.NewTotal.Subtract(delta);
        // LLD-2.2 "Audit event id of a claim command": allocated here, carried by the movement and the event.
        var auditEventId = Guid.CreateVersion7(ctx.Now);
        var movement = ReserveMovement.Create(type, kind, delta, preview.NewTotal, reasonText.Value.Value, actor.UserId, auditEventId, ctx);
        reserveMovements.Add(movement);
        Touch();

        var summary = new AuditSummaryBuilder(ctx.Defaults.Currencies)
            .Code(AuditFields.CostType, type)
            .Code(AuditFields.ReserveMovementKind, kind)
            .Money(AuditFields.Total, before, preview.NewTotal)
            .Money(AuditFields.Delta, null, delta)
            .Build();
        return Result<ClaimDomainEvent?>.Success(
            new ReserveSet(reasonText.Value.Value, summary, new LinkedEntity(LinkedEntityType.ReserveMovement, movement.Id))
            {
                AuditEventId = auditEventId,
            });
    }

    /// <summary>
    /// The one reserve evaluation shared by <see cref="PreviewReserve"/> and <see cref="SetReserve"/> (LD-19, SQ-03):
    /// guards role → closed → assignee → status; <c>Money.Parse</c> with the currency's minor units
    /// (<c>AMOUNT_INVALID</c>; a sign is malformed, AC-32.9); the current total again → no change (only when the cost
    /// type already has a movement, INV-21); below the cost type's floor (paid + waiting of that cost type only,
    /// FR-54) → <c>RESERVE_BELOW_FLOOR</c>.
    /// </summary>
    private Result<ReservePreview> EvaluateReserve(Actor actor, CostType type, string newTotal, CommandContext ctx)
    {
        var refusal = EnsureMayChangeReserve(actor, ctx);
        if (refusal is not null)
        {
            return Result<ReservePreview>.Failure(refusal);
        }

        var parsed = Money.Parse(newTotal, Currency, ctx.Defaults.Currencies.MinorUnits(Currency));
        if (!parsed.IsSuccess)
        {
            return Result<ReservePreview>.Failure(parsed.Error);
        }

        var total = parsed.Value;
        var balance = Balance(type);
        var hasMovement = reserveMovements.Exists(m => m.CostType == type);
        if (hasMovement && total.CompareTo(balance.Reserve) == 0)
        {
            return Result<ReservePreview>.Success(new ReservePreview(null, null, balance.Reserve, balance.Floor));
        }

        if (total.CompareTo(balance.Floor) < 0)
        {
            return Result<ReservePreview>.Failure(DomainErrors.ReserveBelowFloor(balance.Floor));
        }

        var kind = hasMovement ? ReserveMovementKind.Adjustment : ReserveMovementKind.Initial;
        return Result<ReservePreview>.Success(new ReservePreview(kind, total.Subtract(balance.Reserve), total, balance.Floor));
    }

    /// <summary>LLD-2.5 steps 1–4 for a reserve change: role → closed → assignee → status (INV-22).</summary>
    private DomainError? EnsureMayChangeReserve(Actor actor, CommandContext ctx) =>
        EnsureAdjuster(actor)
            ?? EnsureOpen()
            ?? EnsureAssignee(actor, ctx)
            ?? EnsureStatusAllows(ClaimAction.SetReserve, actor);

    /// <summary>
    /// Previews a payment request (LLD-3.2 P1, LD-19; FR-57, FR-58, AC-34.1): runs <see cref="EvaluatePayment"/>, the
    /// same evaluation and guards as <see cref="RequestPayment"/>, and returns its figures; nothing is changed.
    /// </summary>
    /// <param name="actor">The signed-in staff member.</param>
    /// <param name="instruction">What is asked to pay.</param>
    /// <param name="payee">The payee as loaded by Application, or null when its id is unknown in reference data (P-3;
    /// refused at the payee step with <c>PAYEE_NOT_ALLOWED</c>).</param>
    /// <param name="terms">The claim's policy terms (for the policy excess).</param>
    /// <param name="ctx">The command context.</param>
    /// <returns>The figures the request would record, or the refusal.</returns>
    public Result<PaymentPreview> PreviewPayment(
        Actor actor,
        PaymentInstruction instruction,
        PayeeInfo? payee,
        PolicyTerms terms,
        CommandContext ctx) =>
        EvaluatePayment(actor, instruction, payee, terms, ctx);

    /// <summary>
    /// Requests a payment (LLD-3.2 P1, INV-26…INV-30, LD-02, LD-19; FR-56…FR-62, FR-65): runs
    /// <see cref="EvaluatePayment"/> and records its figures unchanged as a <c>Requested</c> payment numbered
    /// count + 1, linked to the failed payment it retries (if any), with its first state change row (null →
    /// <c>Requested</c>) carrying the command's audit event id. The claim status does not change.
    /// </summary>
    /// <param name="actor">The signed-in staff member.</param>
    /// <param name="instruction">What is asked to pay.</param>
    /// <param name="payee">The payee as loaded by Application, or null when its id is unknown in reference data (P-3;
    /// refused at the payee step with <c>PAYEE_NOT_ALLOWED</c>).</param>
    /// <param name="terms">The claim's policy terms (for the policy excess).</param>
    /// <param name="ctx">The command context.</param>
    /// <returns>A <see cref="PaymentRequested"/> event, or the refusal (nothing changed).</returns>
    public Result<ClaimDomainEvent> RequestPayment(
        Actor actor,
        PaymentInstruction instruction,
        PayeeInfo? payee,
        PolicyTerms terms,
        CommandContext ctx)
    {
        var evaluation = EvaluatePayment(actor, instruction, payee, terms, ctx);
        if (!evaluation.IsSuccess)
        {
            return Result<ClaimDomainEvent>.Failure(evaluation.Error);
        }

        var retryOf = instruction.RetryOfPaymentNumber is { } retryNumber ? FindRetryTarget(retryNumber) : null;

        // LLD-2.2 "Audit event id of a claim command": allocated here, carried by the state change row.
        var auditEventId = Guid.CreateVersion7(ctx.Now);
        var payment = Payment.Request(
            payments.Count + 1,
            instruction,
            evaluation.Value,
            retryOf?.Id,
            actor.UserId,
            auditEventId,
            ctx);
        payments.Add(payment);
        Touch();

        var summary = new AuditSummaryBuilder(ctx.Defaults.Currencies)
            .Code(AuditFields.PaymentNumber, payment.Number)
            .Code(AuditFields.CostType, payment.CostType)
            .Code(AuditFields.PayeeType, payment.PayeeType)
            .Money(AuditFields.Gross, null, payment.Gross)
            .Money(AuditFields.Excess, null, payment.ExcessApplied)
            .Money(AuditFields.Net, null, payment.Net);
        if (retryOf is not null)
        {
            summary.Code(AuditFields.RetryOfNumber, retryOf.Number);
        }

        // S2 (LLD-2.10): the two approval facts are written only for a payment that waits for approval.
        if (payment.ApprovalTrigger is { } trigger)
        {
            summary.Code(AuditFields.RequiresApproval, true).Code(AuditFields.Trigger, trigger);
        }

        return Result<ClaimDomainEvent>.Success(
            new PaymentRequested(summary.Build(), new LinkedEntity(LinkedEntityType.Payment, payment.Id))
            {
                AuditEventId = auditEventId,
            });
    }

    /// <summary>
    /// The one evaluation behind <see cref="PreviewPayment"/> and <see cref="RequestPayment"/> (LD-19; LLD-3.2 P1).
    /// Guards in LLD-2.5 order, stopping at the first refusal: role → closed → assignee → status per cost type
    /// (Indemnity only in <c>Approved</c>: <c>INDEMNITY_BEFORE_APPROVAL</c>; Expense per the lifecycle:
    /// <c>INVALID_TRANSITION</c>) → payee (<c>PAYEE_NOT_ALLOWED</c>) → retry target (<c>RETRY_TARGET_INVALID</c>) →
    /// signed-negative gross (<c>PAYMENT_AMOUNT_NOT_POSITIVE</c>) → other malformed gross (<c>AMOUNT_INVALID</c>) → zero
    /// gross (<c>PAYMENT_AMOUNT_NOT_POSITIVE</c>) → Indemnity gross within the remaining excess
    /// (<c>PAYMENT_WITHIN_EXCESS</c>) → net above available to pay (<c>PAYMENT_EXCEEDS_OUTSTANDING</c>).
    /// </summary>
    /// <exception cref="ArgumentException">The payee does not match the instruction, or an Indemnity instruction
    /// carries an Expense label (programming errors: Application loads the payee named by the request, and the Api
    /// accepts a label only for Expense, <c>ck_pay_label</c>).</exception>
    private Result<PaymentPreview> EvaluatePayment(
        Actor actor,
        PaymentInstruction instruction,
        PayeeInfo? payee,
        PolicyTerms terms,
        CommandContext ctx)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(instruction);
        ArgumentNullException.ThrowIfNull(terms);
        ArgumentNullException.ThrowIfNull(ctx);

        var refusal = EnsureAdjuster(actor)
            ?? EnsureOpen()
            ?? EnsureAssignee(actor, ctx)
            ?? EnsurePaymentStatus(instruction.CostType, actor);
        if (refusal is not null)
        {
            return Result<PaymentPreview>.Failure(refusal);
        }

        EnsureInstructionMatches(instruction, payee);

        refusal = PayeeRules.Check(instruction.CostType, payee, Market, Claimant.Id)
            ?? EnsureRetryTarget(instruction.RetryOfPaymentNumber);
        if (refusal is not null)
        {
            return Result<PaymentPreview>.Failure(refusal);
        }

        // INV-28, AC-36.3: a well-formed negative amount says "more than zero", not "invalid amount".
        if (IsSignedNegativeDecimal(instruction.GrossAmount))
        {
            return Result<PaymentPreview>.Failure(DomainErrors.PaymentAmountNotPositive());
        }

        var parsed = Money.Parse(instruction.GrossAmount, Currency, ctx.Defaults.Currencies.MinorUnits(Currency));
        if (!parsed.IsSuccess)
        {
            return Result<PaymentPreview>.Failure(parsed.Error);
        }

        var gross = parsed.Value;
        if (!gross.IsPositive())
        {
            return Result<PaymentPreview>.Failure(DomainErrors.PaymentAmountNotPositive());
        }

        var financials = Financials(terms);
        var remainingExcess = financials.RemainingExcess;
        if (instruction.CostType == CostType.Indemnity && gross.CompareTo(remainingExcess) <= 0)
        {
            return Result<PaymentPreview>.Failure(DomainErrors.PaymentWithinExcess());
        }

        var split = ExcessCalculator.Split(instruction.CostType, gross, remainingExcess);
        var available = (instruction.CostType == CostType.Indemnity ? financials.Indemnity : financials.Expense).AvailableToPay;
        if (split.Net.CompareTo(available) > 0)
        {
            return Result<PaymentPreview>.Failure(
                DomainErrors.PaymentExceedsOutstanding(gross, split.ExcessApplied, split.Net, available));
        }

        // S2, INV-43: whether the payment must wait for the Claims Manager (the last step of P1; no refusal).
        var approval = PaymentApprovalPolicy.Evaluate(this, split.Net, ctx.Defaults);

        return Result<PaymentPreview>.Success(new PaymentPreview(
            gross,
            split.ExcessApplied,
            split.Net,
            remainingExcess.Subtract(split.ExcessApplied),
            available.Subtract(split.Net),
            approval.Required,
            approval.Threshold,
            approval.Trigger));
    }

    /// <summary>
    /// LLD-2.5 step 4 for a payment request (INV-26; AC-35.2): Indemnity only where the lifecycle allows
    /// <c>RequestIndemnityPayment</c> (<c>Approved</c>), otherwise <c>INDEMNITY_BEFORE_APPROVAL</c>; Expense where it
    /// allows <c>RequestExpensePayment</c>, otherwise <c>INVALID_TRANSITION</c>.
    /// </summary>
    private DomainError? EnsurePaymentStatus(CostType type, Actor actor) => type switch
    {
        CostType.Indemnity => ClaimLifecycle.IsAllowed(Status, ClaimAction.RequestIndemnityPayment)
            ? null
            : DomainErrors.IndemnityBeforeApproval(),
        CostType.Expense => EnsureStatusAllows(ClaimAction.RequestExpensePayment, actor),
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown cost type."),
    };

    /// <summary>
    /// The loaded payee, when found, is the one the instruction names, and only Expense carries a label. A null payee
    /// (unknown id, P-3) is refused by <see cref="PayeeRules.Check"/>, not here.
    /// </summary>
    private static void EnsureInstructionMatches(PaymentInstruction instruction, PayeeInfo? payee)
    {
        if (payee is not null && (payee.Type != instruction.PayeeType || payee.Id != instruction.PayeeId))
        {
            throw new ArgumentException("The payee must be the one the payment instruction names.", nameof(payee));
        }

        if (instruction.ExpenseLabel is not null && instruction.CostType != CostType.Expense)
        {
            throw new ArgumentException("Only an Expense payment carries an Expense label.", nameof(instruction));
        }
    }

    /// <summary>INV-30 (AC-39.4, SME-02): a retry names a <c>Failed</c> payment of this claim with no retry yet.</summary>
    private DomainError? EnsureRetryTarget(int? retryOfPaymentNumber) =>
        retryOfPaymentNumber is { } number && FindRetryTarget(number) is null
            ? DomainErrors.RetryTargetInvalid()
            : null;

    /// <summary>The <c>Failed</c> payment numbered <paramref name="number"/> that has no linked retry, or null.</summary>
    private Payment? FindRetryTarget(int number) =>
        payments.Find(p => p.Number == number
            && p.Status == PaymentStatus.Failed
            && !payments.Exists(r => r.RetryOfPaymentId == p.Id));

    /// <summary>
    /// Whether <paramref name="raw"/> is a well-formed signed negative decimal, <c>^-[0-9]+(\.[0-9]+)?$</c> (LLD-2.1
    /// note, AC-36.3, EC-48), whatever its digit count or scale.
    /// </summary>
    private static bool IsSignedNegativeDecimal(string? raw)
    {
        if (raw is null || raw.Length < 2 || raw[0] != '-')
        {
            return false;
        }

        var body = raw.AsSpan(1);
        var point = body.IndexOf('.');
        var integer = point < 0 ? body : body[..point];
        if (integer.IsEmpty || integer.IndexOfAnyExceptInRange('0', '9') >= 0)
        {
            return false;
        }

        if (point < 0)
        {
            return true;
        }

        var fraction = body[(point + 1)..];
        return !fraction.IsEmpty && fraction.IndexOfAnyExceptInRange('0', '9') < 0;
    }

    /// <summary>
    /// Sends a payment (LLD-3.2 P2; INV-29, INV-31, INV-32, INV-34, LD-09; LLD-2.2 "Payment commands"; FR-64, FR-70):
    /// a waiting payment becomes <c>Confirmed</c> with <paramref name="simReference"/>. Guards in order: role → closed
    /// → assignee → payment lookup (<c>PAYMENT_NOT_FOUND</c>) → payment state (<c>PAYMENT_INVALID_TRANSITION</c>; an
    /// already <c>Confirmed</c> payment is a success that records nothing: no event, no version change) → net within
    /// available to pay excluding the payment's own commitment (<c>PAYMENT_EXCEEDS_OUTSTANDING</c>). The event carries
    /// the payment advice facts for a claimant (name from the claim) or a repairer (<paramref name="repairerName"/>);
    /// a vendor gets none.
    /// </summary>
    /// <param name="actor">The signed-in staff member.</param>
    /// <param name="paymentNumber">The per-claim payment number.</param>
    /// <param name="simReference">The simulated bank reference from <c>IPaymentReferenceGenerator</c>.</param>
    /// <param name="repairerName">The repairer's current name when the payee is a repairer; otherwise null.</param>
    /// <param name="terms">The claim's policy terms (for the derived figures).</param>
    /// <param name="ctx">The command context.</param>
    /// <returns>A <see cref="PaymentSent"/> event; null when the payment is already <c>Confirmed</c>; or the refusal
    /// (nothing changed).</returns>
    /// <exception cref="InvalidOperationException"><paramref name="repairerName"/> is missing for a repairer payee or
    /// given for another payee (a programming error in the use case).</exception>
    public Result<ClaimDomainEvent?> SendPayment(
        Actor actor,
        int paymentNumber,
        string simReference,
        string? repairerName,
        PolicyTerms terms,
        CommandContext ctx)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentException.ThrowIfNullOrWhiteSpace(simReference);
        ArgumentNullException.ThrowIfNull(terms);
        ArgumentNullException.ThrowIfNull(ctx);

        var lookup = FindPaymentForStep(actor, paymentNumber, ctx);
        if (!lookup.IsSuccess)
        {
            return Result<ClaimDomainEvent?>.Failure(lookup.Error);
        }

        var payment = lookup.Value;
        if (payment.IsAwaitingApproval())
        {
            return Result<ClaimDomainEvent?>.Failure(DomainErrors.ApprovalRequired());
        }

        var step = payment.CheckStep(PaymentStatus.Confirmed);
        if (!step.IsSuccess)
        {
            return Result<ClaimDomainEvent?>.Failure(step.Error);
        }

        if (!step.Value)
        {
            return Result<ClaimDomainEvent?>.Success(null);
        }

        // INV-29 re-check ([DR] §4.7): the payment's own net is already counted as waiting, so it is added back.
        var financials = Financials(terms);
        var balance = payment.CostType == CostType.Indemnity ? financials.Indemnity : financials.Expense;
        var available = balance.AvailableToPay.Add(payment.Net);
        if (payment.Net.CompareTo(available) > 0)
        {
            return Result<ClaimDomainEvent?>.Failure(
                DomainErrors.PaymentExceedsOutstanding(payment.Gross, payment.ExcessApplied, payment.Net, available));
        }

        var payeeName = PaymentAdviceName(payment, repairerName);

        // LLD-2.2 "Audit event id of a claim command": allocated after the guards, carried by the state change row.
        var auditEventId = Guid.CreateVersion7(ctx.Now);
        EnsureStepTaken(payment.Confirm(actor, simReference, auditEventId, ctx));
        Touch();

        var summary = new AuditSummaryBuilder(ctx.Defaults.Currencies)
            .Code(AuditFields.PaymentNumber, payment.Number)
            .Code(AuditFields.PaymentStatus, payment.Status)
            .Code(AuditFields.Reference, simReference)
            .Money(AuditFields.Net, null, payment.Net)
            .Build();
        var letter = payeeName is null
            ? null
            : new PaymentConfirmedLetterFacts(
                Number,
                Market,
                payment.PayeeType,
                payment.PayeeId,
                payeeName,
                payment.Gross,
                payment.ExcessApplied,
                payment.Net,
                simReference);
        return Result<ClaimDomainEvent?>.Success(
            new PaymentSent(summary, LinkToPayment(payment), letter) { AuditEventId = auditEventId });
    }

    /// <summary>
    /// Records a simulated bank rejection (LLD-3.2 P3; INV-31, INV-34; LLD-2.2 "Payment commands"; FR-65, FR-67): a
    /// waiting payment becomes <c>Failed</c> with the failure reason code <c>SimulatedRejection</c>; its amount and
    /// excess are freed by derivation; no letter. Guards in order: role → closed → assignee → payment lookup
    /// (<c>PAYMENT_NOT_FOUND</c>) → payment state (<c>PAYMENT_INVALID_TRANSITION</c>, a repeat included).
    /// </summary>
    /// <param name="actor">The signed-in staff member.</param>
    /// <param name="paymentNumber">The per-claim payment number.</param>
    /// <param name="ctx">The command context.</param>
    /// <returns>A <see cref="PaymentFailed"/> event, or the refusal (nothing changed).</returns>
    public Result<ClaimDomainEvent> SimulateBankRejection(Actor actor, int paymentNumber, CommandContext ctx)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(ctx);

        var lookup = FindPaymentForStep(actor, paymentNumber, ctx);
        if (!lookup.IsSuccess)
        {
            return Result<ClaimDomainEvent>.Failure(lookup.Error);
        }

        var payment = lookup.Value;
        if (payment.IsAwaitingApproval())
        {
            return Result<ClaimDomainEvent>.Failure(DomainErrors.ApprovalRequired());
        }

        var step = payment.CheckStep(PaymentStatus.Failed);
        if (!step.IsSuccess)
        {
            return Result<ClaimDomainEvent>.Failure(step.Error);
        }

        // LLD-2.2 "Audit event id of a claim command": allocated after the guards, carried by the state change row.
        var auditEventId = Guid.CreateVersion7(ctx.Now);
        EnsureStepTaken(payment.Fail(actor, auditEventId, ctx));
        Touch();

        var summary = new AuditSummaryBuilder(ctx.Defaults.Currencies)
            .Code(AuditFields.PaymentNumber, payment.Number)
            .Code(AuditFields.PaymentStatus, payment.Status)
            .Code(AuditFields.FailureReason, payment.FailureReason!)
            .Build();
        return Result<ClaimDomainEvent>.Success(
            new PaymentFailed(summary, LinkToPayment(payment)) { AuditEventId = auditEventId });
    }

    /// <summary>
    /// Cancels a payment (LLD-3.2 P4; INV-31, INV-32, INV-34, INV-36, LD-09; LLD-2.2 "Payment commands"; FR-66): a
    /// waiting payment becomes <c>Cancelled</c> with the reason; its amount and excess are freed by derivation; no
    /// letter. Guards in order: role → closed → assignee → payment lookup (<c>PAYMENT_NOT_FOUND</c>) → reason of the
    /// configured length (<c>REASON_LENGTH_INVALID</c>, field <c>reason</c>) → payment state
    /// (<c>PAYMENT_INVALID_TRANSITION</c>; an already <c>Cancelled</c> payment is a success that records nothing: no
    /// event, no version change).
    /// </summary>
    /// <param name="actor">The signed-in staff member.</param>
    /// <param name="paymentNumber">The per-claim payment number.</param>
    /// <param name="reason">The reason entered; null counts as missing.</param>
    /// <param name="ctx">The command context.</param>
    /// <returns>A <see cref="PaymentCancelled"/> event; null when the payment is already <c>Cancelled</c>; or the
    /// refusal (nothing changed).</returns>
    public Result<ClaimDomainEvent?> CancelPayment(Actor actor, int paymentNumber, string? reason, CommandContext ctx)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(ctx);

        var lookup = FindPaymentForStep(actor, paymentNumber, ctx);
        if (!lookup.IsSuccess)
        {
            return Result<ClaimDomainEvent?>.Failure(lookup.Error);
        }

        var reasonText = ReasonText.Create(reason, ctx.Defaults.Reason, ReasonField);
        if (!reasonText.IsSuccess)
        {
            return Result<ClaimDomainEvent?>.Failure(reasonText.Error);
        }

        var payment = lookup.Value;
        var step = payment.CheckStep(PaymentStatus.Cancelled);
        if (!step.IsSuccess)
        {
            return Result<ClaimDomainEvent?>.Failure(step.Error);
        }

        if (!step.Value)
        {
            return Result<ClaimDomainEvent?>.Success(null);
        }

        // LLD-2.2 "Audit event id of a claim command": allocated after the guards, carried by the state change row.
        var auditEventId = Guid.CreateVersion7(ctx.Now);
        EnsureStepTaken(payment.Cancel(actor, reasonText.Value, auditEventId, ctx));
        Touch();

        var summary = new AuditSummaryBuilder(ctx.Defaults.Currencies)
            .Code(AuditFields.PaymentNumber, payment.Number)
            .Code(AuditFields.PaymentStatus, payment.Status)
            .Build();
        return Result<ClaimDomainEvent?>.Success(
            new PaymentCancelled(reasonText.Value.Value, summary, LinkToPayment(payment)) { AuditEventId = auditEventId });
    }

    /// <summary>
    /// Stretch 2: approves a payment awaiting approval (LLD-3.2 P5; INV-44; FR-140; AC-66.6): <c>Requested</c> →
    /// <c>Authorised</c>. Guards in order: role Manager (<c>NOT_PERMITTED_TO_APPROVE</c>) → closed → payment lookup
    /// (<c>PAYMENT_NOT_FOUND</c>) → awaiting approval (<c>PAYMENT_NOT_AWAITING_APPROVAL</c>). The state change keeps
    /// the approver, the threshold in force now and the net amount at the decision (AC-66.12).
    /// </summary>
    /// <param name="manager">The signed-in Claims Manager.</param>
    /// <param name="paymentNumber">The per-claim payment number.</param>
    /// <param name="ctx">The command context (its defaults carry the threshold in force).</param>
    /// <returns>A <see cref="PaymentAuthorised"/> event, or the refusal (nothing changed).</returns>
    /// <exception cref="InvalidOperationException">No approval threshold is configured for the claim's currency, which a
    /// payment awaiting approval cannot have been requested without (a configuration defect).</exception>
    public Result<ClaimDomainEvent> ApprovePayment(Actor manager, int paymentNumber, CommandContext ctx)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(ctx);

        var lookup = FindPaymentForDecision(manager, paymentNumber);
        if (!lookup.IsSuccess)
        {
            return Result<ClaimDomainEvent>.Failure(lookup.Error);
        }

        var payment = lookup.Value;
        if (!payment.IsAwaitingApproval())
        {
            return Result<ClaimDomainEvent>.Failure(DomainErrors.PaymentNotAwaitingApproval());
        }

        var threshold = ThresholdInForce(ctx);
        var auditEventId = Guid.CreateVersion7(ctx.Now);
        EnsureStepTaken(payment.Authorise(manager, threshold, auditEventId, ctx));
        Touch();

        var summary = DecisionSummary(payment, manager, threshold, ctx);
        return Result<ClaimDomainEvent>.Success(
            new PaymentAuthorised(summary.Build(), LinkToPayment(payment)) { AuditEventId = auditEventId });
    }

    /// <summary>
    /// Stretch 2: rejects a payment awaiting approval with a reason (LLD-3.2 P6; INV-44; FR-140; AC-66.7): <c>Requested</c>
    /// → <c>Rejected</c> (final); its amount and excess are freed by derivation. Guards in order: role Manager
    /// (<c>NOT_PERMITTED_TO_APPROVE</c>) → closed → payment lookup → reason of the configured length
    /// (<c>REJECT_REASON_REQUIRED</c>, field <c>reason</c>) → awaiting approval (<c>PAYMENT_NOT_AWAITING_APPROVAL</c>).
    /// </summary>
    /// <param name="manager">The signed-in Claims Manager.</param>
    /// <param name="paymentNumber">The per-claim payment number.</param>
    /// <param name="reason">The reason entered; null counts as missing.</param>
    /// <param name="ctx">The command context (its defaults carry the threshold in force).</param>
    /// <returns>A <see cref="PaymentRejected"/> event, or the refusal (nothing changed).</returns>
    /// <exception cref="InvalidOperationException">No approval threshold is configured for the claim's currency.</exception>
    public Result<ClaimDomainEvent> RejectPayment(Actor manager, int paymentNumber, string? reason, CommandContext ctx)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(ctx);

        var lookup = FindPaymentForDecision(manager, paymentNumber);
        if (!lookup.IsSuccess)
        {
            return Result<ClaimDomainEvent>.Failure(lookup.Error);
        }

        var reasonText = ReasonText.Create(reason, ctx.Defaults.Reason, ReasonField);
        if (!reasonText.IsSuccess)
        {
            return Result<ClaimDomainEvent>.Failure(DomainErrors.RejectReasonRequired(ctx.Defaults.Reason, ReasonField));
        }

        var payment = lookup.Value;
        if (!payment.IsAwaitingApproval())
        {
            return Result<ClaimDomainEvent>.Failure(DomainErrors.PaymentNotAwaitingApproval());
        }

        var threshold = ThresholdInForce(ctx);
        var auditEventId = Guid.CreateVersion7(ctx.Now);
        EnsureStepTaken(payment.Reject(manager, reasonText.Value, threshold, auditEventId, ctx));
        Touch();

        var summary = DecisionSummary(payment, manager, threshold, ctx);
        return Result<ClaimDomainEvent>.Success(
            new PaymentRejected(reasonText.Value.Value, summary.Build(), LinkToPayment(payment)) { AuditEventId = auditEventId });
    }

    /// <summary>
    /// Stretch 2, LLD-3.2 P5/P6 first guards: role Manager (<c>NOT_PERMITTED_TO_APPROVE</c>) → closed → the payment
    /// numbered <paramref name="paymentNumber"/> (<c>PAYMENT_NOT_FOUND</c>). The Manager is not the assignee, so there is
    /// no assignee guard.
    /// </summary>
    private Result<Payment> FindPaymentForDecision(Actor manager, int paymentNumber)
    {
        var refusal = manager.Role == Role.Manager ? EnsureOpen() : DomainErrors.NotPermittedToApprove();
        if (refusal is not null)
        {
            return Result<Payment>.Failure(refusal);
        }

        var payment = payments.Find(p => p.Number == paymentNumber);
        return payment is null
            ? Result<Payment>.Failure(DomainErrors.PaymentNotFound(paymentNumber))
            : Result<Payment>.Success(payment);
    }

    /// <summary>The approval threshold of the claim's currency in force now (AC-66.12).</summary>
    private Money ThresholdInForce(CommandContext ctx) =>
        ctx.Defaults.ApprovalThresholds.TryGetValue(Currency, out var threshold)
            ? threshold
            : throw new InvalidOperationException("No approval threshold is configured for the claim's currency.");

    /// <summary>The audit summary of an approval or rejection (LLD-2.10): payment, status, approver, threshold, amount.</summary>
    private static AuditSummaryBuilder DecisionSummary(Payment payment, Actor manager, Money threshold, CommandContext ctx) =>
        new AuditSummaryBuilder(ctx.Defaults.Currencies)
            .Code(AuditFields.PaymentNumber, payment.Number)
            .Code(AuditFields.PaymentStatus, payment.Status)
            .Code(AuditFields.Approver, manager.UserId)
            .Money(AuditFields.Threshold, null, threshold)
            .Money(AuditFields.AmountAtDecision, null, payment.Net);

    /// <summary>
    /// LLD-2.5 steps 1–3 for a payment step, then the payment lookup (LLD-2.2 "Payment commands"): role → closed →
    /// assignee → the payment numbered <paramref name="paymentNumber"/> on this claim, otherwise
    /// <c>PAYMENT_NOT_FOUND</c>.
    /// </summary>
    private Result<Payment> FindPaymentForStep(Actor actor, int paymentNumber, CommandContext ctx)
    {
        var refusal = EnsureAdjuster(actor)
            ?? EnsureOpen()
            ?? EnsureAssignee(actor, ctx);
        if (refusal is not null)
        {
            return Result<Payment>.Failure(refusal);
        }

        var payment = payments.Find(p => p.Number == paymentNumber);
        return payment is null
            ? Result<Payment>.Failure(DomainErrors.PaymentNotFound(paymentNumber))
            : Result<Payment>.Success(payment);
    }

    /// <summary>
    /// The addressee name of the payment advice (LLD-2.2 "Payment commands", LLD-2.9): the claimant's name for a
    /// claimant payee, <paramref name="repairerName"/> for a repairer payee, and null (no letter) for a vendor.
    /// </summary>
    /// <exception cref="InvalidOperationException"><paramref name="repairerName"/> is missing or blank for a repairer
    /// payee, or given for another payee.</exception>
    private string? PaymentAdviceName(Payment payment, string? repairerName)
    {
        if (payment.PayeeType == PayeeType.Repairer)
        {
            return string.IsNullOrWhiteSpace(repairerName)
                ? throw new InvalidOperationException("Sending a payment to a repairer needs the repairer's name.")
                : repairerName;
        }

        if (repairerName is not null)
        {
            throw new InvalidOperationException("A repairer name is given only when the payee is a repairer.");
        }

        return payment.PayeeType == PayeeType.Claimant ? Claimant.Name : null;
    }

    /// <summary>The step was checked before it was taken, so the payment must report a change.</summary>
    /// <exception cref="InvalidOperationException">The payment did not change (a programming error).</exception>
    private static void EnsureStepTaken(Result<bool> step)
    {
        if (!step.IsSuccess || !step.Value)
        {
            throw new InvalidOperationException("A payment step checked as allowed must change the payment.");
        }
    }

    /// <summary>The audit link to a payment (LLD-2.10 Link column <c>Payment</c>).</summary>
    private static LinkedEntity LinkToPayment(Payment payment) => new(LinkedEntityType.Payment, payment.Id);

    /// <summary>
    /// Closes the claim with an outcome (LLD-3.1 T6–T9, INV-12…INV-17; SQ-05; FR-29…FR-33, FR-36; AC-20.x…AC-23.x).
    /// Guards in LLD-2.5 order, stopping at the first refusal: role → closed → assignee (any adjuster on an unassigned
    /// claim) → outcome allowed from the status (<c>INVALID_TRANSITION</c>; Settled only from <c>Approved</c>) → no
    /// payment of either cost type waiting (<c>PAYMENT_PENDING</c>, before the close details, AC-20.4) → close details
    /// (<see cref="ClosureDetails"/>, INV-15, INV-16) → outcome against net Confirmed Indemnity paid: above zero for
    /// Settled, zero otherwise, Expense ignored (<c>OUTCOME_MISMATCH</c>). The H51 excess warning never blocks. Then,
    /// in this one command: one <c>Release</c> movement per cost type with outstanding above zero, Indemnity first,
    /// whose <c>Delta</c> is the <see cref="CostTypeRelease.Amount"/> of <see cref="ReleasesOnClose"/> unchanged
    /// (INV-14, no zero release); status <c>Closed</c>; closure stored; follow-up cleared; the assignee kept, or the
    /// actor when the claim was unassigned (INV-17); version + 1.
    /// </summary>
    /// <param name="actor">The signed-in staff member.</param>
    /// <param name="request">The outcome and its details.</param>
    /// <param name="terms">The claim's policy terms (for the coverage alert of a Declined close).</param>
    /// <param name="original">The original of a Duplicate close as loaded by Application, or null.</param>
    /// <param name="ctx">The command context.</param>
    /// <returns>A <see cref="ClaimClosed"/> event, or the refusal (nothing changed).</returns>
    public Result<ClaimDomainEvent> Close(
        Actor actor,
        CloseRequest request,
        PolicyTerms terms,
        DuplicateCandidate? original,
        CommandContext ctx)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(terms);
        ArgumentNullException.ThrowIfNull(ctx);

        var refusal = EnsureAdjuster(actor)
            ?? EnsureOpen()
            ?? EnsureAssignee(actor, ctx)
            ?? EnsureStatusAllows(CloseAction(request.Outcome), actor)
            ?? (payments.Exists(static p => p.IsWaiting()) ? DomainErrors.PaymentPending() : null);
        if (refusal is not null)
        {
            return Result<ClaimDomainEvent>.Failure(refusal);
        }

        var details = ClosureDetailsFor(request, terms, original, ctx);
        if (!details.IsSuccess)
        {
            return Result<ClaimDomainEvent>.Failure(details.Error);
        }

        // INV-13 (DOM-83): Settled needs net Confirmed Indemnity paid; every other outcome needs none.
        var indemnityPaid = Balance(CostType.Indemnity).Paid.IsPositive();
        if (indemnityPaid != (request.Outcome == ClosureOutcome.Settled))
        {
            return Result<ClaimDomainEvent>.Failure(DomainErrors.OutcomeMismatch());
        }

        var closure = details.Value;
        var releases = ReleasesOnClose();

        // LLD-2.2 "Audit event id of a claim command": allocated here, carried by every release movement and the event.
        var auditEventId = Guid.CreateVersion7(ctx.Now);
        var summary = new AuditSummaryBuilder(ctx.Defaults.Currencies)
            .Status(Status, ClaimStatus.Closed)
            .Code(AuditFields.Outcome, closure.Outcome);
        if (closure.DeclineReason is { } declineReason)
        {
            summary.Code(AuditFields.DeclineReason, declineReason);
        }

        if (closure.Outcome == ClosureOutcome.Duplicate && original is not null)
        {
            summary.Code(AuditFields.OriginalClaimNumber, original.Number.Value);
        }

        AddReleaseMovements(releases, actor, auditEventId, ctx, summary);

        if (FollowUpDate is { } followUpBefore)
        {
            summary.Date(AuditFields.FollowUpDate, followUpBefore, null);
        }

        if (AssigneeId is null)
        {
            summary.Assignee(null, actor.UserId);
            AssigneeId = actor.UserId;
        }

        var before = Status;
        Status = ClaimStatus.Closed;
        Closure = closure;
        FollowUpDate = null;
        Touch();

        var letter = closure.Outcome == ClosureOutcome.Declined
            ? new DeclinedLetterFacts(Number, Market, Claimant.Id, Claimant.Name, closure.DeclineReason!, closure.CustomerExplanation!)
            : null;
        var reason = closure.Outcome == ClosureOutcome.Declined ? closure.CustomerExplanation : closure.ReasonText;
        var duplicateOriginal = closure.Outcome == ClosureOutcome.Duplicate ? original : null;
        return Result<ClaimDomainEvent>.Success(
            new ClaimClosed(before, Status, reason, summary.Build(), LinkToSelf(), letter, duplicateOriginal)
            {
                AuditEventId = auditEventId,
            });
    }

    /// <summary>The close details of the request's outcome (INV-15, INV-16), or the refusal.</summary>
    private Result<ClosureDetails> ClosureDetailsFor(CloseRequest request, PolicyTerms terms, DuplicateCandidate? original, CommandContext ctx) =>
        request.Outcome switch
        {
            ClosureOutcome.Settled => Result<ClosureDetails>.Success(ClosureDetails.CreateSettled()),
            ClosureOutcome.Declined => ClosureDetails.CreateDeclined(
                request.DeclineReason,
                request.CustomerExplanation,
                CoveragePolicy.IsAlertActive(terms, Loss.DateOfLoss),
                Market,
                ctx.Defaults),
            ClosureOutcome.Withdrawn => ClosureDetails.CreateWithdrawn(request.ReasonText, ctx.Defaults.Reason),
            ClosureOutcome.Duplicate => ClosureDetails.CreateDuplicate(original, Id, PolicyId, request.ReasonText, ctx.Defaults.Reason),
            _ => throw new ArgumentOutOfRangeException(nameof(request), request.Outcome, "Unknown closure outcome."),
        };

    /// <summary>Adds one <c>Release</c> movement per release, in order, and records each in the audit summary (R7.5-1).</summary>
    private void AddReleaseMovements(
        IReadOnlyList<CostTypeRelease> releases, Actor actor, Guid auditEventId, CommandContext ctx, AuditSummaryBuilder summary)
    {
        var n = 0;
        foreach (var release in releases)
        {
            var resultingTotal = Balance(release.CostType).Reserve.Add(release.Amount);
            var movement = ReserveMovement.Create(
                release.CostType,
                ReserveMovementKind.Release,
                release.Amount,
                resultingTotal,
                null,
                actor.UserId,
                auditEventId,
                ctx);
            reserveMovements.Add(movement);

            // R7.5-1: the summary records the positive amount released, with no previous amount.
            n++;
            summary
                .Money(AuditFields.Release(n, AuditFields.ReleasePartAmount), null, Money.Zero(Currency).Subtract(release.Amount))
                .Code(AuditFields.Release(n, AuditFields.ReleasePartCostType), release.CostType)
                .Code(AuditFields.Release(n, AuditFields.ReleasePartMovementId), movement.Id);
        }
    }

    /// <summary>The lifecycle action of closing with <paramref name="outcome"/> (LLD-3.1 T6–T9).</summary>
    private static ClaimAction CloseAction(ClosureOutcome outcome) => outcome switch
    {
        ClosureOutcome.Settled => ClaimAction.CloseSettled,
        ClosureOutcome.Declined => ClaimAction.CloseDeclined,
        ClosureOutcome.Withdrawn => ClaimAction.CloseWithdrawn,
        ClosureOutcome.Duplicate => ClaimAction.CloseDuplicate,
        _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "Unknown closure outcome."),
    };

    /// <summary>
    /// Reopens a closed claim (LLD-3.1 T10, INV-18; SQ-06; FR-35, AC-24.x; DOM-85, DOM-91, H33): <c>Closed</c> →
    /// <c>InAssessment</c> for every outcome, Duplicate included. Open to any adjuster (LLD-2.5 step 3 does not apply).
    /// Guards in LLD-2.5 order: role (<c>ROLE_NOT_PERMITTED</c>) → status <c>Closed</c> (<c>INVALID_TRANSITION</c>;
    /// step 2 is replaced by this check) → reason of the configured length (<c>REASON_LENGTH_INVALID</c>, field
    /// <c>reason</c>). Then: the actor becomes the assignee, reopen count + 1, closure cleared, version + 1. No reserve
    /// movement is recorded and the remaining excess is not reset (it is derived from the payments, which are
    /// untouched).
    /// </summary>
    /// <param name="actor">The signed-in staff member.</param>
    /// <param name="reason">The reason entered; null counts as missing.</param>
    /// <param name="ctx">The command context.</param>
    /// <returns>A <see cref="ClaimReopened"/> event, or the refusal (nothing changed).</returns>
    /// <exception cref="InvalidOperationException">A closed claim has no closure details (a broken invariant).</exception>
    public Result<ClaimDomainEvent> Reopen(Actor actor, string? reason, CommandContext ctx)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(ctx);

        var refusal = EnsureAdjuster(actor)
            ?? EnsureStatusAllows(ClaimAction.Reopen, actor);
        if (refusal is not null)
        {
            return Result<ClaimDomainEvent>.Failure(refusal);
        }

        var reasonText = ReasonText.Create(reason, ctx.Defaults.Reason, ReasonField);
        if (!reasonText.IsSuccess)
        {
            return Result<ClaimDomainEvent>.Failure(reasonText.Error);
        }

        var previousOutcome = Closure?.Outcome
            ?? throw new InvalidOperationException("A closed claim must hold its closure details (INV-12).");
        var before = Status;
        var assigneeBefore = AssigneeId;
        Status = ClaimStatus.InAssessment;
        AssigneeId = actor.UserId;
        ReopenCount++;
        Closure = null;
        Touch();

        var auditEventId = Guid.CreateVersion7(ctx.Now);
        var summary = new AuditSummaryBuilder(ctx.Defaults.Currencies)
            .Status(before, Status)
            .Code(AuditFields.PreviousOutcome, previousOutcome)
            .Code(AuditFields.ReopenCount, ReopenCount)
            .Assignee(assigneeBefore, actor.UserId)
            .Build();
        return Result<ClaimDomainEvent>.Success(
            new ClaimReopened(before, Status, reasonText.Value.Value, summary, LinkToSelf()) { AuditEventId = auditEventId });
    }

    /// <summary>
    /// Takes over an open claim assigned to another adjuster (LLD-3.1 T11, INV-19; SQ-07; FR-42, FR-43, AC-29.x;
    /// DOM-106). Guards in LLD-2.5 order: role (<c>ROLE_NOT_PERMITTED</c>) → open, assigned and assigned to someone
    /// other than the actor (<c>TAKE_OVER_NOT_ALLOWED</c>, its own code in place of <c>CLAIM_CLOSED</c>, AC-29.5) →
    /// reason of the configured length (<c>REASON_LENGTH_INVALID</c>, field <c>reason</c>). Then the actor becomes the
    /// assignee and the version goes up by one; status, follow-up date, reserves and payments are untouched.
    /// </summary>
    /// <param name="actor">The signed-in staff member.</param>
    /// <param name="reason">The reason entered; null counts as missing.</param>
    /// <param name="ctx">The command context.</param>
    /// <returns>A <see cref="ClaimTakenOver"/> event, or the refusal (nothing changed).</returns>
    public Result<ClaimDomainEvent> TakeOver(Actor actor, string? reason, CommandContext ctx)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(ctx);

        var refusal = EnsureAdjuster(actor)
            ?? (ClaimLifecycle.IsAllowed(Status, ClaimAction.TakeOver) && AssigneeId is { } current && current != actor.UserId
                ? null
                : DomainErrors.TakeOverNotAllowed());
        if (refusal is not null)
        {
            return Result<ClaimDomainEvent>.Failure(refusal);
        }

        var reasonText = ReasonText.Create(reason, ctx.Defaults.Reason, ReasonField);
        if (!reasonText.IsSuccess)
        {
            return Result<ClaimDomainEvent>.Failure(reasonText.Error);
        }

        var assigneeBefore = AssigneeId;
        AssigneeId = actor.UserId;
        Touch();

        var auditEventId = Guid.CreateVersion7(ctx.Now);
        var summary = new AuditSummaryBuilder(ctx.Defaults.Currencies)
            .Assignee(assigneeBefore, actor.UserId)
            .Build();
        return Result<ClaimDomainEvent>.Success(
            new ClaimTakenOver(reasonText.Value.Value, summary, LinkToSelf()) { AuditEventId = auditEventId });
    }

    /// <summary>
    /// Creates a claim (INV-42; DOM-15, DOM-20, DOM-21; FR-48, FR-117). Public, and called only by the seeder: there is
    /// no intake (H4), and an architecture test fails on any other use in <c>src/backend</c> (R3-2). The claim takes its policy, line, market and currency from <paramref name="terms"/> (the
    /// currency never changes), starts <c>Lodged</c>, unassigned, not reopened, at version 1, and records no event.
    /// A violation is a programming error in the seed, never a refusal, so it throws.
    /// </summary>
    /// <param name="facts">The claim facts.</param>
    /// <param name="terms">The terms of the policy the claim is made under.</param>
    /// <param name="ctx">The command context (its <see cref="CommandContext.Today"/> bounds the reported date).</param>
    /// <returns>The new claim.</returns>
    /// <exception cref="ArgumentNullException">An argument, or a member of <paramref name="facts"/>, is null.</exception>
    /// <exception cref="ArgumentException">The facts name another policy than <paramref name="terms"/>, so the claim
    /// line would not be the policy line (DOM-21); or the dates break date of loss ≤ reported date ≤ business today
    /// (DOM-20; the reported date is the UTC date of <see cref="LodgeFacts.ReportedAt"/>).</exception>
    public static Result<Claim> Lodge(LodgeFacts facts, PolicyTerms terms, CommandContext ctx)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(terms);
        ArgumentNullException.ThrowIfNull(ctx);
        ArgumentNullException.ThrowIfNull(facts.Number, nameof(facts));
        ArgumentNullException.ThrowIfNull(facts.Claimant, nameof(facts));
        ArgumentNullException.ThrowIfNull(facts.Loss, nameof(facts));

        // DOM-21: the line comes from the policy's terms, so the facts must name that policy. The risk object matching
        // the line (DOM-54) is held by the policy itself (ck_policies_risk).
        if (facts.PolicyId != terms.PolicyId)
        {
            throw new ArgumentException(
                $"The claim names policy {facts.PolicyId} but the terms are of policy {terms.PolicyId}.",
                nameof(facts));
        }

        // DOM-20: date of loss <= reported date <= business today.
        var reportedDate = DateOnly.FromDateTime(facts.ReportedAt.UtcDateTime);
        if (facts.Loss.DateOfLoss > reportedDate)
        {
            throw new ArgumentException(
                $"Date of loss {facts.Loss.DateOfLoss:yyyy-MM-dd} is after the reported date {reportedDate:yyyy-MM-dd}.",
                nameof(facts));
        }

        if (reportedDate > ctx.Today)
        {
            throw new ArgumentException(
                $"Reported date {reportedDate:yyyy-MM-dd} is after the business today {ctx.Today:yyyy-MM-dd}.",
                nameof(facts));
        }

        var claim = new Claim
        {
            Id = Guid.CreateVersion7(ctx.Now),
            Number = facts.Number,
            PolicyId = terms.PolicyId,
            Market = terms.Market,
            Line = terms.Line,
            Currency = terms.Currency,
            Status = ClaimStatus.Lodged,
            Closure = null,
            AssigneeId = null,
            FollowUpDate = null,
            ReopenCount = 0,
            ReportedAt = facts.ReportedAt,
            Loss = facts.Loss,
            Claimant = facts.Claimant,
            Version = 1,
        };
        return Result<Claim>.Success(claim);
    }

    /// <summary>
    /// The derived money position of the claim (LLD-2.2 "Derivations", INV-24, LD-22; DOM-06, DOM-68, DOM-80,
    /// DOM-88, DOM-91, H51). Computed from the loaded reserve movements and payments; nothing is stored or changed.
    /// </summary>
    /// <param name="terms">The claim's policy terms (for the policy excess).</param>
    /// <returns>The balances per cost type and in total, the policy and remaining excess, and the H51 warning.</returns>
    public ClaimFinancials Financials(PolicyTerms terms)
    {
        ArgumentNullException.ThrowIfNull(terms);

        var indemnityPayments = payments.Where(p => p.CostType == CostType.Indemnity).ToList();

        // DOM-88, DOM-91: excess taken by Indemnity payments that are waiting (incl. awaiting approval, Authorised) or Confirmed.
        var remainingExcess = indemnityPayments
            .Where(p => p.IsWaiting() || p.Status == PaymentStatus.Confirmed)
            .Aggregate(terms.Excess, (remaining, p) => remaining.Subtract(p.ExcessApplied));

        // H51, LD-22: the warning is a value, present only while an Indemnity payment is waiting or Confirmed.
        var hasLiveIndemnityPayment = indemnityPayments
            .Exists(p => p.IsWaiting() || p.Status == PaymentStatus.Confirmed);
        var excessNotYetDeducted = remainingExcess.IsPositive() && hasLiveIndemnityPayment ? remainingExcess : null;

        return new ClaimFinancials(
            Balance(CostType.Indemnity),
            Balance(CostType.Expense),
            terms.Excess,
            remainingExcess,
            excessNotYetDeducted);
    }

    /// <summary>
    /// The reserve releases closing the claim makes (LLD-2.2 r7.5 note; INV-14, DOM-02, EC-49): for each cost type
    /// with outstanding above zero, Indemnity first, a release whose amount is −outstanding. A cost type with nothing
    /// outstanding gets no release (no zero release).
    /// </summary>
    /// <returns>The releases, Indemnity before Expense; empty when nothing is outstanding.</returns>
    public IReadOnlyList<CostTypeRelease> ReleasesOnClose()
    {
        List<CostTypeRelease> releases = [];
        foreach (var costType in (CostType[])[CostType.Indemnity, CostType.Expense])
        {
            var outstanding = Balance(costType).Outstanding;
            if (outstanding.IsPositive())
            {
                releases.Add(new CostTypeRelease(costType, Money.Zero(Currency).Subtract(outstanding)));
            }
        }

        return releases;
    }

    /// <summary>LLD-2.5 step 1 (INV-04): only an adjuster acts on a claim; otherwise <c>ROLE_NOT_PERMITTED</c>.</summary>
    private static DomainError? EnsureAdjuster(Actor actor) =>
        actor.IsAdjuster() ? null : DomainErrors.RoleNotPermitted();

    /// <summary>LLD-2.5 step 2 (INV-05, INV-34): a closed claim accepts only reopen and appends; otherwise <c>CLAIM_CLOSED</c>.</summary>
    private DomainError? EnsureOpen() =>
        Status == ClaimStatus.Closed ? DomainErrors.ClaimClosed() : null;

    /// <summary>
    /// LLD-2.5 step 3 (INV-03; A2-T2.04): null when the claim is unassigned or the actor is the assignee; otherwise
    /// <c>NOT_ASSIGNEE</c> naming the assignee from <see cref="CommandContext.Assignee"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The context does not carry the claim's current assignee (a
    /// programming error in CP-6, never a refusal).</exception>
    private DomainError? EnsureAssignee(Actor actor, CommandContext ctx)
    {
        if (AssigneeId is null || actor.UserId == AssigneeId)
        {
            return null;
        }

        if (ctx.Assignee is null || ctx.Assignee.UserId != AssigneeId)
        {
            throw new InvalidOperationException(
                "The command context must carry the claim's current assignee to refuse a non-assignee (CP-6).");
        }

        return DomainErrors.NotAssignee(ctx.Assignee);
    }

    /// <summary>LLD-2.5 step 4 (INV-01): the lifecycle table allows the action in the current status; otherwise <c>INVALID_TRANSITION</c>.</summary>
    private DomainError? EnsureStatusAllows(ClaimAction action, Actor actor) =>
        ClaimLifecycle.IsAllowed(Status, action) ? null : InvalidTransition(actor);

    /// <summary><c>INVALID_TRANSITION</c> with the current status and the actor's allowed actions (AC-16.4, AC-18.6).</summary>
    private DomainError InvalidTransition(Actor actor) =>
        DomainErrors.InvalidTransition(Status, AllowedActionsPolicy.For(this, actor));

    /// <summary>INV-35: every successful versioned command bumps the version exactly once.</summary>
    private void Touch() => Version++;

    /// <summary>The audit link to this claim (LLD-2.10 Link column <c>Claim</c>).</summary>
    private LinkedEntity LinkToSelf() => new(LinkedEntityType.Claim, Id);

    /// <summary>
    /// The balance of one cost type (LLD-2.2 "Derivations"): reserve = Σ movement deltas, paid = Σ net of Confirmed
    /// payments, waiting = Σ net of waiting payments (Requested, Authorised).
    /// </summary>
    private CostTypeBalance Balance(CostType costType)
    {
        var zero = Money.Zero(Currency);
        var reserve = reserveMovements
            .Where(m => m.CostType == costType)
            .Aggregate(zero, (sum, m) => sum.Add(m.Delta));
        var paid = SumNet(costType, static p => p.Status == PaymentStatus.Confirmed);
        var waiting = SumNet(costType, static p => p.IsWaiting());
        return new CostTypeBalance(reserve, paid, waiting);

        Money SumNet(CostType type, Func<Payment, bool> counts) => payments
            .Where(p => p.CostType == type && counts(p))
            .Aggregate(zero, (sum, p) => sum.Add(p.Net));
    }
}
