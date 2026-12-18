using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Policy;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Domain.Tests.Support;

namespace ProtectYou.Domain.Tests.Claims;

/// <summary>
/// Stretch 2 acceptance criteria that QA found untested (AC-67.5, AC-67.7, AC-67.8, AC-67.9). Each test names its AC.
/// The threshold is GBP 5,000.00 (the demo value).
/// </summary>
public sealed class PaymentApprovalCoverageTests
{
    private const decimal Threshold = 5000.00m;
    private const string Reason = "Ada is on leave until next month";
    private const string ReserveReason = "Reserve revised after the estimate";

    private static readonly Actor Ada = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a1"), "Ada Adjuster", Role.Adjuster);
    private static readonly Actor Ben = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a2"), "Ben Adjuster", Role.Adjuster);
    private static readonly Currency Sterling = new(PolicyTermsBuilder.DefaultCurrency);
    private static readonly Guid RepairerId = Guid.Parse("0197a000-0000-7000-8000-0000000000d1");

    [Fact]
    public void AC_67_5_an_authorised_payment_reduces_available_to_pay_and_the_reserve_cannot_go_below_it()
    {
        var builder = ApprovedWithReserve(8000.00m).WithPayment(Authorised(6500.00m, 500.00m));
        var claim = builder.Build();

        Assert.Equal(Gbp(2000.00m), claim.Financials(builder.Terms).Indemnity.AvailableToPay);

        var refused = claim.SetReserve(Ada, CostType.Indemnity, "5999.99", ReserveReason, Ctx(Ada));

        Assert.Equal("RESERVE_BELOW_FLOOR", refused.Error.Code);
        Assert.Equal(Gbp(6000.00m), refused.Error.Details["floor"]);
        Assert.Equal(Gbp(8000.00m), claim.Financials(builder.Terms).Indemnity.Reserve);
    }

    [Fact]
    public void AC_67_5_a_reserve_exactly_at_the_authorised_amount_is_accepted()
    {
        var claim = ApprovedWithReserve(8000.00m).WithPayment(Authorised(6500.00m, 500.00m)).Build();

        Assert.True(claim.SetReserve(Ada, CostType.Indemnity, "6000.00", ReserveReason, Ctx(Ada)).IsSuccess);
    }

    [Fact]
    public void AC_67_7_take_over_keeps_the_authorised_and_the_awaiting_payments_in_their_states()
    {
        var builder = ApprovedWithReserve(20000.00m)
            .WithPayment(Authorised(6500.00m, 500.00m))
            .WithPayment(p => p.WithPayee(PayeeType.Repairer, RepairerId).WithGross(7000.00m).WithExcessApplied(0.00m).RequiringApproval());
        var claim = builder.Build();

        var result = claim.TakeOver(Ben, Reason, Ctx(Ada));

        Assert.True(result.IsSuccess);
        Assert.Equal(Ben.UserId, claim.AssigneeId);
        Assert.Equal(PaymentStatus.Authorised, claim.Payments[0].Status);
        Assert.True(claim.Payments[0].RequiresApproval);
        Assert.Equal(PaymentStatus.Requested, claim.Payments[1].Status);
        Assert.True(claim.Payments[1].IsAwaitingApproval());
    }

    [Fact]
    public void AC_67_7_after_take_over_the_new_assignee_sends_the_approved_payment_and_the_former_one_cannot_send_or_cancel()
    {
        var builder = ApprovedWithReserve(20000.00m)
            .WithPayment(Authorised(6500.00m, 500.00m))
            .WithPayment(p => p.WithPayee(PayeeType.Repairer, RepairerId).WithGross(7000.00m).WithExcessApplied(0.00m).RequiringApproval());
        var claim = builder.Build();
        Assert.True(claim.TakeOver(Ben, Reason, Ctx(Ada)).IsSuccess);

        Assert.Equal("NOT_ASSIGNEE", claim.SendPayment(Ada, 1, "SIM-1", null, builder.Terms, Ctx(Ben)).Error.Code);
        Assert.Equal("NOT_ASSIGNEE", claim.CancelPayment(Ada, 1, "Raised in error by the adjuster", Ctx(Ben)).Error.Code);
        Assert.Equal("NOT_ASSIGNEE", claim.CancelPayment(Ada, 2, "Raised in error by the adjuster", Ctx(Ben)).Error.Code);
        Assert.Equal(PaymentStatus.Authorised, claim.Payments[0].Status);
        Assert.Equal(PaymentStatus.Requested, claim.Payments[1].Status);

        var sent = claim.SendPayment(Ben, 1, "SIM-UK-MOT-000001-1", "Northside Motors", builder.Terms, Ctx(Ben));

        Assert.True(sent.IsSuccess);
        Assert.Equal(PaymentStatus.Confirmed, claim.Payments[0].Status);
    }

    [Fact]
    public void AC_67_8_sending_an_authorised_payment_checks_available_to_pay_again_and_refuses_when_the_net_exceeds_it()
    {
        // Reserve 5,000.00 against an Authorised net of 6,000.00: approval never overrides the available-to-pay check (EC-07).
        var builder = ApprovedWithReserve(5000.00m).WithPayment(Authorised(6500.00m, 500.00m));
        var claim = builder.Build();
        var version = claim.Version;

        var result = claim.SendPayment(Ada, 1, "SIM-1", null, builder.Terms, Ctx(Ada));

        Assert.False(result.IsSuccess);
        Assert.Equal("PAYMENT_EXCEEDS_OUTSTANDING", result.Error.Code);
        Assert.Equal(Gbp(5000.00m), result.Error.Details["availableToPay"]);
        Assert.Equal(PaymentStatus.Authorised, claim.Payments[0].Status);
        Assert.Equal(version, claim.Version);
    }

    [Fact]
    public void AC_67_8_sending_an_authorised_payment_within_available_to_pay_succeeds()
    {
        var builder = ApprovedWithReserve(6000.00m).WithPayment(Authorised(6500.00m, 500.00m));
        var claim = builder.Build();

        Assert.True(claim.SendPayment(Ada, 1, "SIM-1", "Northside Motors", builder.Terms, Ctx(Ada)).IsSuccess);
        Assert.Equal(PaymentStatus.Confirmed, claim.Payments[0].Status);
    }

    [Fact]
    public void AC_67_9_a_rejected_payment_stays_rejected_through_close_and_reopen_and_a_new_request_meets_the_threshold()
    {
        var builder = ApprovedWithReserve(20000.00m)
            .WithPayment(p => p.WithPayee(PayeeType.Repairer, RepairerId).WithGross(6500.00m).WithExcessApplied(500.00m).RequiringApproval());
        var claim = builder.Build();
        Assert.True(claim.RejectPayment(Max, 1, "Invoice not itemised; resubmit with a breakdown", Ctx(Ada)).IsSuccess);
        var before = claim.Payments[0];
        var history = before.History.Count;

        var closed = claim.Close(Ada, new CloseRequest(ClosureOutcome.Withdrawn, null, null, "Claimant phoned to withdraw the claim", null), builder.Terms, null, Ctx(Ada));
        Assert.True(closed.IsSuccess);
        Assert.True(claim.Reopen(Ada, "Late invoice received from the repairer", Ctx(null)).IsSuccess);

        var rejected = Assert.Single(claim.Payments);
        Assert.Same(before, rejected);
        Assert.Equal(PaymentStatus.Rejected, rejected.Status);
        Assert.Equal(history, rejected.History.Count);
        Assert.Equal(Gbp(6000.00m), rejected.Net);

        // Paying again needs a new request, checked against the threshold like any other (a reopened claim needs its reserve set and approval again first).
        Assert.True(claim.SetReserve(Ada, CostType.Indemnity, "20000.00", ReserveReason, Ctx(Ada)).IsSuccess);
        var approved = claim.Approve(Ada, builder.Terms, null, Ctx(Ada));
        Assert.True(approved.IsSuccess, approved.IsSuccess ? string.Empty : approved.Error.Code);
        var again = claim.RequestPayment(
            Ada,
            new PaymentInstruction(CostType.Indemnity, PayeeType.Repairer, RepairerId, null, "5500.00", null),
            new PayeeInfo(PayeeType.Repairer, RepairerId, new MarketCode(PolicyTermsBuilder.DefaultMarket), null),
            builder.Terms,
            Ctx(Ada));
        Assert.True(again.IsSuccess, again.IsSuccess ? string.Empty : again.Error.Code);
        Assert.Equal(2, claim.Payments.Count);
        Assert.True(claim.Payments[1].RequiresApproval);
        Assert.Equal(PaymentStatus.Rejected, claim.Payments[0].Status);
    }

    private static readonly Actor Max = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a3"), "Max Manager", Role.Manager);

    private static Action<PaymentBuilder> Authorised(decimal gross, decimal excess) =>
        p => p.WithPayee(PayeeType.Repairer, RepairerId).WithGross(gross).WithExcessApplied(excess)
            .WithStatus(PaymentStatus.Authorised).RequiringApproval();

    private static ClaimBuilder ApprovedWithReserve(decimal reserve) =>
        new ClaimBuilder(new PolicyTermsBuilder().WithExcess(500.00m).Build())
            .WithStatus(ClaimStatus.Approved)
            .WithAssignee(Ada.UserId)
            .WithReserve(CostType.Indemnity, reserve);

    private static Money Gbp(decimal amount) => new(amount, Sterling);

    private static CommandContext Ctx(Actor? assignee)
    {
        var builder = new CommandContextBuilder().WithApprovalThreshold(Threshold);
        return (assignee is null ? builder : builder.WithAssignee(assignee)).Build();
    }
}
