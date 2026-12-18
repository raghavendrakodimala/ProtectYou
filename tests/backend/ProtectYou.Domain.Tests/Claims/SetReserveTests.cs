using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Domain.Tests.Support;

namespace ProtectYou.Domain.Tests.Claims;

/// <summary>
/// Set reserve and its preview (T2.07; INV-21, INV-22, INV-23, INV-35; LD-19; SQ-03; LLD-2.10 <c>ReserveSet</c>;
/// FR-49…FR-52, AC-32.1…32.9): the assignee enters a new total; the first movement of a cost type is <c>Initial</c>,
/// later ones <c>Adjustment</c>; the floor is paid + waiting of the same cost type; the current total again records
/// nothing; the preview runs the same evaluation as the command.
/// </summary>
public sealed class SetReserveTests
{
    private const string Reason = "Repair estimate received from garage";

    private static readonly Actor Ada = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a1"), "Ada Adjuster", Role.Adjuster);
    private static readonly Actor Ben = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a2"), "Ben Adjuster", Role.Adjuster);
    private static readonly Actor Max = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a3"), "Max Manager", Role.Manager);
    private static readonly Currency Gbp = new(PolicyTermsBuilder.DefaultCurrency);

    [Fact]
    public void First_movement_of_a_cost_type_is_Initial_with_reason_person_and_time()
    {
        // AC-32.1
        var claim = Assigned(ClaimStatus.InAssessment).WithVersion(4).Build();

        var result = claim.SetReserve(Ada, CostType.Indemnity, "3000.00", Reason, Ctx());

        Assert.True(result.IsSuccess);
        var movement = Assert.Single(claim.ReserveMovements);
        Assert.Equal(CostType.Indemnity, movement.CostType);
        Assert.Equal(ReserveMovementKind.Initial, movement.Kind);
        Assert.Equal(Pounds(3000.00m), movement.Delta);
        Assert.Equal(Pounds(3000.00m), movement.ResultingTotal);
        Assert.Equal(Reason, movement.Reason);
        Assert.Equal(Ada.UserId, movement.ActorId);
        Assert.Equal(CommandContextBuilder.DefaultNow, movement.OccurredAt);
        Assert.NotEqual(Guid.Empty, movement.Id);
        Assert.Equal(5, claim.Version);
    }

    [Fact]
    public void Later_movement_is_an_Adjustment_and_the_earlier_one_is_unchanged()
    {
        // AC-32.2
        var claim = Assigned(ClaimStatus.InAssessment).WithReserve(CostType.Indemnity, 3000.00m).Build();
        var earlier = claim.ReserveMovements[0];

        Assert.True(claim.SetReserve(Ada, CostType.Indemnity, "3500.00", Reason, Ctx()).IsSuccess);

        Assert.Equal(2, claim.ReserveMovements.Count);
        Assert.Same(earlier, claim.ReserveMovements[0]);
        Assert.Equal(ReserveMovementKind.Initial, earlier.Kind);
        Assert.Equal(Pounds(3000.00m), earlier.ResultingTotal);
        var adjustment = claim.ReserveMovements[1];
        Assert.Equal(ReserveMovementKind.Adjustment, adjustment.Kind);
        Assert.Equal(Pounds(500.00m), adjustment.Delta);
        Assert.Equal(Pounds(3500.00m), adjustment.ResultingTotal);
    }

    [Fact]
    public void Lowering_the_reserve_records_a_negative_Adjustment()
    {
        var claim = Assigned(ClaimStatus.Approved).WithReserve(CostType.Indemnity, 3000.00m).Build();

        Assert.True(claim.SetReserve(Ada, CostType.Indemnity, "2500", Reason, Ctx()).IsSuccess);

        Assert.Equal(Pounds(-500.00m), claim.ReserveMovements[1].Delta);
        Assert.Equal(Pounds(2500.00m), claim.ReserveMovements[1].ResultingTotal);
    }

    [Theory]
    [InlineData("3500.00")]
    [InlineData("3500")]
    [InlineData("3500.0")]
    public void Same_total_is_a_success_that_records_nothing(string total)
    {
        // AC-32.3, EC-15, INV-21
        var claim = Assigned(ClaimStatus.InAssessment).WithReserve(CostType.Indemnity, 3500.00m).WithVersion(7).Build();

        var result = claim.SetReserve(Ada, CostType.Indemnity, total, Reason, Ctx());

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value);
        Assert.Single(claim.ReserveMovements);
        Assert.Equal(7, claim.Version);
    }

    [Fact]
    public void Same_total_still_gets_CLAIM_CLOSED_and_NOT_ASSIGNEE_first()
    {
        // SME-06: the no-change outcome is tested only after the role, closed, assignee and status guards.
        var closed = Assigned(ClaimStatus.Closed).WithReserve(CostType.Indemnity, 3500.00m).Build();
        var others = new ClaimBuilder().WithStatus(ClaimStatus.InAssessment).WithAssignee(Ben.UserId)
            .WithReserve(CostType.Indemnity, 3500.00m).Build();
        var lodged = new ClaimBuilder().WithReserve(CostType.Indemnity, 3500.00m).Build();

        Assert.Equal("CLAIM_CLOSED", closed.SetReserve(Ada, CostType.Indemnity, "3500.00", Reason, Ctx()).Error.Code);
        var notAssignee = others.SetReserve(Ada, CostType.Indemnity, "3500.00", Reason, Ctx(Ben));
        Assert.Equal("NOT_ASSIGNEE", notAssignee.Error.Code);
        Assert.Equal("ROLE_NOT_PERMITTED", closed.SetReserve(Max, CostType.Indemnity, "3500.00", Reason, Ctx()).Error.Code);
        Assert.Equal("INVALID_TRANSITION", lodged.SetReserve(Ada, CostType.Indemnity, "3500.00", Reason, Ctx()).Error.Code);
    }

    [Fact]
    public void First_total_of_zero_is_an_Initial_movement()
    {
        // Judgement call: with no movement there is no current total, so the first entry records Initial
        // (ck_rm_nonzero allows a zero Initial change).
        var claim = Assigned(ClaimStatus.InAssessment).Build();

        Assert.NotNull(claim.SetReserve(Ada, CostType.Expense, "0", Reason, Ctx()).Value);

        var movement = Assert.Single(claim.ReserveMovements);
        Assert.Equal(ReserveMovementKind.Initial, movement.Kind);
        Assert.Equal(Money.Zero(Gbp), movement.Delta);
    }

    [Fact]
    public void Expense_movement_leaves_the_Indemnity_reserve_unchanged()
    {
        // AC-32.4, FR-54
        var claim = Assigned(ClaimStatus.InAssessment).WithReserve(CostType.Indemnity, 3000.00m).Build();

        Assert.True(claim.SetReserve(Ada, CostType.Expense, "400.00", Reason, Ctx()).IsSuccess);

        var expense = claim.ReserveMovements[1];
        Assert.Equal(CostType.Expense, expense.CostType);
        Assert.Equal(ReserveMovementKind.Initial, expense.Kind);
        var financials = claim.Financials(new PolicyTermsBuilder().Build());
        Assert.Equal(Pounds(3000.00m), financials.Indemnity.Reserve);
        Assert.Equal(Pounds(400.00m), financials.Expense.Reserve);
    }

    [Theory]
    [InlineData(ClaimStatus.InAssessment)]
    [InlineData(ClaimStatus.AwaitingInformation)]
    [InlineData(ClaimStatus.Approved)]
    public void Reserve_changes_in_the_three_working_statuses(ClaimStatus status)
    {
        var claim = Assigned(status).Build();

        Assert.True(claim.SetReserve(Ada, CostType.Indemnity, "100.00", Reason, Ctx()).IsSuccess);
        Assert.Equal(status, claim.Status);
    }

    [Fact]
    public void Lodged_claim_is_refused_with_INVALID_TRANSITION()
    {
        // AC-32.5, INV-22
        var claim = new ClaimBuilder().Build();

        var result = claim.SetReserve(Ada, CostType.Indemnity, "100.00", Reason, Ctx());

        Assert.Equal("INVALID_TRANSITION", result.Error.Code);
        Assert.Equal("INVALID_TRANSITION", claim.PreviewReserve(Ada, CostType.Indemnity, "100.00", Ctx()).Error.Code);
        Assert.Empty(claim.ReserveMovements);
        Assert.Equal(1, claim.Version);
    }

    [Fact]
    public void Total_below_confirmed_paid_is_refused_with_the_floor()
    {
        // AC-32.6, AC-32.7
        var claim = Assigned(ClaimStatus.Approved)
            .WithReserve(CostType.Indemnity, 3000.00m)
            .WithPayment(p => p.WithGross(1800.00m).WithStatus(PaymentStatus.Confirmed))
            .Build();

        var refused = claim.SetReserve(Ada, CostType.Indemnity, "1799.99", Reason, Ctx());

        Assert.Equal("RESERVE_BELOW_FLOOR", refused.Error.Code);
        Assert.Equal(Pounds(1800.00m), refused.Error.Details["floor"]);
        var arg = Assert.Single(refused.Error.Args);
        Assert.Equal("floor", arg.Name);
        Assert.Equal(MessageArgKind.Amount, arg.Kind);
        Assert.Equal(Pounds(1800.00m), arg.Value);
        Assert.Single(claim.ReserveMovements);
        Assert.Equal(1, claim.Version);

        Assert.True(claim.SetReserve(Ada, CostType.Indemnity, "1800.00", Reason, Ctx()).IsSuccess);
        Assert.Equal(Money.Zero(Gbp), claim.Financials(new PolicyTermsBuilder().Build()).Indemnity.Outstanding);
    }

    [Theory]
    [InlineData("2299.99")]
    [InlineData("1900.00")]
    public void Floor_counts_waiting_payments_of_the_same_cost_type_only(string total)
    {
        // AC-32.8
        var claim = Ac32Point8Claim();

        var refused = claim.SetReserve(Ada, CostType.Indemnity, total, Reason, Ctx());

        Assert.Equal("RESERVE_BELOW_FLOOR", refused.Error.Code);
        Assert.Equal(Pounds(2300.00m), refused.Error.Details["floor"]);
    }

    [Fact]
    public void Total_at_the_floor_is_accepted_and_leaves_nothing_available_to_pay()
    {
        // AC-32.8
        var claim = Ac32Point8Claim();

        Assert.True(claim.SetReserve(Ada, CostType.Indemnity, "2300.00", Reason, Ctx()).IsSuccess);

        var indemnity = claim.Financials(new PolicyTermsBuilder().Build()).Indemnity;
        Assert.Equal(Pounds(500.00m), indemnity.Outstanding);
        Assert.Equal(Money.Zero(Gbp), indemnity.AvailableToPay);
    }

    [Theory]
    [InlineData("-1.00")]
    [InlineData("-0.01")]
    [InlineData("+5")]
    [InlineData("1,000.00")]
    [InlineData("10.001")]
    [InlineData("")]
    [InlineData("abc")]
    public void Negative_or_malformed_total_is_refused_with_AMOUNT_INVALID(string total)
    {
        // AC-32.9, INV-23, INV-25
        var claim = Assigned(ClaimStatus.InAssessment).WithReserve(CostType.Indemnity, 3000.00m).Build();

        var result = claim.SetReserve(Ada, CostType.Indemnity, total, Reason, Ctx());

        Assert.Equal("AMOUNT_INVALID", result.Error.Code);
        Assert.Equal("AMOUNT_INVALID", claim.PreviewReserve(Ada, CostType.Indemnity, total, Ctx()).Error.Code);
        Assert.Single(claim.ReserveMovements);
        Assert.Equal(1, claim.Version);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("too short")]
    public void Reason_outside_the_configured_length_is_refused(string? reason)
    {
        var claim = Assigned(ClaimStatus.InAssessment).Build();

        var result = claim.SetReserve(Ada, CostType.Indemnity, "100.00", reason, Ctx());

        Assert.Equal("REASON_LENGTH_INVALID", result.Error.Code);
        Assert.Empty(claim.ReserveMovements);
        Assert.Equal(1, claim.Version);
    }

    [Fact]
    public void Inputs_are_checked_before_the_floor()
    {
        // LLD-2.5: role → closed → assignee → status → inputs (reason, amount) → figures (floor).
        var claim = Assigned(ClaimStatus.Approved)
            .WithReserve(CostType.Indemnity, 3000.00m)
            .WithPayment(p => p.WithGross(1800.00m).WithStatus(PaymentStatus.Confirmed))
            .Build();

        Assert.Equal("REASON_LENGTH_INVALID", claim.SetReserve(Ada, CostType.Indemnity, "1.00", null, Ctx()).Error.Code);
        Assert.Equal("AMOUNT_INVALID", claim.SetReserve(Ada, CostType.Indemnity, "-1.00", Reason, Ctx()).Error.Code);
    }

    [Fact]
    public void Guards_run_in_LLD_2_5_order()
    {
        var closedOfBen = new ClaimBuilder().WithStatus(ClaimStatus.Closed).WithAssignee(Ben.UserId).Build();
        var lodgedOfBen = new ClaimBuilder().WithStatus(ClaimStatus.Lodged).WithAssignee(Ben.UserId).Build();

        Assert.Equal("ROLE_NOT_PERMITTED", closedOfBen.SetReserve(Max, CostType.Indemnity, "x", null, Ctx(Ben)).Error.Code);
        Assert.Equal("CLAIM_CLOSED", closedOfBen.SetReserve(Ada, CostType.Indemnity, "x", null, Ctx(Ben)).Error.Code);
        var notAssignee = lodgedOfBen.SetReserve(Ada, CostType.Indemnity, "x", null, Ctx(Ben)).Error;
        Assert.Equal("NOT_ASSIGNEE", notAssignee.Code);
        Assert.Equal("INVALID_TRANSITION", new ClaimBuilder().Build().SetReserve(Ada, CostType.Indemnity, "x", null, Ctx()).Error.Code);
    }

    [Fact]
    public void Preview_refuses_with_the_same_guards_as_the_command()
    {
        var closedOfBen = new ClaimBuilder().WithStatus(ClaimStatus.Closed).WithAssignee(Ben.UserId).Build();
        var others = new ClaimBuilder().WithStatus(ClaimStatus.InAssessment).WithAssignee(Ben.UserId).Build();

        Assert.Equal("ROLE_NOT_PERMITTED", closedOfBen.PreviewReserve(Max, CostType.Indemnity, "1.00", Ctx(Ben)).Error.Code);
        Assert.Equal("CLAIM_CLOSED", closedOfBen.PreviewReserve(Ada, CostType.Indemnity, "1.00", Ctx(Ben)).Error.Code);
        Assert.Equal("NOT_ASSIGNEE", others.PreviewReserve(Ada, CostType.Indemnity, "1.00", Ctx(Ben)).Error.Code);
        Assert.Equal("RESERVE_BELOW_FLOOR", Ac32Point8Claim().PreviewReserve(Ada, CostType.Indemnity, "2299.99", Ctx()).Error.Code);
    }

    [Theory]
    [InlineData(false, "3000.00")]
    [InlineData(true, "3500.00")]
    [InlineData(true, "2300.00")]
    public void Preview_figures_equal_the_recorded_movement(bool reserved, string total)
    {
        // LD-19, SAR-1-10
        var builder = Ac32Point8Builder(reserved);
        var claim = builder.Build();

        var preview = claim.PreviewReserve(Ada, CostType.Indemnity, total, Ctx()).Value;
        Assert.Equal(1, claim.Version);
        Assert.Equal(reserved ? 1 : 0, claim.ReserveMovements.Count);
        var evt = claim.SetReserve(Ada, CostType.Indemnity, total, Reason, Ctx()).Value;

        Assert.NotNull(evt);
        var movement = claim.ReserveMovements[^1];
        Assert.Equal(preview.Kind, movement.Kind);
        Assert.Equal(preview.Delta, movement.Delta);
        Assert.Equal(preview.NewTotal, movement.ResultingTotal);
        Assert.Equal(Pounds(2300.00m), preview.Floor);
        Assert.Equal(reserved ? ReserveMovementKind.Adjustment : ReserveMovementKind.Initial, preview.Kind);
    }

    [Fact]
    public void Preview_of_the_same_total_has_no_kind_and_no_change()
    {
        var claim = Ac32Point8Claim();

        var preview = claim.PreviewReserve(Ada, CostType.Indemnity, "3000", Ctx()).Value;

        Assert.Null(preview.Kind);
        Assert.Null(preview.Delta);
        Assert.Equal(Pounds(3000.00m), preview.NewTotal);
        Assert.Equal(Pounds(2300.00m), preview.Floor);
    }

    [Fact]
    public void Event_is_ReserveSet_with_the_summary_reason_and_a_movement_link()
    {
        var claim = Assigned(ClaimStatus.InAssessment).WithReserve(CostType.Indemnity, 3000.00m).Build();

        var evt = Assert.IsType<ReserveSet>(claim.SetReserve(Ada, CostType.Indemnity, "3500.5", Reason, Ctx()).Value);

        Assert.Equal(AuditEventType.ReserveSet, evt.Type);
        Assert.Null(evt.StatusBefore);
        Assert.Null(evt.StatusAfter);
        Assert.Equal(Reason, evt.Reason);
        Assert.Null(evt.Letter);
        Assert.Null(evt.DuplicateOriginal);
        Assert.Equal(LinkedEntityType.ReserveMovement, evt.Link!.EntityType);
        Assert.Equal(claim.ReserveMovements[^1].Id, evt.Link.EntityId);
        Assert.Equal("Indemnity", evt.Summary.Facts[AuditFields.CostType]);
        Assert.Equal("Adjustment", evt.Summary.Facts[AuditFields.ReserveMovementKind]);
        var total = Assert.Single(evt.Summary.Changes, c => c.Field == AuditFields.Total);
        Assert.Equal("GBP 3000.00", total.Before);
        Assert.Equal("GBP 3500.50", total.After);
        var delta = Assert.Single(evt.Summary.Changes, c => c.Field == AuditFields.Delta);
        Assert.Null(delta.Before);
        Assert.Equal("GBP 500.50", delta.After);
        Assert.Equal(2, evt.Summary.Changes.Count);
    }

    [Fact]
    public void Initial_event_has_no_total_before()
    {
        var claim = Assigned(ClaimStatus.InAssessment).Build();

        var evt = claim.SetReserve(Ada, CostType.Expense, "400", Reason, Ctx()).Value!;

        Assert.Equal("Initial", evt.Summary.Facts[AuditFields.ReserveMovementKind]);
        Assert.Equal("Expense", evt.Summary.Facts[AuditFields.CostType]);
        var total = Assert.Single(evt.Summary.Changes, c => c.Field == AuditFields.Total);
        Assert.Null(total.Before);
        Assert.Equal("GBP 400.00", total.After);
    }

    [Fact]
    public void Movement_id_and_time_come_from_the_context()
    {
        var at = new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero);
        var claim = Assigned(ClaimStatus.InAssessment).Build();

        claim.SetReserve(Ada, CostType.Indemnity, "10", Reason, new CommandContextBuilder().At(at).Build());

        var movement = Assert.Single(claim.ReserveMovements);
        Assert.Equal(at, movement.OccurredAt);
        Assert.Equal(7, movement.Id.Version);
    }

    [Fact]
    public void ReservePreview_refuses_inconsistent_figures()
    {
        var ten = Pounds(10m);
        Assert.Throws<ArgumentException>(() => new ReservePreview(ReserveMovementKind.Initial, null, ten, ten));
        Assert.Throws<ArgumentException>(() => new ReservePreview(null, ten, ten, ten));
        Assert.Throws<ArgumentException>(() => new ReservePreview(ReserveMovementKind.Release, Pounds(-1m), ten, ten));
        Assert.Throws<ArgumentException>(() => new ReservePreview(null, null, ten, new Money(1m, new Currency("EUR"))));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ReservePreview(null, null, ten, Pounds(11m)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ReservePreview(null, null, Pounds(-2m), Pounds(-1m)));
        Assert.Throws<ArgumentNullException>(() => new ReservePreview(null, null, null!, ten));
    }

    private static Claim Ac32Point8Claim() => Ac32Point8Builder(reserved: true).Build();

    /// <summary>
    /// AC-32.8: Indemnity reserve 3,000.00 (optional), net Confirmed Indemnity paid 1,800.00, a Requested Indemnity
    /// payment of net 500.00 and a Requested Expense payment of net 200.00. Floor of Indemnity = 2,300.00.
    /// </summary>
    private static ClaimBuilder Ac32Point8Builder(bool reserved)
    {
        var builder = Assigned(ClaimStatus.Approved);
        if (reserved)
        {
            builder.WithReserve(CostType.Indemnity, 3000.00m);
        }

        return builder
            .WithPayment(p => p.WithGross(1800.00m).WithStatus(PaymentStatus.Confirmed))
            .WithPayment(p => p.WithGross(500.00m))
            .WithPayment(p => p.WithCostType(CostType.Expense).WithGross(200.00m));
    }

    private static ClaimBuilder Assigned(ClaimStatus status) =>
        new ClaimBuilder().WithStatus(status).WithAssignee(Ada.UserId);

    private static CommandContext Ctx(Actor? assignee = null)
    {
        var builder = new CommandContextBuilder();
        return assignee is null ? builder.Build() : builder.WithAssignee(assignee).Build();
    }

    private static Money Pounds(decimal amount) => new(amount, Gbp);
}
