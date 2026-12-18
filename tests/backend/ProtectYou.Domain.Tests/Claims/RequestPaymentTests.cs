using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Domain.Tests.Support;

namespace ProtectYou.Domain.Tests.Claims;

/// <summary>
/// Payment request and preview (T2.08; LLD-3.2 P1, LLD-2.5, INV-26…INV-30, LD-02, LD-19, SME-02; LLD-2.10
/// <c>PaymentRequested</c>; FR-56…FR-62, FR-65; AC-34.x, AC-35.x, AC-36.x, AC-39.4). Every refusal comes in P1 order,
/// from the preview and the request alike, and changes nothing; a request records the previewed figures unchanged as
/// a <c>Requested</c> payment numbered count + 1, with version + 1 and one <see cref="PaymentRequested"/> event.
/// </summary>
public sealed class RequestPaymentTests
{
    private static readonly Actor Ada = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a1"), "Ada Adjuster", Role.Adjuster);
    private static readonly Actor Ben = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a2"), "Ben Adjuster", Role.Adjuster);
    private static readonly Actor Max = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a3"), "Max Manager", Role.Manager);
    private static readonly Currency Sterling = new(PolicyTermsBuilder.DefaultCurrency);
    private static readonly MarketCode Uk = new(PolicyTermsBuilder.DefaultMarket);
    private static readonly MarketCode Au = new("AU");
    private static readonly Guid RepairerId = Guid.Parse("0197a000-0000-7000-8000-0000000000d1");
    private static readonly Guid VendorId = Guid.Parse("0197a000-0000-7000-8000-0000000000e1");

    // ---- AC-34.x: figures, recording, numbering, LD-19 ----

    [Fact]
    public void Preview_shows_gross_excess_and_net_and_changes_nothing()
    {
        var builder = Approved();
        var claim = builder.Build();

        var preview = claim.PreviewPayment(Ada, Indemnity("1500.00"), Repairer(), builder.Terms, Ctx()).Value;

        Assert.Equal(Gbp(1500.00m), preview.Gross);
        Assert.Equal(Gbp(500.00m), preview.ExcessApplied);
        Assert.Equal(Gbp(1000.00m), preview.Net);
        Assert.Equal(Gbp(0.00m), preview.RemainingExcessAfter);
        Assert.Equal(Gbp(2000.00m), preview.AvailableToPayAfter);
        Assert.Empty(claim.Payments);
        Assert.Equal(1, claim.Version);
        Assert.Equal(Gbp(500.00m), claim.Financials(builder.Terms).RemainingExcess);
    }

    [Fact]
    public void Request_records_a_Requested_payment_with_the_figures_and_the_excess_is_taken()
    {
        // AC-34.2.
        var builder = Approved();
        var claim = builder.Build();
        var ctx = Ctx();

        var result = claim.RequestPayment(Ada, Indemnity("1500.00"), Repairer(), builder.Terms, ctx);

        Assert.True(result.IsSuccess);
        var payment = Assert.Single(claim.Payments);
        Assert.Equal(1, payment.Number);
        Assert.Equal(CostType.Indemnity, payment.CostType);
        Assert.Equal(PayeeType.Repairer, payment.PayeeType);
        Assert.Equal(RepairerId, payment.PayeeId);
        Assert.Null(payment.ExpenseLabel);
        Assert.Equal(Gbp(1500.00m), payment.Gross);
        Assert.Equal(Gbp(500.00m), payment.ExcessApplied);
        Assert.Equal(Gbp(1000.00m), payment.Net);
        Assert.Equal(PaymentStatus.Requested, payment.Status);
        Assert.True(payment.IsWaiting());
        Assert.Equal(ctx.Now, payment.RequestedAt);
        Assert.Equal(Ada.UserId, payment.RequestedBy);
        Assert.Null(payment.RetryOfPaymentId);
        Assert.Null(payment.ConfirmedAt);
        Assert.Null(payment.Reference);
        Assert.Equal(7, payment.Id.Version);
        Assert.Equal(2, claim.Version);
        Assert.Equal(ClaimStatus.Approved, claim.Status);

        var financials = claim.Financials(builder.Terms);
        Assert.Equal(Gbp(0.00m), financials.RemainingExcess);
        Assert.Equal(Gbp(1000.00m), financials.Indemnity.Waiting);
    }

    [Fact]
    public void Request_records_one_state_change_row_carrying_a_non_empty_audit_event_id()
    {
        // LLD-3.2 P1 side effects; LLD-2.2 "Audit event id of a claim command".
        var builder = Approved();
        var claim = builder.Build();
        var ctx = Ctx();

        Assert.True(claim.RequestPayment(Ada, Indemnity("1500.00"), Repairer(), builder.Terms, ctx).IsSuccess);
        Assert.True(claim.RequestPayment(Ada, Indemnity("800.00"), Repairer(), builder.Terms, ctx).IsSuccess);

        foreach (var payment in claim.Payments)
        {
            var change = Assert.Single(payment.History);
            Assert.Null(change.From);
            Assert.Equal(PaymentStatus.Requested, change.To);
            Assert.Equal(Ada.UserId, change.ActorId);
            Assert.Equal(ctx.Now, change.OccurredAt);
            Assert.Null(change.Reason);
            Assert.Null(change.Reference);
            Assert.NotEqual(Guid.Empty, change.AuditEventId);
            Assert.Equal(7, change.AuditEventId.Version);
            Assert.Equal(7, change.Id.Version);
        }

        Assert.NotEqual(claim.Payments[0].History[0].AuditEventId, claim.Payments[1].History[0].AuditEventId);
    }

    [Fact]
    public void Second_Indemnity_request_takes_no_excess_once_the_first_took_it()
    {
        // AC-34.3: Invoice A is Requested; Invoice B gross 800.00 shows excess 0.00 and net 800.00.
        var builder = Approved();
        var claim = builder.Build();
        Assert.True(claim.RequestPayment(Ada, Indemnity("1500.00"), Repairer(), builder.Terms, Ctx()).IsSuccess);

        var preview = claim.PreviewPayment(Ada, Indemnity("800.00"), Repairer(), builder.Terms, Ctx()).Value;

        Assert.Equal(Gbp(0.00m), preview.ExcessApplied);
        Assert.Equal(Gbp(800.00m), preview.Net);
        Assert.Equal(Gbp(0.00m), preview.RemainingExcessAfter);
    }

    [Theory]
    [InlineData("Indemnity", "1500.00")]
    [InlineData("Indemnity", "500.01")]
    [InlineData("Indemnity", "3500.00")]
    [InlineData("Expense", "0.01")]
    [InlineData("Expense", "1000")]
    public void Preview_figures_equal_the_recorded_payment(string costType, string gross)
    {
        // LD-19: preview and command share one evaluation.
        var builder = Approved();
        var claim = builder.Build();
        var instruction = costType == "Indemnity" ? Indemnity(gross) : Expense(gross);
        var payee = PayeeOf(instruction);

        var preview = claim.PreviewPayment(Ada, instruction, payee, builder.Terms, Ctx()).Value;
        Assert.True(claim.RequestPayment(Ada, instruction, payee, builder.Terms, Ctx()).IsSuccess);

        var payment = Assert.Single(claim.Payments);
        Assert.Equal(preview.Gross, payment.Gross);
        Assert.Equal(preview.ExcessApplied, payment.ExcessApplied);
        Assert.Equal(preview.Net, payment.Net);
        var after = claim.Financials(builder.Terms);
        Assert.Equal(preview.RemainingExcessAfter, after.RemainingExcess);
        var balance = payment.CostType == CostType.Indemnity ? after.Indemnity : after.Expense;
        Assert.Equal(preview.AvailableToPayAfter, balance.AvailableToPay);
    }

    [Fact]
    public void Payments_are_numbered_count_plus_one_after_the_existing_ones()
    {
        // LD-02: #1, #2… never reused; the existing payments of any status count.
        var builder = Approved(indemnityReserve: 10_000.00m)
            .WithPayment(p => p.WithStatus(PaymentStatus.Failed))
            .WithPayment(p => p.WithStatus(PaymentStatus.Cancelled));
        var claim = builder.Build();

        Assert.True(claim.RequestPayment(Ada, Indemnity("1000.00"), Repairer(), builder.Terms, Ctx()).IsSuccess);
        Assert.True(claim.RequestPayment(Ada, Expense("100.00"), Vendor(), builder.Terms, Ctx()).IsSuccess);
        Assert.True(claim.RequestPayment(Ada, Indemnity("200.00"), Repairer(), builder.Terms, Ctx()).IsSuccess);

        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, claim.Payments.Select(p => p.Number).ToArray());
        Assert.Equal(4, claim.Version);
    }

    [Fact]
    public void Event_is_PaymentRequested_with_the_summary_tokens_and_a_payment_link()
    {
        var builder = Approved();
        var claim = builder.Build();

        var evt = claim.RequestPayment(Ada, Indemnity("1500.00"), Repairer(), builder.Terms, Ctx()).Value;

        var requested = Assert.IsType<PaymentRequested>(evt);
        Assert.Equal(AuditEventType.PaymentRequested, requested.Type);
        Assert.Null(requested.StatusBefore);
        Assert.Null(requested.StatusAfter);
        Assert.Null(requested.Reason);
        Assert.Null(requested.Letter);
        Assert.Null(requested.DuplicateOriginal);
        Assert.NotNull(requested.Link);
        Assert.Equal(LinkedEntityType.Payment, requested.Link.EntityType);
        Assert.Equal(claim.Payments[0].Id, requested.Link.EntityId);
        Assert.Collection(
            requested.Summary.Changes,
            c => AssertChange(c, AuditFields.Gross, null, "GBP 1500.00"),
            c => AssertChange(c, AuditFields.Excess, null, "GBP 500.00"),
            c => AssertChange(c, AuditFields.Net, null, "GBP 1000.00"));
        Assert.Equal(3, requested.Summary.Facts.Count);
        Assert.Equal("1", requested.Summary.Facts[AuditFields.PaymentNumber]);
        Assert.Equal("Indemnity", requested.Summary.Facts[AuditFields.CostType]);
        Assert.Equal("Repairer", requested.Summary.Facts[AuditFields.PayeeType]);
    }

    // ---- AC-35.x: cost type per status (INV-26) and Expense ----

    [Theory]
    [InlineData(ClaimStatus.InAssessment)]
    [InlineData(ClaimStatus.AwaitingInformation)]
    public void Indemnity_outside_Approved_is_refused_with_INDEMNITY_BEFORE_APPROVAL(ClaimStatus status)
    {
        AssertRefused(Approved().WithStatus(status), Ada, Indemnity("1500.00"), Repairer(), Ctx(), "INDEMNITY_BEFORE_APPROVAL");
    }

    [Fact]
    public void Indemnity_on_an_unassigned_Lodged_claim_is_refused_with_INDEMNITY_BEFORE_APPROVAL()
    {
        AssertRefused(Approved().WithStatus(ClaimStatus.Lodged).WithAssignee(null), Ada, Indemnity("1500.00"), Repairer(), Ctx(null), "INDEMNITY_BEFORE_APPROVAL");
    }

    [Theory]
    [InlineData(ClaimStatus.InAssessment)]
    [InlineData(ClaimStatus.AwaitingInformation)]
    [InlineData(ClaimStatus.Approved)]
    public void Expense_is_requested_in_every_assignee_state_with_no_excess(ClaimStatus status)
    {
        var builder = Approved().WithStatus(status);
        var claim = builder.Build();

        var result = claim.RequestPayment(Ada, Expense("250.00"), Vendor(), builder.Terms, Ctx());

        Assert.True(result.IsSuccess);
        var payment = Assert.Single(claim.Payments);
        Assert.Equal(CostType.Expense, payment.CostType);
        Assert.Equal(PayeeType.Vendor, payment.PayeeType);
        Assert.Equal(ExpenseLabel.Surveyor, payment.ExpenseLabel);
        Assert.Equal(Gbp(0.00m), payment.ExcessApplied);
        Assert.Equal(Gbp(250.00m), payment.Net);
        Assert.Equal(Gbp(500.00m), claim.Financials(builder.Terms).RemainingExcess);
        Assert.Equal(status, claim.Status);
    }

    [Fact]
    public void Expense_on_an_unassigned_Lodged_claim_is_refused_with_INVALID_TRANSITION()
    {
        var error = AssertRefused(Approved().WithStatus(ClaimStatus.Lodged).WithAssignee(null), Ada, Expense("100.00"), Vendor(), Ctx(null), "INVALID_TRANSITION");

        Assert.Equal(ClaimStatus.Lodged, error.Details["status"]);
    }

    // ---- Payee (INV-27) ----

    [Fact]
    public void Indemnity_to_the_claimant_is_allowed()
    {
        var builder = Approved();
        var claim = builder.Build();
        var instruction = new PaymentInstruction(CostType.Indemnity, PayeeType.Claimant, claim.Claimant.Id, null, "1500.00", null);

        Assert.True(claim.RequestPayment(Ada, instruction, new PayeeInfo(PayeeType.Claimant, claim.Claimant.Id, Uk, null), builder.Terms, Ctx()).IsSuccess);
        Assert.Equal(PayeeType.Claimant, claim.Payments[0].PayeeType);
        Assert.Equal(claim.Claimant.Id, claim.Payments[0].PayeeId);
    }

    [Fact]
    public void Indemnity_to_another_claims_claimant_is_refused()
    {
        var otherClaimant = Guid.Parse("0197a000-0000-7000-8000-0000000000c9");
        var instruction = new PaymentInstruction(CostType.Indemnity, PayeeType.Claimant, otherClaimant, null, "1500.00", null);

        AssertRefused(Approved(), Ada, instruction, new PayeeInfo(PayeeType.Claimant, otherClaimant, Uk, null), Ctx(), "PAYEE_NOT_ALLOWED");
    }

    [Fact]
    public void Indemnity_to_a_vendor_or_a_repairer_of_another_market_is_refused_naming_the_market()
    {
        // AC-34.6.
        var toVendor = new PaymentInstruction(CostType.Indemnity, PayeeType.Vendor, VendorId, null, "1500.00", null);
        var error = AssertRefused(Approved(), Ada, toVendor, Vendor(), Ctx(), "PAYEE_NOT_ALLOWED");
        Assert.Equal("UK", Assert.Single(error.Args).Value);

        AssertRefused(Approved(), Ada, Indemnity("1500.00"), new PayeeInfo(PayeeType.Repairer, RepairerId, Au, null), Ctx(), "PAYEE_NOT_ALLOWED");
    }

    [Fact]
    public void Expense_to_a_non_vendor_or_a_vendor_of_another_market_is_refused()
    {
        var toRepairer = new PaymentInstruction(CostType.Expense, PayeeType.Repairer, RepairerId, null, "100.00", null);
        AssertRefused(Approved(), Ada, toRepairer, Repairer(), Ctx(), "PAYEE_NOT_ALLOWED");

        AssertRefused(Approved(), Ada, Expense("100.00"), new PayeeInfo(PayeeType.Vendor, VendorId, Au, "Surveyor"), Ctx(), "PAYEE_NOT_ALLOWED");
    }

    // ---- Amount (INV-25, INV-28; AC-36.x) ----

    [Theory]
    [InlineData("-1")]
    [InlineData("-0")]
    [InlineData("-0.00")]
    [InlineData("-1500.00")]
    [InlineData("-1.234")]
    [InlineData("-123456789012345678")]
    public void Signed_negative_gross_is_refused_with_PAYMENT_AMOUNT_NOT_POSITIVE(string gross)
    {
        AssertRefused(Approved(), Ada, Indemnity(gross), Repairer(), Ctx(), "PAYMENT_AMOUNT_NOT_POSITIVE");
        AssertRefused(Approved().WithStatus(ClaimStatus.InAssessment), Ada, Expense(gross), Vendor(), Ctx(), "PAYMENT_AMOUNT_NOT_POSITIVE");
    }

    [Theory]
    [InlineData("")]
    [InlineData("-")]
    [InlineData("--1")]
    [InlineData("-1.")]
    [InlineData("-.5")]
    [InlineData(" -1")]
    [InlineData("-1 ")]
    [InlineData("-1e3")]
    [InlineData("+1")]
    [InlineData("1,000.00")]
    [InlineData("1.234")]
    [InlineData("abc")]
    [InlineData("123456789012345")]
    public void Other_malformed_gross_is_refused_with_AMOUNT_INVALID(string gross)
    {
        var error = AssertRefused(Approved(), Ada, Indemnity(gross), Repairer(), Ctx(), "AMOUNT_INVALID");

        Assert.Equal("GBP", error.Args.Single(a => a.Name == "currency").Value);
        Assert.Equal(2L, error.Args.Single(a => a.Name == "minorUnits").Value);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("0.00")]
    public void Zero_gross_is_refused_with_PAYMENT_AMOUNT_NOT_POSITIVE_not_the_excess_message(string gross)
    {
        // AC-36.3: with any remaining excess, including 0.00, and for an Expense request in InAssessment.
        AssertRefused(Approved(), Ada, Indemnity(gross), Repairer(), Ctx(), "PAYMENT_AMOUNT_NOT_POSITIVE");
        AssertRefused(Approved(excess: 0.00m), Ada, Indemnity(gross), Repairer(), Ctx(), "PAYMENT_AMOUNT_NOT_POSITIVE");
        AssertRefused(Approved().WithStatus(ClaimStatus.InAssessment), Ada, Expense(gross), Vendor(), Ctx(), "PAYMENT_AMOUNT_NOT_POSITIVE");
    }

    [Theory]
    [InlineData("0.01")]
    [InlineData("499.99")]
    [InlineData("500.00")]
    public void Indemnity_gross_within_the_remaining_excess_is_refused_with_PAYMENT_WITHIN_EXCESS(string gross)
    {
        AssertRefused(Approved(), Ada, Indemnity(gross), Repairer(), Ctx(), "PAYMENT_WITHIN_EXCESS");
    }

    [Fact]
    public void Indemnity_gross_just_above_the_remaining_excess_pays_the_difference()
    {
        var builder = Approved();
        var claim = builder.Build();

        var preview = claim.PreviewPayment(Ada, Indemnity("500.01"), Repairer(), builder.Terms, Ctx()).Value;

        Assert.Equal(Gbp(500.00m), preview.ExcessApplied);
        Assert.Equal(Gbp(0.01m), preview.Net);
    }

    [Fact]
    public void With_no_remaining_excess_any_positive_Indemnity_gross_is_paid_in_full()
    {
        var builder = Approved(excess: 0.00m);
        var claim = builder.Build();

        var preview = claim.PreviewPayment(Ada, Indemnity("0.01"), Repairer(), builder.Terms, Ctx()).Value;

        Assert.Equal(Gbp(0.00m), preview.ExcessApplied);
        Assert.Equal(Gbp(0.01m), preview.Net);
    }

    // ---- Available to pay (INV-29) ----

    [Fact]
    public void Net_equal_to_available_to_pay_is_allowed_and_one_penny_more_is_refused_with_the_figures()
    {
        // Indemnity reserve 3000.00, excess 500.00: gross 3500.00 → net 3000.00 = available.
        var builder = Approved();
        var claim = builder.Build();
        Assert.Equal(Gbp(0.00m), claim.PreviewPayment(Ada, Indemnity("3500.00"), Repairer(), builder.Terms, Ctx()).Value.AvailableToPayAfter);

        var error = AssertRefused(Approved(), Ada, Indemnity("3500.01"), Repairer(), Ctx(), "PAYMENT_EXCEEDS_OUTSTANDING");

        Assert.Equal(Gbp(3500.01m), error.Details["gross"]);
        Assert.Equal(Gbp(500.00m), error.Details["excessApplied"]);
        Assert.Equal(Gbp(3000.01m), error.Details["net"]);
        Assert.Equal(Gbp(3000.00m), error.Details["availableToPay"]);
        Assert.Equal(new[] { "gross", "excess", "net", "available" }, error.Args.Select(a => a.Name).ToArray());
    }

    [Fact]
    public void Waiting_payments_reduce_available_to_pay()
    {
        // A Requested Indemnity payment of net 1000.00 (no excess taken) leaves 2000.00 available.
        var waiting = Approved().WithPayment(p => p.WithGross(1000.00m));
        var claim = waiting.Build();
        Assert.True(claim.PreviewPayment(Ada, Indemnity("2500.00"), Repairer(), waiting.Terms, Ctx()).IsSuccess);

        AssertRefused(Approved().WithPayment(p => p.WithGross(1000.00m)), Ada, Indemnity("2500.01"), Repairer(), Ctx(), "PAYMENT_EXCEEDS_OUTSTANDING");
    }

    [Fact]
    public void Expense_is_checked_against_the_Expense_available_to_pay()
    {
        AssertRefused(Approved(), Ada, Expense("1000.01"), Vendor(), Ctx(), "PAYMENT_EXCEEDS_OUTSTANDING");
        AssertRefused(Approved(expenseReserve: 0.00m), Ada, Expense("0.01"), Vendor(), Ctx(), "PAYMENT_EXCEEDS_OUTSTANDING");
    }

    // ---- Retry (INV-30, SME-02; AC-39.4) ----

    [Fact]
    public void Retry_of_an_unretried_Failed_payment_is_linked_and_leaves_the_failed_one_unchanged()
    {
        var builder = Approved().WithPayment(p => p.WithStatus(PaymentStatus.Failed));
        var claim = builder.Build();
        var failed = claim.Payments[0];

        var evt = claim.RequestPayment(Ada, Indemnity("1500.00", retryOf: 1), Repairer(), builder.Terms, Ctx()).Value;

        var retry = claim.Payments[1];
        Assert.Equal(2, retry.Number);
        Assert.Equal(failed.Id, retry.RetryOfPaymentId);
        Assert.Equal(PaymentStatus.Requested, retry.Status);
        Assert.Equal(PaymentStatus.Failed, failed.Status);
        Assert.Null(failed.RetryOfPaymentId);
        Assert.Equal("1", evt.Summary.Facts[AuditFields.RetryOfNumber]);
        Assert.Equal("2", evt.Summary.Facts[AuditFields.PaymentNumber]);
        Assert.Null(AllowedActionsPolicy.RetryUnavailableReason(claim, failed));
        Assert.Empty(AllowedActionsPolicy.ForPayment(claim, failed, Ada));
    }

    [Fact]
    public void Retry_may_change_cost_type_payee_and_amount()
    {
        // SME-02: a retry is a new request with all checks, only linked to the failed payment.
        var builder = Approved().WithPayment(p => p.WithStatus(PaymentStatus.Failed).WithGross(900.00m));
        var claim = builder.Build();
        var instruction = new PaymentInstruction(CostType.Expense, PayeeType.Vendor, VendorId, ExpenseLabel.Legal, "120.50", 1);

        Assert.True(claim.RequestPayment(Ada, instruction, Vendor(), builder.Terms, Ctx()).IsSuccess);

        var retry = claim.Payments[1];
        Assert.Equal(CostType.Expense, retry.CostType);
        Assert.Equal(VendorId, retry.PayeeId);
        Assert.Equal(ExpenseLabel.Legal, retry.ExpenseLabel);
        Assert.Equal(Gbp(120.50m), retry.Gross);
        Assert.Equal(claim.Payments[0].Id, retry.RetryOfPaymentId);
    }

    [Fact]
    public void Retry_runs_every_request_check()
    {
        AssertRefused(FailedOnApproved(), Ada, Indemnity("500.00", retryOf: 1), Repairer(), Ctx(), "PAYMENT_WITHIN_EXCESS");
        AssertRefused(FailedOnApproved(), Ada, Indemnity("9000.00", retryOf: 1), Repairer(), Ctx(), "PAYMENT_EXCEEDS_OUTSTANDING");
        AssertRefused(FailedOnApproved().WithStatus(ClaimStatus.InAssessment), Ada, Indemnity("1500.00", retryOf: 1), Repairer(), Ctx(), "INDEMNITY_BEFORE_APPROVAL");

        static ClaimBuilder FailedOnApproved() => Approved().WithPayment(p => p.WithStatus(PaymentStatus.Failed));
    }

    [Fact]
    public void Second_retry_of_the_same_failed_payment_is_refused()
    {
        var builder = Approved().WithPayment(p => p.WithStatus(PaymentStatus.Failed));
        var claim = builder.Build();
        Assert.True(claim.RequestPayment(Ada, Indemnity("1500.00", retryOf: 1), Repairer(), builder.Terms, Ctx()).IsSuccess);

        var preview = claim.PreviewPayment(Ada, Indemnity("800.00", retryOf: 1), Repairer(), builder.Terms, Ctx());
        var result = claim.RequestPayment(Ada, Indemnity("800.00", retryOf: 1), Repairer(), builder.Terms, Ctx());

        Assert.Equal("RETRY_TARGET_INVALID", preview.Error.Code);
        Assert.Equal("RETRY_TARGET_INVALID", result.Error.Code);
        Assert.Equal(2, claim.Payments.Count);
        Assert.Equal(2, claim.Version);
    }

    [Fact]
    public void Retry_of_a_Failed_payment_already_linked_by_a_cancelled_retry_is_refused()
    {
        // The link counts whatever became of the retry (LLD-2.6: a retried Failed payment offers no Retry).
        var builder = Approved().WithPayment(p => p.WithStatus(PaymentStatus.Failed));
        var claim = builder.Build();
        var linked = new PaymentBuilder()
            .WithStatus(PaymentStatus.Cancelled)
            .WithRetryOf(claim.Payments[0].Id)
            .Build(2, Sterling, claim.Claimant.Id, Ada.UserId, ClaimBuilder.DefaultReportedAt);
        PrivateAccess.Append(claim, ClaimBuilder.PaymentsField, linked);

        var result = claim.RequestPayment(Ada, Indemnity("1500.00", retryOf: 1), Repairer(), builder.Terms, Ctx());

        Assert.Equal("RETRY_TARGET_INVALID", result.Error.Code);
        Assert.Equal(2, claim.Payments.Count);
        Assert.Equal(1, claim.Version);
    }

    [Theory]
    [InlineData(PaymentStatus.Requested)]
    [InlineData(PaymentStatus.Confirmed)]
    [InlineData(PaymentStatus.Cancelled)]
    public void Retry_of_a_payment_that_has_not_failed_is_refused(PaymentStatus status)
    {
        AssertRefused(Approved(indemnityReserve: 10_000.00m).WithPayment(p => p.WithStatus(status)), Ada, Indemnity("1500.00", retryOf: 1), Repairer(), Ctx(), "RETRY_TARGET_INVALID");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(-1)]
    public void Retry_of_a_payment_number_absent_on_the_claim_is_refused(int number)
    {
        AssertRefused(Approved().WithPayment(p => p.WithStatus(PaymentStatus.Failed)), Ada, Indemnity("1500.00", retryOf: number), Repairer(), Ctx(), "RETRY_TARGET_INVALID");
    }

    // ---- Guard order (LLD-2.5, P1) ----

    [Fact]
    public void Every_refusal_comes_in_P1_order()
    {
        // Each step fixes one cause; every later input would still be refused.
        var foreignRepairer = new PayeeInfo(PayeeType.Repairer, RepairerId, Au, null);
        var allBad = Indemnity("-1", retryOf: 9);

        AssertRefused(Approved().WithStatus(ClaimStatus.Closed).WithAssignee(Ben.UserId), Max, allBad, foreignRepairer, Ctx(Ben), "ROLE_NOT_PERMITTED");
        AssertRefused(Approved().WithStatus(ClaimStatus.Closed).WithAssignee(Ben.UserId), Ada, allBad, foreignRepairer, Ctx(Ben), "CLAIM_CLOSED");
        AssertRefused(Approved().WithStatus(ClaimStatus.InAssessment).WithAssignee(Ben.UserId), Ada, allBad, foreignRepairer, Ctx(Ben), "NOT_ASSIGNEE");
        AssertRefused(Approved().WithStatus(ClaimStatus.InAssessment), Ada, allBad, foreignRepairer, Ctx(), "INDEMNITY_BEFORE_APPROVAL");
        AssertRefused(Approved(), Ada, allBad, foreignRepairer, Ctx(), "PAYEE_NOT_ALLOWED");
        AssertRefused(Approved(), Ada, allBad, Repairer(), Ctx(), "RETRY_TARGET_INVALID");
        AssertRefused(Approved(), Ada, Indemnity("-1"), Repairer(), Ctx(), "PAYMENT_AMOUNT_NOT_POSITIVE");
        AssertRefused(Approved(), Ada, Indemnity("1.234"), Repairer(), Ctx(), "AMOUNT_INVALID");
        AssertRefused(Approved(), Ada, Indemnity("0"), Repairer(), Ctx(), "PAYMENT_AMOUNT_NOT_POSITIVE");
        AssertRefused(Approved(), Ada, Indemnity("500.00"), Repairer(), Ctx(), "PAYMENT_WITHIN_EXCESS");
        AssertRefused(Approved(), Ada, Indemnity("5000.00"), Repairer(), Ctx(), "PAYMENT_EXCEEDS_OUTSTANDING");
    }

    [Fact]
    public void Expense_status_is_checked_before_the_payee_and_the_amount()
    {
        var foreignVendor = new PayeeInfo(PayeeType.Vendor, VendorId, Au, null);

        AssertRefused(Approved().WithStatus(ClaimStatus.Lodged).WithAssignee(null), Ada, Expense("-1"), foreignVendor, Ctx(null), "INVALID_TRANSITION");
    }

    [Fact]
    public void Non_assignee_is_refused_naming_the_assignee()
    {
        var error = AssertRefused(Approved().WithAssignee(Ben.UserId), Ada, Indemnity("1500.00"), Repairer(), Ctx(Ben), "NOT_ASSIGNEE");

        Assert.Same(Ben, error.Details["assignee"]);
    }

    // ---- Unknown payee id (P-3, INV-27): a null payee is refused at the payee step ----

    [Fact]
    public void Unknown_payee_from_a_non_assignee_is_refused_with_NOT_ASSIGNEE()
    {
        // (a) and (d): the assignee guard comes before the payee step; preview and request agree.
        AssertRefused(Approved().WithAssignee(Ben.UserId), Ada, Indemnity("1500.00"), null, Ctx(Ben), "NOT_ASSIGNEE");
    }

    [Fact]
    public void Unknown_payee_from_the_assignee_on_an_Approved_claim_is_refused_with_PAYEE_NOT_ALLOWED()
    {
        // (b) and (d): refused naming the claim's market, before the retry target and the amount.
        var error = AssertRefused(Approved(), Ada, Indemnity("-1", retryOf: 9), null, Ctx(), "PAYEE_NOT_ALLOWED");

        Assert.Equal("UK", Assert.Single(error.Args).Value);
    }

    [Fact]
    public void Unknown_Expense_payee_from_the_assignee_is_refused_with_PAYEE_NOT_ALLOWED()
    {
        AssertRefused(Approved(), Ada, Expense("100.00"), null, Ctx(), "PAYEE_NOT_ALLOWED");
    }

    [Fact]
    public void Unknown_payee_on_an_InAssessment_claim_with_Indemnity_is_refused_with_INDEMNITY_BEFORE_APPROVAL()
    {
        // (c) and (d): the status per cost type comes before the payee step.
        AssertRefused(Approved().WithStatus(ClaimStatus.InAssessment), Ada, Indemnity("1500.00"), null, Ctx(), "INDEMNITY_BEFORE_APPROVAL");
    }

    // ---- Programming errors ----

    [Fact]
    public void Payee_that_is_not_the_one_the_instruction_names_is_a_programming_error()
    {
        var builder = Approved();
        var claim = builder.Build();
        var otherRepairer = new PayeeInfo(PayeeType.Repairer, Guid.Parse("0197a000-0000-7000-8000-0000000000d2"), Uk, null);
        var vendorAsRepairer = new PayeeInfo(PayeeType.Vendor, RepairerId, Uk, null);

        Assert.Throws<ArgumentException>(() => claim.PreviewPayment(Ada, Indemnity("1500.00"), otherRepairer, builder.Terms, Ctx()));
        Assert.Throws<ArgumentException>(() => claim.RequestPayment(Ada, Indemnity("1500.00"), vendorAsRepairer, builder.Terms, Ctx()));
        Assert.Empty(claim.Payments);
        Assert.Equal(1, claim.Version);
    }

    [Fact]
    public void Expense_label_on_an_Indemnity_instruction_is_a_programming_error()
    {
        // ck_pay_label: only an Expense payment carries a label; the Api accepts a label only for Expense.
        var builder = Approved();
        var claim = builder.Build();
        var instruction = Indemnity("1500.00") with { ExpenseLabel = ExpenseLabel.Other };

        Assert.Throws<ArgumentException>(() => claim.RequestPayment(Ada, instruction, Repairer(), builder.Terms, Ctx()));
        Assert.Empty(claim.Payments);
    }

    [Fact]
    public void Missing_arguments_are_programming_errors()
    {
        var builder = Approved();
        var claim = builder.Build();

        Assert.Throws<ArgumentNullException>(() => claim.RequestPayment(null!, Indemnity("1"), Repairer(), builder.Terms, Ctx()));
        Assert.Throws<ArgumentNullException>(() => claim.RequestPayment(Ada, null!, Repairer(), builder.Terms, Ctx()));
        Assert.Throws<ArgumentNullException>(() => claim.PreviewPayment(Ada, Indemnity("1"), Repairer(), null!, Ctx()));
        Assert.Throws<ArgumentNullException>(() => claim.PreviewPayment(Ada, Indemnity("1"), Repairer(), builder.Terms, null!));
    }

    // ---- Payment.IsWaiting (INV-45, DOM-68) and PaymentPreview (P3) ----

    [Theory]
    [InlineData(PaymentStatus.Requested, true)]
    [InlineData(PaymentStatus.Confirmed, false)]
    [InlineData(PaymentStatus.Failed, false)]
    [InlineData(PaymentStatus.Cancelled, false)]
    public void Only_a_Requested_payment_is_waiting(PaymentStatus status, bool waiting)
    {
        var claim = Approved().WithPayment(p => p.WithStatus(status)).Build();

        Assert.Equal(waiting, claim.Payments[0].IsWaiting());
    }

    [Fact]
    public void Payment_preview_refuses_inconsistent_figures()
    {
        var aud = new Currency("AUD");

        Assert.Throws<ArgumentException>(() => new PaymentPreview(Gbp(10m), Gbp(2m), Gbp(7m), Gbp(0m), Gbp(0m)));
        Assert.Throws<ArgumentException>(() => new PaymentPreview(Gbp(10m), Gbp(0m), Gbp(10m), Gbp(0m), new Money(0m, aud)));
        Assert.Throws<ArgumentNullException>(() => new PaymentPreview(Gbp(10m), null!, Gbp(10m), Gbp(0m), Gbp(0m)));
        Assert.Equal(
            new PaymentPreview(Gbp(10m), Gbp(2m), Gbp(8m), Gbp(0m), Gbp(5m)),
            new PaymentPreview(Gbp(10.00m), Gbp(2.00m), Gbp(8.00m), Gbp(0.00m), Gbp(5.00m)));
    }

    // ---- Helpers ----

    /// <summary>
    /// An Approved claim assigned to Ada with excess 500.00, Indemnity reserve 3000.00 and Expense reserve 1000.00
    /// (AC-34.1); an Expense reserve of zero sets no Expense movement.
    /// </summary>
    private static ClaimBuilder Approved(decimal excess = 500.00m, decimal indemnityReserve = 3000.00m, decimal expenseReserve = 1000.00m)
    {
        var builder = new ClaimBuilder(new PolicyTermsBuilder().WithExcess(excess).Build())
            .WithStatus(ClaimStatus.Approved)
            .WithAssignee(Ada.UserId)
            .WithReserve(CostType.Indemnity, indemnityReserve);
        return expenseReserve > 0m ? builder.WithReserve(CostType.Expense, expenseReserve) : builder;
    }

    private static PaymentInstruction Indemnity(string gross, int? retryOf = null) =>
        new(CostType.Indemnity, PayeeType.Repairer, RepairerId, null, gross, retryOf);

    private static PaymentInstruction Expense(string gross) =>
        new(CostType.Expense, PayeeType.Vendor, VendorId, ExpenseLabel.Surveyor, gross, null);

    private static PayeeInfo Repairer() => new(PayeeType.Repairer, RepairerId, Uk, null);

    private static PayeeInfo Vendor() => new(PayeeType.Vendor, VendorId, Uk, "Surveyor");

    private static PayeeInfo PayeeOf(PaymentInstruction instruction) =>
        instruction.PayeeType == PayeeType.Vendor ? Vendor() : Repairer();

    private static Money Gbp(decimal amount) => new(amount, Sterling);

    private static CommandContext Ctx() => Ctx(Ada);

    private static CommandContext Ctx(Actor? assignee)
    {
        var builder = new CommandContextBuilder();
        return assignee is null ? builder.Build() : builder.WithAssignee(assignee).Build();
    }

    /// <summary>Asserts the preview and the request both refuse with <paramref name="code"/> and nothing changes.</summary>
    private static DomainError AssertRefused(
        ClaimBuilder builder,
        Actor actor,
        PaymentInstruction instruction,
        PayeeInfo? payee,
        CommandContext ctx,
        string code)
    {
        var claim = builder.Build();
        var paymentsBefore = claim.Payments.Count;
        var before = claim.Financials(builder.Terms);

        var preview = claim.PreviewPayment(actor, instruction, payee, builder.Terms, ctx);
        var request = claim.RequestPayment(actor, instruction, payee, builder.Terms, ctx);

        Assert.False(preview.IsSuccess);
        Assert.Equal(code, preview.Error.Code);
        Assert.False(request.IsSuccess);
        Assert.Equal(code, request.Error.Code);
        Assert.Equal(1, claim.Version);
        Assert.Equal(paymentsBefore, claim.Payments.Count);
        Assert.Equal(before, claim.Financials(builder.Terms));
        return request.Error;
    }

    private static void AssertChange(AuditChange change, string field, string? before, string? after)
    {
        Assert.Equal(field, change.Field);
        Assert.Equal(before, change.Before);
        Assert.Equal(after, change.After);
    }
}
