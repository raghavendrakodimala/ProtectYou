using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Domain.Tests.Support;

namespace ProtectYou.Domain.Tests.Claims;

/// <summary>
/// Simulated bank rejection (T2.09; LLD-3.2 P3 and the final-state row; LLD-2.2 "Payment commands: send, simulated
/// rejection, cancel" (A-T2.09); INV-31, INV-34; LLD-2.10 <c>PaymentFailed</c>; FR-65, FR-67; AC-39.x). Guards come in
/// the order role → closed → assignee → payment lookup → payment state; a refusal changes nothing; a rejection makes a
/// waiting payment <c>Failed</c> with the code <c>SimulatedRejection</c>, appends one state change row carrying the
/// event's audit event id, and frees its amount and excess by derivation; a retry may then link to it.
/// </summary>
public sealed class SimulateBankRejectionTests
{
    private static readonly Actor Ada = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a1"), "Ada Adjuster", Role.Adjuster);
    private static readonly Actor Ben = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a2"), "Ben Adjuster", Role.Adjuster);
    private static readonly Actor Max = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a3"), "Max Manager", Role.Manager);
    private static readonly Currency Sterling = new(PolicyTermsBuilder.DefaultCurrency);
    private static readonly MarketCode Uk = new(PolicyTermsBuilder.DefaultMarket);
    private static readonly Guid RepairerId = Guid.Parse("0197a000-0000-7000-8000-0000000000d1");

    [Fact]
    public void Rejection_fails_a_waiting_payment_with_one_state_change_row_and_version_plus_one()
    {
        var builder = Approved().WithPayment(p => ToRepairer(p));
        var claim = builder.Build();
        var ctx = Ctx();

        var result = claim.SimulateBankRejection(Ada, 1, ctx);

        Assert.True(result.IsSuccess);
        var evt = Assert.IsType<PaymentFailed>(result.Value);
        var payment = Assert.Single(claim.Payments);
        Assert.Equal(PaymentStatus.Failed, payment.Status);
        Assert.True(payment.IsFinal());
        Assert.Equal("SimulatedRejection", payment.FailureReason);
        Assert.Null(payment.Reference);
        Assert.Null(payment.ConfirmedAt);
        Assert.Null(payment.CancelReason);
        Assert.Equal(2, claim.Version);
        Assert.Equal(ClaimStatus.Approved, claim.Status);

        Assert.Equal(2, payment.History.Count);
        var change = payment.History[1];
        Assert.Equal(PaymentStatus.Requested, change.From);
        Assert.Equal(PaymentStatus.Failed, change.To);
        Assert.Equal(Ada.UserId, change.ActorId);
        Assert.Equal(ctx.Now, change.OccurredAt);
        Assert.Null(change.Reason);
        Assert.Null(change.Reference);
        Assert.Equal(evt.AuditEventId, change.AuditEventId);
        Assert.Equal(7, evt.AuditEventId.Version);
    }

    [Fact]
    public void PaymentFailed_carries_the_summary_and_links_the_payment_with_no_letter()
    {
        // LLD-2.10 PaymentFailed: payment number, status, reason code SimulatedRejection; no reason; link: the payment.
        var claim = Approved().WithPayment(p => ToRepairer(p)).Build();

        var evt = claim.SimulateBankRejection(Ada, 1, Ctx()).Value;

        Assert.Equal(AuditEventType.PaymentFailed, evt.Type);
        Assert.Null(evt.StatusBefore);
        Assert.Null(evt.StatusAfter);
        Assert.Null(evt.Reason);
        Assert.Null(evt.Letter);
        Assert.Equal(LinkedEntityType.Payment, evt.Link!.EntityType);
        Assert.Equal(claim.Payments[0].Id, evt.Link.EntityId);
        Assert.Empty(evt.Summary.Changes);
        Assert.Equal(3, evt.Summary.Facts.Count);
        Assert.Equal("1", evt.Summary.Facts[AuditFields.PaymentNumber]);
        Assert.Equal("Failed", evt.Summary.Facts[AuditFields.PaymentStatus]);
        Assert.Equal("SimulatedRejection", evt.Summary.Facts[AuditFields.FailureReason]);
    }

    [Fact]
    public void Failed_payment_frees_its_amount_and_its_excess()
    {
        // P3, DOM-91: amount and excess freed by derivation.
        var builder = Approved().WithPayment(p => ToRepairer(p));
        var claim = builder.Build();
        var before = claim.Financials(builder.Terms);
        Assert.Equal(Gbp(1000.00m), before.Indemnity.Waiting);
        Assert.Equal(Gbp(0.00m), before.RemainingExcess);

        Assert.True(claim.SimulateBankRejection(Ada, 1, Ctx()).IsSuccess);

        var after = claim.Financials(builder.Terms);
        Assert.Equal(Gbp(0.00m), after.Indemnity.Waiting);
        Assert.Equal(Gbp(0.00m), after.Indemnity.Paid);
        Assert.Equal(Gbp(3000.00m), after.Indemnity.AvailableToPay);
        Assert.Equal(Gbp(500.00m), after.RemainingExcess);
        Assert.Null(after.ExcessNotYetDeducted);
    }

    [Fact]
    public void Failed_payment_can_be_retried_and_the_retry_takes_the_excess_again()
    {
        // SQ-04 alternative path; INV-30.
        var builder = Approved().WithPayment(p => ToRepairer(p));
        var claim = builder.Build();
        Assert.True(claim.SimulateBankRejection(Ada, 1, Ctx()).IsSuccess);

        var retry = new PaymentInstruction(CostType.Indemnity, PayeeType.Repairer, RepairerId, null, "1500.00", 1);
        var result = claim.RequestPayment(Ada, retry, new PayeeInfo(PayeeType.Repairer, RepairerId, Uk, null), builder.Terms, Ctx());

        Assert.True(result.IsSuccess);
        Assert.Equal(claim.Payments[0].Id, claim.Payments[1].RetryOfPaymentId);
        Assert.Equal(Gbp(500.00m), claim.Payments[1].ExcessApplied);
    }

    // ---- INV-31: final states never change; a repeat is not an LD-09 case ----

    [Theory]
    [InlineData(PaymentStatus.Confirmed)]
    [InlineData(PaymentStatus.Failed)]
    [InlineData(PaymentStatus.Cancelled)]
    public void Rejection_of_a_final_payment_is_refused_with_the_Final_variant(PaymentStatus status)
    {
        var error = AssertRefused(Approved().WithPayment(p => ToRepairer(p).WithStatus(status)), Ada, 1, Ctx(), "PAYMENT_INVALID_TRANSITION");

        Assert.Equal("Final", error.Variant);
        var arg = Assert.Single(error.Args);
        Assert.Equal("paymentStatus", arg.Name);
        Assert.Equal(status, arg.Value);
    }

    [Fact]
    public void Second_rejection_after_a_rejection_is_refused()
    {
        var claim = Approved().WithPayment(p => ToRepairer(p)).Build();
        Assert.True(claim.SimulateBankRejection(Ada, 1, Ctx()).IsSuccess);

        var repeat = claim.SimulateBankRejection(Ada, 1, Ctx());

        Assert.False(repeat.IsSuccess);
        Assert.Equal("PAYMENT_INVALID_TRANSITION", repeat.Error.Code);
        Assert.Equal(2, claim.Version);
        Assert.Equal(2, claim.Payments[0].History.Count);
    }

    // ---- Guard order ----

    [Fact]
    public void Every_refusal_comes_in_order()
    {
        // Payment 1 is Confirmed; payment 9 does not exist.
        ClaimBuilder AllBad() => Approved().WithPayment(p => ToRepairer(p).WithStatus(PaymentStatus.Confirmed));

        AssertRefused(AllBad().WithStatus(ClaimStatus.Closed).WithAssignee(Ben.UserId), Max, 9, Ctx(Ben), "ROLE_NOT_PERMITTED");
        AssertRefused(AllBad().WithStatus(ClaimStatus.Closed).WithAssignee(Ben.UserId), Ada, 9, Ctx(Ben), "CLAIM_CLOSED");
        AssertRefused(AllBad().WithAssignee(Ben.UserId), Ada, 9, Ctx(Ben), "NOT_ASSIGNEE");
        AssertRefused(AllBad(), Ada, 9, Ctx(), "PAYMENT_NOT_FOUND");
        AssertRefused(AllBad(), Ada, 1, Ctx(), "PAYMENT_INVALID_TRANSITION");
    }

    [Fact]
    public void Unknown_payment_number_is_refused_naming_the_number()
    {
        var error = AssertRefused(Approved().WithPayment(p => ToRepairer(p)), Ada, 4, Ctx(), "PAYMENT_NOT_FOUND");

        Assert.Equal(4L, Assert.Single(error.Args).Value);
    }

    [Fact]
    public void Missing_arguments_are_programming_errors()
    {
        var claim = Approved().WithPayment(p => ToRepairer(p)).Build();

        Assert.Throws<ArgumentNullException>(() => claim.SimulateBankRejection(null!, 1, Ctx()));
        Assert.Throws<ArgumentNullException>(() => claim.SimulateBankRejection(Ada, 1, null!));
        Assert.Equal(1, claim.Version);
        Assert.Equal(PaymentStatus.Requested, claim.Payments[0].Status);
    }

    // ---- Helpers ----

    private static ClaimBuilder Approved() =>
        new ClaimBuilder(new PolicyTermsBuilder().WithExcess(500.00m).Build())
            .WithStatus(ClaimStatus.Approved)
            .WithAssignee(Ada.UserId)
            .WithReserve(CostType.Indemnity, 3000.00m);

    /// <summary>An Indemnity payment to the repairer: gross 1500.00, excess 500.00, net 1000.00.</summary>
    private static PaymentBuilder ToRepairer(PaymentBuilder p) =>
        p.WithPayee(PayeeType.Repairer, RepairerId).WithGross(1500.00m).WithExcessApplied(500.00m);

    private static Money Gbp(decimal amount) => new(amount, Sterling);

    private static CommandContext Ctx() => Ctx(Ada);

    private static CommandContext Ctx(Actor assignee) => new CommandContextBuilder().WithAssignee(assignee).Build();

    /// <summary>Asserts the rejection is refused with <paramref name="code"/> and nothing changes.</summary>
    private static DomainError AssertRefused(ClaimBuilder builder, Actor actor, int paymentNumber, CommandContext ctx, string code)
    {
        var claim = builder.Build();
        var before = claim.Financials(builder.Terms);
        var statuses = claim.Payments.Select(p => p.Status).ToArray();

        var result = claim.SimulateBankRejection(actor, paymentNumber, ctx);

        Assert.False(result.IsSuccess);
        Assert.Equal(code, result.Error.Code);
        Assert.Equal(1, claim.Version);
        Assert.Equal(statuses, claim.Payments.Select(p => p.Status).ToArray());
        Assert.Equal(before, claim.Financials(builder.Terms));
        return result.Error;
    }
}
