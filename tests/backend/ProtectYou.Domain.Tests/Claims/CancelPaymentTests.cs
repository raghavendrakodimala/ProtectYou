using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Domain.Tests.Support;

namespace ProtectYou.Domain.Tests.Claims;

/// <summary>
/// Cancel (T2.09; LLD-3.2 P4 and the final-state row; LLD-2.2 "Payment commands: send, simulated rejection, cancel"
/// (A-T2.09); INV-31, INV-32, INV-34, INV-36, LD-09; LLD-2.10 <c>PaymentCancelled</c>; FR-66; AC-40.x). Guards come in
/// the order role → closed → assignee → payment lookup → reason → payment state; a refusal changes nothing; a repeat
/// on a <c>Cancelled</c> payment returns no event and no version change; a cancel appends one state change row with
/// the reason and the event's audit event id, and frees the amount and excess by derivation. Also
/// <c>BackToAssessment</c> reading waiting through <c>Payment.IsWaiting()</c> after a cancel (batch O).
/// </summary>
public sealed class CancelPaymentTests
{
    private const string Reason = "Invoice was sent twice by the repairer";

    private static readonly Actor Ada = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a1"), "Ada Adjuster", Role.Adjuster);
    private static readonly Actor Ben = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a2"), "Ben Adjuster", Role.Adjuster);
    private static readonly Actor Max = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a3"), "Max Manager", Role.Manager);
    private static readonly Currency Sterling = new(PolicyTermsBuilder.DefaultCurrency);
    private static readonly Guid RepairerId = Guid.Parse("0197a000-0000-7000-8000-0000000000d1");

    [Fact]
    public void Cancel_cancels_a_waiting_payment_with_one_state_change_row_and_version_plus_one()
    {
        var builder = Approved().WithPayment(p => ToRepairer(p));
        var claim = builder.Build();
        var ctx = Ctx();

        var result = claim.CancelPayment(Ada, 1, Reason, ctx);

        Assert.True(result.IsSuccess);
        var evt = Assert.IsType<PaymentCancelled>(result.Value);
        var payment = Assert.Single(claim.Payments);
        Assert.Equal(PaymentStatus.Cancelled, payment.Status);
        Assert.True(payment.IsFinal());
        Assert.Equal(Reason, payment.CancelReason);
        Assert.Null(payment.FailureReason);
        Assert.Null(payment.Reference);
        Assert.Equal(2, claim.Version);

        Assert.Equal(2, payment.History.Count);
        var change = payment.History[1];
        Assert.Equal(PaymentStatus.Requested, change.From);
        Assert.Equal(PaymentStatus.Cancelled, change.To);
        Assert.Equal(Ada.UserId, change.ActorId);
        Assert.Equal(ctx.Now, change.OccurredAt);
        Assert.Equal(Reason, change.Reason);
        Assert.Null(change.Reference);
        Assert.Equal(evt.AuditEventId, change.AuditEventId);
        Assert.Equal(7, evt.AuditEventId.Version);
    }

    [Fact]
    public void PaymentCancelled_carries_the_reason_the_summary_and_links_the_payment()
    {
        // LLD-2.10 PaymentCancelled: payment number, status; reason; link: the payment.
        var claim = Approved().WithPayment(p => ToRepairer(p)).Build();

        var evt = claim.CancelPayment(Ada, 1, Reason, Ctx()).Value!;

        Assert.Equal(AuditEventType.PaymentCancelled, evt.Type);
        Assert.Equal(Reason, evt.Reason);
        Assert.Null(evt.StatusBefore);
        Assert.Null(evt.StatusAfter);
        Assert.Null(evt.Letter);
        Assert.Equal(LinkedEntityType.Payment, evt.Link!.EntityType);
        Assert.Equal(claim.Payments[0].Id, evt.Link.EntityId);
        Assert.Empty(evt.Summary.Changes);
        Assert.Equal(2, evt.Summary.Facts.Count);
        Assert.Equal("1", evt.Summary.Facts[AuditFields.PaymentNumber]);
        Assert.Equal("Cancelled", evt.Summary.Facts[AuditFields.PaymentStatus]);
    }

    [Fact]
    public void Cancelled_payment_frees_its_amount_and_its_excess()
    {
        var builder = Approved().WithPayment(p => ToRepairer(p));
        var claim = builder.Build();

        Assert.True(claim.CancelPayment(Ada, 1, Reason, Ctx()).IsSuccess);

        var after = claim.Financials(builder.Terms);
        Assert.Equal(Gbp(0.00m), after.Indemnity.Waiting);
        Assert.Equal(Gbp(3000.00m), after.Indemnity.AvailableToPay);
        Assert.Equal(Gbp(500.00m), after.RemainingExcess);
    }

    [Fact]
    public void Back_to_assessment_is_allowed_once_the_waiting_Indemnity_payment_is_cancelled()
    {
        // INV-11 reads waiting through Payment.IsWaiting() (batch O).
        var claim = Approved().WithPayment(p => ToRepairer(p)).Build();
        Assert.Equal("PAYMENT_PENDING", claim.BackToAssessment(Ada, Reason, Ctx()).Error.Code);

        Assert.True(claim.CancelPayment(Ada, 1, Reason, Ctx()).IsSuccess);

        Assert.True(claim.BackToAssessment(Ada, Reason, Ctx()).IsSuccess);
        Assert.Equal(ClaimStatus.InAssessment, claim.Status);
    }

    // ---- LD-09, INV-32: natural idempotency ----

    [Fact]
    public void Cancel_on_a_Cancelled_payment_returns_no_event_and_changes_nothing()
    {
        var claim = Approved().WithPayment(p => ToRepairer(p).WithStatus(PaymentStatus.Cancelled)).Build();

        var result = claim.CancelPayment(Ada, 1, Reason, Ctx());

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value);
        Assert.Equal(1, claim.Version);
        Assert.Equal(2, claim.Payments[0].History.Count);
        Assert.Null(claim.Payments[0].CancelReason);
    }

    [Fact]
    public void Cancel_again_after_a_cancel_returns_no_event_and_keeps_the_first_reason()
    {
        var claim = Approved().WithPayment(p => ToRepairer(p)).Build();
        Assert.NotNull(claim.CancelPayment(Ada, 1, Reason, Ctx()).Value);

        var repeat = claim.CancelPayment(Ada, 1, "Another reason for the same cancel", Ctx());

        Assert.True(repeat.IsSuccess);
        Assert.Null(repeat.Value);
        Assert.Equal(2, claim.Version);
        Assert.Equal(2, claim.Payments[0].History.Count);
        Assert.Equal(Reason, claim.Payments[0].CancelReason);
    }

    // ---- INV-31: final states never change ----

    [Theory]
    [InlineData(PaymentStatus.Confirmed)]
    [InlineData(PaymentStatus.Failed)]
    public void Cancel_of_a_Confirmed_or_Failed_payment_is_refused_with_the_Final_variant(PaymentStatus status)
    {
        var error = AssertRefused(Approved().WithPayment(p => ToRepairer(p).WithStatus(status)), Ada, 1, Reason, Ctx(), "PAYMENT_INVALID_TRANSITION");

        Assert.Equal("Final", error.Variant);
        var arg = Assert.Single(error.Args);
        Assert.Equal("paymentStatus", arg.Name);
        Assert.Equal(status, arg.Value);
    }

    // ---- INV-36: reason ----

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Too short")]
    public void Reason_outside_the_configured_length_is_refused(string? reason)
    {
        var error = AssertRefused(Approved().WithPayment(p => ToRepairer(p)), Ada, 1, reason, Ctx(), "REASON_LENGTH_INVALID");

        Assert.Equal("reason", error.Details["field"]);
    }

    [Fact]
    public void Reason_is_checked_before_the_payment_state_even_for_a_repeat()
    {
        // A-T2.09: input before state, so a repeat cancel with a short reason is refused, not a no-change success.
        AssertRefused(Approved().WithPayment(p => ToRepairer(p).WithStatus(PaymentStatus.Cancelled)), Ada, 1, "short", Ctx(), "REASON_LENGTH_INVALID");
    }

    // ---- Guard order ----

    [Fact]
    public void Every_refusal_comes_in_order()
    {
        // Payment 1 is Confirmed; payment 9 does not exist; the reason is too short.
        ClaimBuilder AllBad() => Approved().WithPayment(p => ToRepairer(p).WithStatus(PaymentStatus.Confirmed));

        AssertRefused(AllBad().WithStatus(ClaimStatus.Closed).WithAssignee(Ben.UserId), Max, 9, "short", Ctx(Ben), "ROLE_NOT_PERMITTED");
        AssertRefused(AllBad().WithStatus(ClaimStatus.Closed).WithAssignee(Ben.UserId), Ada, 9, "short", Ctx(Ben), "CLAIM_CLOSED");
        AssertRefused(AllBad().WithAssignee(Ben.UserId), Ada, 9, "short", Ctx(Ben), "NOT_ASSIGNEE");
        AssertRefused(AllBad(), Ada, 9, "short", Ctx(), "PAYMENT_NOT_FOUND");
        AssertRefused(AllBad(), Ada, 1, "short", Ctx(), "REASON_LENGTH_INVALID");
        AssertRefused(AllBad(), Ada, 1, Reason, Ctx(), "PAYMENT_INVALID_TRANSITION");
    }

    [Fact]
    public void Unknown_payment_number_is_refused_naming_the_number()
    {
        var error = AssertRefused(Approved().WithPayment(p => ToRepairer(p)), Ada, 3, Reason, Ctx(), "PAYMENT_NOT_FOUND");

        Assert.Equal(3L, Assert.Single(error.Args).Value);
    }

    [Fact]
    public void Missing_arguments_are_programming_errors()
    {
        var claim = Approved().WithPayment(p => ToRepairer(p)).Build();

        Assert.Throws<ArgumentNullException>(() => claim.CancelPayment(null!, 1, Reason, Ctx()));
        Assert.Throws<ArgumentNullException>(() => claim.CancelPayment(Ada, 1, Reason, null!));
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

    /// <summary>Asserts the cancel is refused with <paramref name="code"/> and nothing changes.</summary>
    private static DomainError AssertRefused(ClaimBuilder builder, Actor actor, int paymentNumber, string? reason, CommandContext ctx, string code)
    {
        var claim = builder.Build();
        var before = claim.Financials(builder.Terms);
        var statuses = claim.Payments.Select(p => p.Status).ToArray();
        var rows = claim.Payments.Select(p => p.History.Count).ToArray();

        var result = claim.CancelPayment(actor, paymentNumber, reason, ctx);

        Assert.False(result.IsSuccess);
        Assert.Equal(code, result.Error.Code);
        Assert.Equal(1, claim.Version);
        Assert.Equal(statuses, claim.Payments.Select(p => p.Status).ToArray());
        Assert.Equal(rows, claim.Payments.Select(p => p.History.Count).ToArray());
        Assert.Equal(before, claim.Financials(builder.Terms));
        return result.Error;
    }
}
