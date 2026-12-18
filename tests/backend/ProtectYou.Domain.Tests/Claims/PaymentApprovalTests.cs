using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Policy;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Domain.Tests.Support;

namespace ProtectYou.Domain.Tests.Claims;

/// <summary>
/// Stretch 2, payment approval (TS2.02; LLD-3.2 P1, P5–P9; INV-43, INV-44, INV-45; LLD-2.10 <c>PaymentAuthorised</c>,
/// <c>PaymentRejected</c>; FR-139…FR-141; AC-66.x, AC-67.x; EC-54…EC-58). The threshold is GBP 5,000.00 (the demo value).
/// </summary>
public sealed class PaymentApprovalTests
{
    private const decimal Threshold = 5000.00m;
    private const string Reason = "Invoice not itemised; resubmit with a breakdown";

    private static readonly Actor Ada = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a1"), "Ada Adjuster", Role.Adjuster);
    private static readonly Actor Ben = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a2"), "Ben Adjuster", Role.Adjuster);
    private static readonly Actor Max = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a3"), "Max Manager", Role.Manager);
    private static readonly Currency Sterling = new(PolicyTermsBuilder.DefaultCurrency);
    private static readonly MarketCode Uk = new(PolicyTermsBuilder.DefaultMarket);
    private static readonly Guid RepairerId = Guid.Parse("0197a000-0000-7000-8000-0000000000d1");

    // ---- INV-43: PaymentApprovalPolicy ----

    [Fact]
    public void Net_below_the_threshold_and_a_small_claim_total_needs_no_approval()
    {
        var claim = Approved().Build();

        var need = PaymentApprovalPolicy.Evaluate(claim, Gbp(4999.99m), Ctx().Defaults);

        Assert.False(need.Required);
        Assert.Null(need.Trigger);
        Assert.Equal(Gbp(Threshold), need.Threshold);
    }

    [Fact]
    public void Net_at_the_threshold_needs_approval_by_payment_amount()
    {
        var claim = Approved().Build();

        var need = PaymentApprovalPolicy.Evaluate(claim, Gbp(Threshold), Ctx().Defaults);

        Assert.True(need.Required);
        Assert.Equal(ApprovalTrigger.PaymentAmount, need.Trigger);
        Assert.Equal(Gbp(Threshold), need.Threshold);
    }

    [Fact]
    public void Split_payments_that_together_reach_the_threshold_need_approval_by_claim_total()
    {
        // EC-58: Confirmed 2,000 + Authorised 1,500 + Requested 1,000, then 500 more reaches 5,000.
        var claim = Approved()
            .WithPayment(p => p.WithGross(2000.00m).WithStatus(PaymentStatus.Confirmed))
            .WithPayment(p => p.WithGross(1500.00m).WithStatus(PaymentStatus.Authorised).RequiringApproval(ApprovalTrigger.ClaimTotal))
            .WithPayment(p => p.WithGross(1000.00m))
            .Build();

        var need = PaymentApprovalPolicy.Evaluate(claim, Gbp(500.00m), Ctx().Defaults);

        Assert.True(need.Required);
        Assert.Equal(ApprovalTrigger.ClaimTotal, need.Trigger);
    }

    [Fact]
    public void Failed_cancelled_and_rejected_payments_do_not_count_towards_the_claim_total()
    {
        var claim = Approved()
            .WithPayment(p => p.WithGross(2000.00m).WithStatus(PaymentStatus.Failed))
            .WithPayment(p => p.WithGross(2000.00m).WithStatus(PaymentStatus.Cancelled))
            .WithPayment(p => p.WithGross(2000.00m).WithStatus(PaymentStatus.Rejected).RequiringApproval())
            .Build();

        var need = PaymentApprovalPolicy.Evaluate(claim, Gbp(1000.00m), Ctx().Defaults);

        Assert.False(need.Required);
    }

    [Fact]
    public void Both_cost_types_count_towards_the_claim_total()
    {
        var claim = Approved()
            .WithPayment(p => p.WithCostType(CostType.Expense).WithPayee(PayeeType.Vendor, Guid.NewGuid()).WithGross(4500.00m).WithStatus(PaymentStatus.Confirmed))
            .Build();

        Assert.Equal(ApprovalTrigger.ClaimTotal, PaymentApprovalPolicy.Evaluate(claim, Gbp(500.00m), Ctx().Defaults).Trigger);
    }

    [Fact]
    public void Without_a_threshold_for_the_currency_nothing_needs_approval()
    {
        var claim = Approved().Build();
        var noThresholds = CommandContextBuilder.DefaultSnapshot();

        var need = PaymentApprovalPolicy.Evaluate(claim, Gbp(1_000_000.00m), noThresholds);

        Assert.Equal(ApprovalNeed.None, need);
    }

    // ---- P1: the request keeps the decision ----

    [Fact]
    public void A_request_at_the_threshold_is_recorded_awaiting_approval_with_its_trigger_and_audit_facts()
    {
        var builder = Approved();
        var claim = builder.Build();

        var result = claim.RequestPayment(Ada, Indemnity("5500.00"), Repairer(), builder.Terms, Ctx());

        Assert.True(result.IsSuccess);
        var payment = Assert.Single(claim.Payments);
        Assert.Equal(PaymentStatus.Requested, payment.Status);
        Assert.True(payment.RequiresApproval);
        Assert.Equal(ApprovalTrigger.PaymentAmount, payment.ApprovalTrigger);
        Assert.True(payment.IsAwaitingApproval());
        Assert.True(payment.IsWaiting());
        var facts = result.Value.Summary.Facts;
        Assert.Equal("true", facts[AuditFields.RequiresApproval]);
        Assert.Equal("PaymentAmount", facts[AuditFields.Trigger]);
    }

    [Fact]
    public void The_preview_and_the_request_agree_on_the_approval_need()
    {
        var builder = Approved();
        var claim = builder.Build();

        var preview = claim.PreviewPayment(Ada, Indemnity("5500.00"), Repairer(), builder.Terms, Ctx()).Value;

        Assert.True(preview.RequiresApproval);
        Assert.Equal(Gbp(Threshold), preview.ApprovalThreshold);
        Assert.Equal(ApprovalTrigger.PaymentAmount, preview.ApprovalTrigger);
        Assert.Empty(claim.Payments);
    }

    [Fact]
    public void A_request_below_the_threshold_needs_no_approval_and_adds_no_approval_facts()
    {
        var builder = Approved();
        var claim = builder.Build();

        var result = claim.RequestPayment(Ada, Indemnity("1500.00"), Repairer(), builder.Terms, Ctx());

        var payment = Assert.Single(claim.Payments);
        Assert.False(payment.RequiresApproval);
        Assert.Null(payment.ApprovalTrigger);
        Assert.False(payment.IsAwaitingApproval());
        Assert.DoesNotContain(AuditFields.RequiresApproval, result.Value.Summary.Facts.Keys);
        Assert.DoesNotContain(AuditFields.Trigger, result.Value.Summary.Facts.Keys);
    }

    // ---- INV-45: send and bank rejection are refused while awaiting approval; cancel is allowed ----

    [Fact]
    public void Send_on_a_payment_awaiting_approval_is_refused_and_changes_nothing()
    {
        var claim = AwaitingApproval().Build();

        var result = claim.SendPayment(Ada, 1, "SIM-1", null, PolicyTerms(), Ctx());

        Assert.False(result.IsSuccess);
        Assert.Equal("APPROVAL_REQUIRED", result.Error.Code);
        Assert.Equal(1, claim.Version);
        Assert.Equal(PaymentStatus.Requested, claim.Payments[0].Status);
    }

    [Fact]
    public void Simulated_rejection_on_a_payment_awaiting_approval_is_refused()
    {
        var claim = AwaitingApproval().Build();

        var result = claim.SimulateBankRejection(Ada, 1, Ctx());

        Assert.Equal("APPROVAL_REQUIRED", result.Error.Code);
        Assert.Equal(1, claim.Version);
    }

    [Fact]
    public void Cancel_is_allowed_on_a_payment_awaiting_approval_and_frees_its_commitment()
    {
        var builder = AwaitingApproval();
        var claim = builder.Build();

        var result = claim.CancelPayment(Ada, 1, "Raised in error by the adjuster", Ctx());

        Assert.True(result.IsSuccess);
        Assert.Equal(PaymentStatus.Cancelled, claim.Payments[0].Status);
        Assert.Equal(Gbp(0.00m), claim.Financials(builder.Terms).Indemnity.Waiting);
    }

    // ---- P5: approve ----

    [Fact]
    public void Approve_authorises_the_payment_and_records_approver_threshold_and_amount()
    {
        var claim = AwaitingApproval().Build();
        var ctx = Ctx();

        var result = claim.ApprovePayment(Max, 1, ctx);

        Assert.True(result.IsSuccess);
        var evt = Assert.IsType<PaymentAuthorised>(result.Value);
        var payment = claim.Payments[0];
        Assert.Equal(PaymentStatus.Authorised, payment.Status);
        Assert.False(payment.IsAwaitingApproval());
        Assert.True(payment.IsWaiting());
        Assert.False(payment.IsFinal());
        Assert.Equal(2, claim.Version);
        var change = payment.History[^1];
        Assert.Equal(PaymentStatus.Requested, change.From);
        Assert.Equal(PaymentStatus.Authorised, change.To);
        Assert.Equal(Max.UserId, change.ActorId);
        Assert.Equal(Gbp(Threshold), change.ThresholdInForce);
        Assert.Equal(payment.Net, change.AmountAtDecision);
        Assert.Equal(evt.AuditEventId, change.AuditEventId);
        Assert.Equal(AuditEventType.PaymentAuthorised, evt.Type);
        Assert.Null(evt.Reason);
        Assert.Equal(LinkedEntityType.Payment, evt.Link!.EntityType);
        Assert.Equal(Max.UserId.ToString("D"), evt.Summary.Facts[AuditFields.Approver]);
        Assert.Equal("Authorised", evt.Summary.Facts[AuditFields.PaymentStatus]);
        Assert.Contains(evt.Summary.Changes, c => c.Field == AuditFields.Threshold && c.Before is null && c.After == "GBP 5000.00");
        Assert.Contains(evt.Summary.Changes, c => c.Field == AuditFields.AmountAtDecision && c.Before is null && c.After == "GBP 6000.00");
    }

    [Fact]
    public void The_threshold_in_force_is_the_one_at_the_decision_not_at_the_request()
    {
        // AC-66.12: the business later changes the threshold; the approval keeps the figure of its own moment.
        var claim = AwaitingApproval().Build();
        var laterCtx = new CommandContextBuilder().WithApprovalThreshold(8000.00m).WithAssignee(Ada).Build();

        Assert.True(claim.ApprovePayment(Max, 1, laterCtx).IsSuccess);

        Assert.Equal(Gbp(8000.00m), claim.Payments[0].History[^1].ThresholdInForce);
    }

    [Fact]
    public void An_authorised_payment_can_be_sent_failed_or_cancelled_by_the_assignee()
    {
        var builder = AwaitingApproval();
        var claim = builder.Build();
        Assert.True(claim.ApprovePayment(Max, 1, Ctx()).IsSuccess);

        var sent = claim.SendPayment(Ada, 1, "SIM-UK-MOT-000001-1", "Northside Motors", builder.Terms, Ctx());

        Assert.True(sent.IsSuccess);
        Assert.Equal(PaymentStatus.Confirmed, claim.Payments[0].Status);
    }

    [Theory]
    [InlineData("fail")]
    [InlineData("cancel")]
    public void An_authorised_payment_can_also_fail_or_be_cancelled(string step)
    {
        var claim = AwaitingApproval().Build();
        Assert.True(claim.ApprovePayment(Max, 1, Ctx()).IsSuccess);

        var ok = step == "fail"
            ? claim.SimulateBankRejection(Ada, 1, Ctx()).IsSuccess
            : claim.CancelPayment(Ada, 1, "Raised in error by the adjuster", Ctx()).IsSuccess;

        Assert.True(ok);
        Assert.True(claim.Payments[0].IsFinal());
    }

    [Fact]
    public void An_authorised_payment_counts_as_waiting_and_keeps_its_excess()
    {
        var builder = AwaitingApproval();
        var claim = builder.Build();
        Assert.True(claim.ApprovePayment(Max, 1, Ctx()).IsSuccess);

        var financials = claim.Financials(builder.Terms);

        Assert.Equal(Gbp(6000.00m), financials.Indemnity.Waiting);
        Assert.Equal(Gbp(0.00m), financials.RemainingExcess);
        Assert.Equal(Gbp(14000.00m), financials.Indemnity.AvailableToPay);
    }

    [Fact]
    public void Approve_by_an_adjuster_is_not_permitted()
    {
        var claim = AwaitingApproval().Build();

        var result = claim.ApprovePayment(Ada, 1, Ctx());

        Assert.Equal("NOT_PERMITTED_TO_APPROVE", result.Error.Code);
        Assert.Equal(PaymentStatus.Requested, claim.Payments[0].Status);
        Assert.Equal(1, claim.Version);
    }

    [Fact]
    public void Approve_on_a_closed_claim_is_refused()
    {
        var claim = AwaitingApproval().WithStatus(ClaimStatus.Closed).Build();

        Assert.Equal("CLAIM_CLOSED", claim.ApprovePayment(Max, 1, Ctx()).Error.Code);
    }

    [Fact]
    public void Approve_of_an_unknown_payment_is_not_found()
    {
        var claim = AwaitingApproval().Build();

        Assert.Equal("PAYMENT_NOT_FOUND", claim.ApprovePayment(Max, 9, Ctx()).Error.Code);
    }

    [Theory]
    [InlineData(PaymentStatus.Authorised)]
    [InlineData(PaymentStatus.Rejected)]
    [InlineData(PaymentStatus.Confirmed)]
    [InlineData(PaymentStatus.Cancelled)]
    [InlineData(PaymentStatus.Failed)]
    public void Approve_or_reject_of_a_payment_not_awaiting_approval_is_refused(PaymentStatus status)
    {
        var claim = Approved().WithPayment(p => p.WithGross(6500.00m).WithExcessApplied(500.00m).WithStatus(status).RequiringApproval()).Build();

        Assert.Equal("PAYMENT_NOT_AWAITING_APPROVAL", claim.ApprovePayment(Max, 1, Ctx()).Error.Code);
        Assert.Equal("PAYMENT_NOT_AWAITING_APPROVAL", claim.RejectPayment(Max, 1, Reason, Ctx()).Error.Code);
        Assert.Equal(1, claim.Version);
    }

    [Fact]
    public void Approve_of_a_payment_below_the_threshold_is_refused()
    {
        var claim = Approved().WithPayment(p => p.WithGross(1500.00m).WithExcessApplied(500.00m)).Build();

        Assert.Equal("PAYMENT_NOT_AWAITING_APPROVAL", claim.ApprovePayment(Max, 1, Ctx()).Error.Code);
    }

    // ---- P6: reject ----

    [Fact]
    public void Reject_makes_the_payment_rejected_and_final_and_frees_amount_and_excess()
    {
        var builder = AwaitingApproval();
        var claim = builder.Build();

        var result = claim.RejectPayment(Max, 1, Reason, Ctx());

        Assert.True(result.IsSuccess);
        var evt = Assert.IsType<PaymentRejected>(result.Value);
        var payment = claim.Payments[0];
        Assert.Equal(PaymentStatus.Rejected, payment.Status);
        Assert.True(payment.IsFinal());
        Assert.False(payment.IsWaiting());
        Assert.Equal(2, claim.Version);
        var change = payment.History[^1];
        Assert.Equal(Reason, change.Reason);
        Assert.Equal(Max.UserId, change.ActorId);
        Assert.Equal(Gbp(Threshold), change.ThresholdInForce);
        Assert.Equal(Gbp(6000.00m), change.AmountAtDecision);
        Assert.Equal(evt.AuditEventId, change.AuditEventId);
        Assert.Equal(Reason, evt.Reason);
        Assert.Equal(AuditEventType.PaymentRejected, evt.Type);
        var financials = claim.Financials(builder.Terms);
        Assert.Equal(Gbp(0.00m), financials.Indemnity.Waiting);
        Assert.Equal(Gbp(500.00m), financials.RemainingExcess);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("too short")]
    public void Reject_without_a_valid_reason_is_refused_with_the_reject_code(string? reason)
    {
        var claim = AwaitingApproval().Build();

        var result = claim.RejectPayment(Max, 1, reason, Ctx());

        Assert.Equal("REJECT_REASON_REQUIRED", result.Error.Code);
        Assert.Equal(PaymentStatus.Requested, claim.Payments[0].Status);
        Assert.Equal(1, claim.Version);
    }

    [Fact]
    public void Reject_by_an_adjuster_is_not_permitted_before_the_reason_is_looked_at()
    {
        var claim = AwaitingApproval().Build();

        Assert.Equal("NOT_PERMITTED_TO_APPROVE", claim.RejectPayment(Ben, 1, "short", Ctx()).Error.Code);
    }

    [Fact]
    public void Reject_reads_the_reason_before_the_payment_state()
    {
        var claim = Approved().WithPayment(p => p.WithGross(6500.00m).WithExcessApplied(500.00m).WithStatus(PaymentStatus.Authorised).RequiringApproval()).Build();

        Assert.Equal("REJECT_REASON_REQUIRED", claim.RejectPayment(Max, 1, "short", Ctx()).Error.Code);
    }

    // ---- LLD-2.6: allowed actions ----

    [Fact]
    public void Allowed_payment_actions_follow_the_approval_state_and_the_role()
    {
        var claim = Approved()
            .WithPayment(p => p.WithGross(6500.00m).WithExcessApplied(500.00m).RequiringApproval())
            .WithPayment(p => p.WithGross(6500.00m).WithExcessApplied(500.00m).WithStatus(PaymentStatus.Authorised).RequiringApproval())
            .WithPayment(p => p.WithGross(1000.00m))
            .Build();
        var awaiting = claim.Payments[0];
        var authorised = claim.Payments[1];
        var plain = claim.Payments[2];

        Assert.Equal([PaymentAction.Cancel], AllowedActionsPolicy.ForPayment(claim, awaiting, Ada).ToArray());
        Assert.Equal(
            new[] { PaymentAction.Approve, PaymentAction.Reject }.Order(),
            AllowedActionsPolicy.ForPayment(claim, awaiting, Max).Order());
        Assert.Empty(AllowedActionsPolicy.ForPayment(claim, authorised, Max));
        Assert.Contains(PaymentAction.Send, AllowedActionsPolicy.ForPayment(claim, authorised, Ada));
        Assert.Contains(PaymentAction.Cancel, AllowedActionsPolicy.ForPayment(claim, authorised, Ada));
        Assert.Contains(PaymentAction.Send, AllowedActionsPolicy.ForPayment(claim, plain, Ada));
        Assert.Empty(AllowedActionsPolicy.ForPayment(claim, plain, Max));
        Assert.Empty(AllowedActionsPolicy.ForPayment(claim, awaiting, Ben));
    }

    // ---- Close and the other waiting guards read IsWaiting, so approval states block them ----

    [Theory]
    [InlineData(PaymentStatus.Requested)]
    [InlineData(PaymentStatus.Authorised)]
    public void A_payment_awaiting_approval_or_authorised_blocks_back_to_assessment(PaymentStatus status)
    {
        var claim = Approved().WithPayment(p => p.WithGross(6500.00m).WithExcessApplied(500.00m).WithStatus(status).RequiringApproval()).Build();

        Assert.Equal("PAYMENT_PENDING", claim.BackToAssessment(Ada, "Need to revisit the assessment", Ctx()).Error.Code);
    }

    // ---- ExcessNotYetDeducted (HLD-6.8): awaiting approval and Authorised count as waiting ----

    [Theory]
    [InlineData(PaymentStatus.Requested)]
    [InlineData(PaymentStatus.Authorised)]
    public void Excess_taken_by_a_payment_awaiting_approval_or_authorised_shows_no_warning(PaymentStatus status)
    {
        var builder = Approved().WithPayment(p => p.WithGross(6500.00m).WithExcessApplied(500.00m).WithStatus(status).RequiringApproval());

        var financials = builder.Build().Financials(builder.Terms);

        Assert.Equal(Gbp(0.00m), financials.RemainingExcess);
        Assert.Null(financials.ExcessNotYetDeducted);
    }

    [Theory]
    [InlineData(PaymentStatus.Requested)]
    [InlineData(PaymentStatus.Authorised)]
    public void A_waiting_approval_payment_with_no_excess_shows_the_not_yet_deducted_warning(PaymentStatus status)
    {
        var builder = Approved().WithPayment(p => p.WithGross(6500.00m).WithExcessApplied(0.00m).WithStatus(status).RequiringApproval());

        var financials = builder.Build().Financials(builder.Terms);

        Assert.Equal(Gbp(500.00m), financials.ExcessNotYetDeducted);
    }

    [Fact]
    public void A_rejected_payment_gives_back_its_excess_and_shows_no_warning_without_another_payment()
    {
        var builder = Approved().WithPayment(p => p.WithGross(6500.00m).WithExcessApplied(500.00m).WithStatus(PaymentStatus.Rejected).RequiringApproval());

        var financials = builder.Build().Financials(builder.Terms);

        Assert.Equal(Gbp(500.00m), financials.RemainingExcess);
        Assert.Null(financials.ExcessNotYetDeducted);
    }

    // ---- Helpers ----

    /// <summary>An Approved claim (reserve GBP 20,000.00, excess GBP 500.00) assigned to Ada.</summary>
    private static ClaimBuilder Approved() =>
        new ClaimBuilder(new PolicyTermsBuilder().WithExcess(500.00m).Build())
            .WithStatus(ClaimStatus.Approved)
            .WithAssignee(Ada.UserId)
            .WithReserve(CostType.Indemnity, 20000.00m);

    /// <summary>Payment 1: Indemnity to the repairer, gross 6,500.00, excess 500.00, net 6,000.00, awaiting approval.</summary>
    private static ClaimBuilder AwaitingApproval() =>
        Approved().WithPayment(p => p
            .WithPayee(PayeeType.Repairer, RepairerId)
            .WithGross(6500.00m)
            .WithExcessApplied(500.00m)
            .RequiringApproval());

    private static PolicyTerms PolicyTerms() => new PolicyTermsBuilder().WithExcess(500.00m).Build();

    private static PaymentInstruction Indemnity(string gross) =>
        new(CostType.Indemnity, PayeeType.Repairer, RepairerId, null, gross, null);

    private static PayeeInfo Repairer() => new(PayeeType.Repairer, RepairerId, Uk, null);

    private static Money Gbp(decimal amount) => new(amount, Sterling);

    private static CommandContext Ctx() => new CommandContextBuilder().WithApprovalThreshold(Threshold).WithAssignee(Ada).Build();
}
