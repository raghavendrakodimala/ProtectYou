using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Domain.Tests.Support;

namespace ProtectYou.Domain.Tests.Claims;

/// <summary>
/// Send (T2.09; LLD-3.2 P2 and the final-state row; LLD-2.2 "Payment commands: send, simulated rejection, cancel"
/// (A-T2.09); INV-29, INV-31, INV-32, INV-34, LD-09; LLD-2.10 <c>PaymentSent</c>; FR-64, FR-70; AC-38.x). Guards come
/// in the order role → closed → assignee → payment lookup → payment state → figures; a refusal changes nothing; a
/// repeat on a <c>Confirmed</c> payment returns no event and no version change; a send appends one state change row
/// carrying the event's audit event id, and the event carries the payment advice facts for a claimant or a repairer
/// (none for a vendor). Also <c>PaymentStateChange.Create</c> (batch P), reached by reflection.
/// </summary>
public sealed class SendPaymentTests
{
    private const string SimReference = "SIM-20260202-0001";
    private const string RepairerName = "Bright Motor Repairs";

    private static readonly Actor Ada = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a1"), "Ada Adjuster", Role.Adjuster);
    private static readonly Actor Ben = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a2"), "Ben Adjuster", Role.Adjuster);
    private static readonly Actor Max = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a3"), "Max Manager", Role.Manager);
    private static readonly Currency Sterling = new(PolicyTermsBuilder.DefaultCurrency);
    private static readonly Guid RepairerId = Guid.Parse("0197a000-0000-7000-8000-0000000000d1");
    private static readonly Guid VendorId = Guid.Parse("0197a000-0000-7000-8000-0000000000e1");

    // ---- P2: the send ----

    [Fact]
    public void Send_confirms_a_waiting_payment_with_one_state_change_row_and_version_plus_one()
    {
        var builder = Approved().WithPayment(p => ToRepairer(p));
        var claim = builder.Build();
        var ctx = Ctx();

        var result = claim.SendPayment(Ada, 1, SimReference, RepairerName, builder.Terms, ctx);

        Assert.True(result.IsSuccess);
        var evt = Assert.IsType<PaymentSent>(result.Value);
        var payment = Assert.Single(claim.Payments);
        Assert.Equal(PaymentStatus.Confirmed, payment.Status);
        Assert.True(payment.IsFinal());
        Assert.False(payment.IsWaiting());
        Assert.Equal(SimReference, payment.Reference);
        Assert.Equal(ctx.Now, payment.ConfirmedAt);
        Assert.Null(payment.FailureReason);
        Assert.Null(payment.CancelReason);
        Assert.Equal(2, claim.Version);
        Assert.Equal(ClaimStatus.Approved, claim.Status);

        Assert.Equal(2, payment.History.Count);
        var change = payment.History[1];
        Assert.Equal(PaymentStatus.Requested, change.From);
        Assert.Equal(PaymentStatus.Confirmed, change.To);
        Assert.Equal(Ada.UserId, change.ActorId);
        Assert.Equal(ctx.Now, change.OccurredAt);
        Assert.Null(change.Reason);
        Assert.Equal(SimReference, change.Reference);
        Assert.Equal(evt.AuditEventId, change.AuditEventId);
        Assert.Equal(7, evt.AuditEventId.Version);
        Assert.NotEqual(payment.History[0].AuditEventId, change.AuditEventId);

        var financials = claim.Financials(builder.Terms);
        Assert.Equal(Gbp(1000.00m), financials.Indemnity.Paid);
        Assert.Equal(Gbp(0.00m), financials.Indemnity.Waiting);
        Assert.Equal(Gbp(0.00m), financials.RemainingExcess);
    }

    [Fact]
    public void PaymentSent_carries_the_summary_and_links_the_payment()
    {
        // LLD-2.10 PaymentSent: payment number, status, reference, net; no reason; link: the payment.
        var builder = Approved().WithPayment(p => ToRepairer(p));
        var claim = builder.Build();

        var evt = claim.SendPayment(Ada, 1, SimReference, RepairerName, builder.Terms, Ctx()).Value!;

        Assert.Equal(AuditEventType.PaymentSent, evt.Type);
        Assert.Null(evt.StatusBefore);
        Assert.Null(evt.StatusAfter);
        Assert.Null(evt.Reason);
        Assert.Equal(LinkedEntityType.Payment, evt.Link!.EntityType);
        Assert.Equal(claim.Payments[0].Id, evt.Link.EntityId);
        Assert.Equal("1", evt.Summary.Facts[AuditFields.PaymentNumber]);
        Assert.Equal("Confirmed", evt.Summary.Facts[AuditFields.PaymentStatus]);
        Assert.Equal(SimReference, evt.Summary.Facts[AuditFields.Reference]);
        Assert.Equal(3, evt.Summary.Facts.Count);
        var net = Assert.Single(evt.Summary.Changes);
        Assert.Equal(AuditFields.Net, net.Field);
        Assert.Null(net.Before);
        Assert.Equal("GBP 1000.00", net.After);
    }

    [Fact]
    public void Send_to_a_claimant_carries_the_payment_advice_addressed_to_the_claimant()
    {
        var builder = Approved().WithPayment(p => p.WithGross(1500.00m).WithExcessApplied(500.00m));
        var claim = builder.Build();

        var evt = claim.SendPayment(Ada, 1, SimReference, null, builder.Terms, Ctx()).Value!;

        var letter = Assert.IsType<PaymentConfirmedLetterFacts>(evt.Letter);
        Assert.Equal(LetterTriggers.PaymentConfirmed, letter.Trigger);
        Assert.Equal(claim.Number, letter.ClaimNumber);
        Assert.Equal(claim.Market, letter.Market);
        Assert.Equal(PayeeType.Claimant, letter.PayeeType);
        Assert.Equal(claim.Claimant.Id, letter.PayeeId);
        Assert.Equal(claim.Claimant.Name, letter.PayeeName);
        Assert.Equal(Gbp(1500.00m), letter.Gross);
        Assert.Equal(Gbp(500.00m), letter.ExcessApplied);
        Assert.Equal(Gbp(1000.00m), letter.Net);
        Assert.Equal(SimReference, letter.Reference);
    }

    [Fact]
    public void Send_to_a_repairer_carries_the_payment_advice_addressed_by_the_given_repairer_name()
    {
        var builder = Approved().WithPayment(p => ToRepairer(p));
        var claim = builder.Build();

        var evt = claim.SendPayment(Ada, 1, SimReference, RepairerName, builder.Terms, Ctx()).Value!;

        var letter = Assert.IsType<PaymentConfirmedLetterFacts>(evt.Letter);
        Assert.Equal(PayeeType.Repairer, letter.PayeeType);
        Assert.Equal(RepairerId, letter.PayeeId);
        Assert.Equal(RepairerName, letter.PayeeName);
        Assert.Equal(Gbp(1500.00m), letter.Gross);
        Assert.Equal(Gbp(500.00m), letter.ExcessApplied);
        Assert.Equal(Gbp(1000.00m), letter.Net);
        Assert.Equal(SimReference, letter.Reference);
    }

    [Fact]
    public void Send_to_a_vendor_carries_no_letter_facts()
    {
        // AC-49.7: vendors get no payment advice.
        var builder = Approved().WithPayment(p => ToVendor(p));
        var claim = builder.Build();

        var evt = claim.SendPayment(Ada, 1, SimReference, null, builder.Terms, Ctx()).Value!;

        Assert.IsType<PaymentSent>(evt);
        Assert.Null(evt.Letter);
        Assert.Equal(PaymentStatus.Confirmed, claim.Payments[0].Status);
        Assert.Equal(Gbp(200.00m), claim.Financials(builder.Terms).Expense.Paid);
    }

    [Fact]
    public void Send_picks_the_payment_by_number()
    {
        var builder = Approved().WithPayment(p => ToRepairer(p)).WithPayment(p => ToVendor(p));
        var claim = builder.Build();

        Assert.True(claim.SendPayment(Ada, 2, SimReference, null, builder.Terms, Ctx()).IsSuccess);

        Assert.Equal(PaymentStatus.Requested, claim.Payments[0].Status);
        Assert.Equal(PaymentStatus.Confirmed, claim.Payments[1].Status);
    }

    // ---- LD-09, INV-32: natural idempotency ----

    [Fact]
    public void Send_on_a_Confirmed_payment_returns_no_event_and_changes_nothing()
    {
        var builder = Approved().WithPayment(p => ToRepairer(p).WithStatus(PaymentStatus.Confirmed));
        var claim = builder.Build();
        var payment = claim.Payments[0];
        var reference = payment.Reference;

        var result = claim.SendPayment(Ada, 1, SimReference, RepairerName, builder.Terms, Ctx());

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value);
        Assert.Equal(1, claim.Version);
        Assert.Equal(2, payment.History.Count);
        Assert.Equal(reference, payment.Reference);
    }

    [Fact]
    public void Send_again_after_a_send_returns_no_event_and_no_version_change()
    {
        var builder = Approved().WithPayment(p => ToRepairer(p));
        var claim = builder.Build();
        Assert.NotNull(claim.SendPayment(Ada, 1, SimReference, RepairerName, builder.Terms, Ctx()).Value);

        var repeat = claim.SendPayment(Ada, 1, "SIM-20260202-0002", RepairerName, builder.Terms, Ctx());

        Assert.True(repeat.IsSuccess);
        Assert.Null(repeat.Value);
        Assert.Equal(2, claim.Version);
        Assert.Equal(2, claim.Payments[0].History.Count);
        Assert.Equal(SimReference, claim.Payments[0].Reference);
    }

    // ---- INV-31: final states never change ----

    [Theory]
    [InlineData(PaymentStatus.Failed)]
    [InlineData(PaymentStatus.Cancelled)]
    public void Send_on_a_Failed_or_Cancelled_payment_is_refused_with_the_Final_variant(PaymentStatus status)
    {
        var error = AssertRefused(Approved().WithPayment(p => ToRepairer(p).WithStatus(status)), Ada, 1, RepairerName, Ctx(), "PAYMENT_INVALID_TRANSITION");

        Assert.Equal("Final", error.Variant);
        var arg = Assert.Single(error.Args);
        Assert.Equal("paymentStatus", arg.Name);
        Assert.Equal(MessageArgKind.Enum, arg.Kind);
        Assert.Equal(status, arg.Value);
    }

    [Fact]
    public void PAYMENT_INVALID_TRANSITION_has_no_variant_for_a_status_that_is_not_final()
    {
        // H52: the variant Final only when the payment is in a final state.
        var error = DomainErrors.PaymentInvalidTransition(PaymentStatus.Requested);

        Assert.Null(error.Variant);
        Assert.Equal(PaymentStatus.Requested, Assert.Single(error.Args).Value);
    }

    [Theory]
    [InlineData(PaymentStatus.Requested, false)]
    [InlineData(PaymentStatus.Confirmed, true)]
    [InlineData(PaymentStatus.Failed, true)]
    [InlineData(PaymentStatus.Cancelled, true)]
    public void Only_Confirmed_Failed_and_Cancelled_are_final(PaymentStatus status, bool final)
    {
        var claim = Approved().WithPayment(p => p.WithStatus(status)).Build();

        Assert.Equal(final, claim.Payments[0].IsFinal());
    }

    // ---- INV-29 re-check, excluding the payment's own commitment ----

    [Fact]
    public void Send_passes_when_the_net_uses_exactly_the_reserve_its_own_commitment_holds()
    {
        // Reserve 1000.00 with this payment's net 1000.00 waiting: available is 0.00, plus its own 1000.00.
        var builder = Approved(indemnityReserve: 1000.00m).WithPayment(p => ToRepairer(p));
        var claim = builder.Build();

        Assert.True(claim.SendPayment(Ada, 1, SimReference, RepairerName, builder.Terms, Ctx()).IsSuccess);
        Assert.Equal(PaymentStatus.Confirmed, claim.Payments[0].Status);
    }

    [Fact]
    public void Send_above_available_to_pay_excluding_its_own_commitment_is_refused_with_the_figures()
    {
        // An impossible state (net above the reserve; the floor prevents it today): reserve 500.00, net 1000.00
        // waiting, so available excluding this payment is 500.00.
        var error = AssertRefused(Approved(indemnityReserve: 500.00m).WithPayment(p => ToRepairer(p)), Ada, 1, RepairerName, Ctx(), "PAYMENT_EXCEEDS_OUTSTANDING");

        Assert.Equal(new[] { "gross", "excess", "net", "available" }, error.Args.Select(a => a.Name).ToArray());
        Assert.Equal(Gbp(1500.00m), error.Args.Single(a => a.Name == "gross").Value);
        Assert.Equal(Gbp(500.00m), error.Args.Single(a => a.Name == "excess").Value);
        Assert.Equal(Gbp(1000.00m), error.Args.Single(a => a.Name == "net").Value);
        Assert.Equal(Gbp(500.00m), error.Args.Single(a => a.Name == "available").Value);
    }

    [Fact]
    public void Re_check_counts_the_other_waiting_payments_of_the_same_cost_type()
    {
        // Reserve 1500.00; payment 1 net 1000.00 and payment 2 net 1000.00 both waiting (impossible state):
        // available excluding payment 2 is 1500.00 − 1000.00 = 500.00.
        var builder = Approved(indemnityReserve: 1500.00m)
            .WithPayment(p => ToRepairer(p))
            .WithPayment(p => p.WithPayee(PayeeType.Repairer, RepairerId).WithGross(1000.00m));

        AssertRefused(builder, Ada, 2, RepairerName, Ctx(), "PAYMENT_EXCEEDS_OUTSTANDING");
    }

    // ---- Guard order (LLD-2.2 "Payment commands", A-T2.09) ----

    [Fact]
    public void Every_refusal_comes_in_order()
    {
        // Each step fixes one cause; every later check would still refuse (payment 1 is Failed and its figures
        // exceed the reserve; payment 9 does not exist).
        ClaimBuilder AllBad() => Approved(indemnityReserve: 500.00m)
            .WithPayment(p => ToRepairer(p).WithStatus(PaymentStatus.Failed))
            .WithPayment(p => ToRepairer(p));

        AssertRefused(AllBad().WithStatus(ClaimStatus.Closed).WithAssignee(Ben.UserId), Max, 9, RepairerName, Ctx(Ben), "ROLE_NOT_PERMITTED");
        AssertRefused(AllBad().WithStatus(ClaimStatus.Closed).WithAssignee(Ben.UserId), Ada, 9, RepairerName, Ctx(Ben), "CLAIM_CLOSED");
        AssertRefused(AllBad().WithAssignee(Ben.UserId), Ada, 9, RepairerName, Ctx(Ben), "NOT_ASSIGNEE");
        AssertRefused(AllBad(), Ada, 9, RepairerName, Ctx(), "PAYMENT_NOT_FOUND");
        AssertRefused(AllBad(), Ada, 1, RepairerName, Ctx(), "PAYMENT_INVALID_TRANSITION");
        AssertRefused(AllBad(), Ada, 2, RepairerName, Ctx(), "PAYMENT_EXCEEDS_OUTSTANDING");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(-1)]
    public void Unknown_payment_number_is_refused_naming_the_number(int number)
    {
        var error = AssertRefused(Approved().WithPayment(p => ToRepairer(p)), Ada, number, RepairerName, Ctx(), "PAYMENT_NOT_FOUND");

        Assert.Null(error.Variant);
        var arg = Assert.Single(error.Args);
        Assert.Equal("paymentNumber", arg.Name);
        Assert.Equal((long)number, arg.Value);
    }

    [Fact]
    public void Non_assignee_is_refused_naming_the_assignee()
    {
        var error = AssertRefused(Approved().WithAssignee(Ben.UserId).WithPayment(p => ToRepairer(p)), Ada, 1, RepairerName, Ctx(Ben), "NOT_ASSIGNEE");

        Assert.Same(Ben, error.Details["assignee"]);
    }

    [Fact]
    public void Unassigned_claim_lets_any_adjuster_send()
    {
        // LLD-2.5 step 3: null when the claim is unassigned.
        var builder = Approved().WithAssignee(null).WithPayment(p => ToRepairer(p));
        var claim = builder.Build();

        Assert.True(claim.SendPayment(Ben, 1, SimReference, RepairerName, builder.Terms, Ctx(null)).IsSuccess);
    }

    // ---- Programming errors (A-T2.09: the payee name) ----

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Missing_repairer_name_for_a_repairer_payee_is_a_programming_error(string? name)
    {
        var builder = Approved().WithPayment(p => ToRepairer(p));
        var claim = builder.Build();

        Assert.Throws<InvalidOperationException>(() => claim.SendPayment(Ada, 1, SimReference, name, builder.Terms, Ctx()));
        AssertUnchanged(claim);
    }

    [Fact]
    public void Repairer_name_for_a_claimant_payee_is_a_programming_error()
    {
        var builder = Approved().WithPayment();
        var claim = builder.Build();

        Assert.Throws<InvalidOperationException>(() => claim.SendPayment(Ada, 1, SimReference, RepairerName, builder.Terms, Ctx()));
        AssertUnchanged(claim);
    }

    [Fact]
    public void Repairer_name_for_a_vendor_payee_is_a_programming_error()
    {
        var builder = Approved().WithPayment(p => ToVendor(p));
        var claim = builder.Build();

        Assert.Throws<InvalidOperationException>(() => claim.SendPayment(Ada, 1, SimReference, RepairerName, builder.Terms, Ctx()));
        AssertUnchanged(claim);
    }

    [Fact]
    public void Missing_arguments_are_programming_errors()
    {
        var builder = Approved().WithPayment(p => ToRepairer(p));
        var claim = builder.Build();

        Assert.Throws<ArgumentNullException>(() => claim.SendPayment(null!, 1, SimReference, RepairerName, builder.Terms, Ctx()));
        Assert.Throws<ArgumentNullException>(() => claim.SendPayment(Ada, 1, null!, RepairerName, builder.Terms, Ctx()));
        Assert.Throws<ArgumentException>(() => claim.SendPayment(Ada, 1, " ", RepairerName, builder.Terms, Ctx()));
        Assert.Throws<ArgumentNullException>(() => claim.SendPayment(Ada, 1, SimReference, RepairerName, null!, Ctx()));
        Assert.Throws<ArgumentNullException>(() => claim.SendPayment(Ada, 1, SimReference, RepairerName, builder.Terms, null!));
        AssertUnchanged(claim);
    }

    // ---- PaymentStateChange.Create (batch P; internal, reached through PrivateAccess.InvokeStatic) ----

    [Fact]
    public void State_change_carries_its_values_the_audit_event_id_and_its_own_version_7_id()
    {
        var ctx = new CommandContextBuilder().Build();
        var auditEventId = Guid.CreateVersion7(ctx.Now);

        var change = CreateStateChange(PaymentStatus.Requested, PaymentStatus.Cancelled, "Duplicate invoice received", null, auditEventId, ctx);

        Assert.Equal(PaymentStatus.Requested, change.From);
        Assert.Equal(PaymentStatus.Cancelled, change.To);
        Assert.Equal(Ada.UserId, change.ActorId);
        Assert.Equal(ctx.Now, change.OccurredAt);
        Assert.Equal("Duplicate invoice received", change.Reason);
        Assert.Null(change.Reference);
        Assert.Equal(auditEventId, change.AuditEventId);
        Assert.Equal(7, change.Id.Version);
        Assert.NotEqual(auditEventId, change.Id);
    }

    [Fact]
    public void State_change_with_an_empty_audit_event_id_throws()
    {
        var error = Assert.Throws<ArgumentException>(
            () => CreateStateChange(null, PaymentStatus.Requested, null, null, Guid.Empty, new CommandContextBuilder().Build()));

        Assert.Equal("auditEventId", error.ParamName);
    }

    [Fact]
    public void State_change_without_a_context_throws()
    {
        Assert.Throws<ArgumentNullException>(
            () => CreateStateChange(null, PaymentStatus.Requested, null, null, Guid.CreateVersion7(), null!));
    }

    // ---- Helpers ----

    /// <summary>
    /// An Approved claim assigned to Ada with excess 500.00, Indemnity reserve 3000.00 and Expense reserve 1000.00.
    /// </summary>
    private static ClaimBuilder Approved(decimal indemnityReserve = 3000.00m) =>
        new ClaimBuilder(new PolicyTermsBuilder().WithExcess(500.00m).Build())
            .WithStatus(ClaimStatus.Approved)
            .WithAssignee(Ada.UserId)
            .WithReserve(CostType.Indemnity, indemnityReserve)
            .WithReserve(CostType.Expense, 1000.00m);

    /// <summary>An Indemnity payment to the repairer: gross 1500.00, excess 500.00, net 1000.00.</summary>
    private static PaymentBuilder ToRepairer(PaymentBuilder p) =>
        p.WithPayee(PayeeType.Repairer, RepairerId).WithGross(1500.00m).WithExcessApplied(500.00m);

    /// <summary>An Expense payment to the vendor: gross and net 200.00.</summary>
    private static PaymentBuilder ToVendor(PaymentBuilder p) =>
        p.WithCostType(CostType.Expense).WithPayee(PayeeType.Vendor, VendorId).WithGross(200.00m);

    private static Money Gbp(decimal amount) => new(amount, Sterling);

    private static CommandContext Ctx() => Ctx(Ada);

    private static CommandContext Ctx(Actor? assignee)
    {
        var builder = new CommandContextBuilder();
        return assignee is null ? builder.Build() : builder.WithAssignee(assignee).Build();
    }

    /// <summary>Asserts the send is refused with <paramref name="code"/> and nothing changes.</summary>
    private static DomainError AssertRefused(ClaimBuilder builder, Actor actor, int paymentNumber, string? repairerName, CommandContext ctx, string code)
    {
        var claim = builder.Build();
        var before = claim.Financials(builder.Terms);

        var result = claim.SendPayment(actor, paymentNumber, SimReference, repairerName, builder.Terms, ctx);

        Assert.False(result.IsSuccess);
        Assert.Equal(code, result.Error.Code);
        AssertUnchanged(claim);
        Assert.Equal(before, claim.Financials(builder.Terms));
        return result.Error;
    }

    /// <summary>Version 1 and every arranged payment with its arranged history only.</summary>
    private static void AssertUnchanged(Claim claim)
    {
        Assert.Equal(1, claim.Version);
        Assert.All(claim.Payments, p => Assert.Equal(p.Status == PaymentStatus.Requested ? 1 : 2, p.History.Count));
        Assert.All(claim.Payments.Where(p => p.Status == PaymentStatus.Requested), p => Assert.Null(p.Reference));
    }

    private static PaymentStateChange CreateStateChange(
        PaymentStatus? from,
        PaymentStatus to,
        string? reason,
        string? reference,
        Guid auditEventId,
        CommandContext ctx) =>
        PrivateAccess.InvokeStatic<PaymentStateChange>(
            typeof(PaymentStateChange),
            "Create",
            from,
            to,
            Ada.UserId,
            reason,
            reference,
            auditEventId,
            ctx,
            null,
            null);
}
