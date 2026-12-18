using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.Policy;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Domain.Tests.Support;

namespace ProtectYou.Domain.Tests.Claims;

/// <summary>
/// Approve (T2.05; LLD-3.1 T4, INV-09 with the H50 exception, INV-10, INV-35; SQ-02; LLD-2.10 <c>Approved</c>; FR-27,
/// AC-18.1…18.6): <c>InAssessment</c> → <c>Approved</c> when Indemnity outstanding is above zero (or, on a reopened
/// claim, net Confirmed Indemnity paid is above zero); while the coverage alert is active an override reason of the
/// configured length is required and recorded; without an alert no reason is taken. The event carries the T2.13
/// <see cref="ApprovedLetterFacts"/>.
/// </summary>
public sealed class ApproveTests
{
    private const string OverrideReason = "Policyholder paid renewal on time; bank delay";

    private static readonly Actor Ada = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a1"), "Ada Adjuster", Role.Adjuster);
    private static readonly Actor Ben = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a2"), "Ben Adjuster", Role.Adjuster);
    private static readonly Actor Max = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a3"), "Max Manager", Role.Manager);

    /// <summary>A date of loss after the default expiry (2026-05-31): the coverage alert is active.</summary>
    private static readonly DateOnly UncoveredLoss = PolicyTermsBuilder.DefaultExpiry.AddDays(1);

    [Fact]
    public void Assignee_approves_a_claim_with_Indemnity_outstanding_and_no_alert_without_a_reason()
    {
        // AC-18.1
        var builder = InAssessment().WithReserve(CostType.Indemnity, 3000.00m).WithVersion(7);
        var claim = builder.Build();

        var result = claim.Approve(Ada, builder.Terms, null, Ctx());

        Assert.True(result.IsSuccess);
        Assert.Equal(ClaimStatus.Approved, claim.Status);
        Assert.Equal(Ada.UserId, claim.AssigneeId);
        Assert.Equal(8, claim.Version);
        Assert.Single(claim.ReserveMovements);
    }

    [Fact]
    public void Event_is_ClaimApproved_with_status_change_coverage_fact_false_no_reason_and_a_claim_link()
    {
        var builder = InAssessment().WithReserve(CostType.Indemnity, 3000.00m);
        var claim = builder.Build();

        var evt = Assert.IsType<ClaimApproved>(claim.Approve(Ada, builder.Terms, null, Ctx()).Value);

        Assert.Equal(AuditEventType.Approved, evt.Type);
        Assert.Equal(ClaimStatus.InAssessment, evt.StatusBefore);
        Assert.Equal(ClaimStatus.Approved, evt.StatusAfter);
        Assert.Null(evt.Reason);
        Assert.Equal(LinkedEntityType.Claim, evt.Link!.EntityType);
        Assert.Equal(claim.Id, evt.Link.EntityId);
        Assert.Null(evt.DuplicateOriginal);
        var change = Assert.Single(evt.Summary.Changes);
        Assert.Equal(AuditFields.Status, change.Field);
        Assert.Equal("InAssessment", change.Before);
        Assert.Equal("Approved", change.After);
        var fact = Assert.Single(evt.Summary.Facts);
        Assert.Equal(AuditFields.CoverageAlert, fact.Key);
        Assert.Equal("false", fact.Value);
    }

    [Fact]
    public void Event_carries_the_T2_13_ApprovedLetterFacts_with_claimant_and_policy_excess()
    {
        var terms = new PolicyTermsBuilder().WithExcess(500.00m).Build();
        var builder = new ClaimBuilder(terms)
            .WithStatus(ClaimStatus.InAssessment)
            .WithAssignee(Ada.UserId)
            .WithReserve(CostType.Indemnity, 3000.00m);
        var claim = builder.Build();

        var evt = claim.Approve(Ada, terms, null, Ctx()).Value;

        var letter = Assert.IsType<ApprovedLetterFacts>(evt.Letter);
        Assert.Equal(LetterTriggers.Approved, letter.Trigger);
        Assert.Equal(claim.Number, letter.ClaimNumber);
        Assert.Equal(claim.Market, letter.Market);
        Assert.Equal(claim.Claimant.Id, letter.ClaimantId);
        Assert.Equal(claim.Claimant.Name, letter.ClaimantName);
        Assert.Equal(new Money(500.00m, terms.Currency), letter.PolicyExcess);
    }

    [Fact]
    public void No_Indemnity_reserve_is_refused_with_INDEMNITY_OUTSTANDING_REQUIRED()
    {
        // AC-18.2
        var builder = InAssessment();
        var claim = builder.Build();

        var result = claim.Approve(Ada, builder.Terms, null, Ctx());

        AssertRefused(result, "INDEMNITY_OUTSTANDING_REQUIRED", claim);
    }

    [Fact]
    public void Expense_reserve_alone_does_not_satisfy_Indemnity_outstanding()
    {
        var builder = InAssessment().WithReserve(CostType.Expense, 400.00m);
        var claim = builder.Build();

        AssertRefused(claim.Approve(Ada, builder.Terms, null, Ctx()), "INDEMNITY_OUTSTANDING_REQUIRED", claim);
    }

    [Fact]
    public void Indemnity_fully_paid_on_a_claim_never_reopened_is_refused_with_INDEMNITY_OUTSTANDING_REQUIRED()
    {
        var builder = InAssessment()
            .WithReserve(CostType.Indemnity, 1800.00m)
            .WithPayment(p => p.WithGross(1800.00m).WithStatus(PaymentStatus.Confirmed));
        var claim = builder.Build();

        AssertRefused(claim.Approve(Ada, builder.Terms, null, Ctx()), "INDEMNITY_OUTSTANDING_REQUIRED", claim);
    }

    [Fact]
    public void Reopened_claim_with_net_Confirmed_Indemnity_paid_is_approved_with_nothing_outstanding_H50()
    {
        // AC-18.5: Settled, reopened for a late invoice, Indemnity reserve = paid = 1,800.00, new Expense reserve.
        var builder = InAssessment()
            .WithReopenCount(1)
            .WithReserve(CostType.Indemnity, 1800.00m)
            .WithPayment(p => p.WithGross(1800.00m).WithStatus(PaymentStatus.Confirmed))
            .WithReserve(CostType.Expense, 300.00m);
        var claim = builder.Build();
        var movementsBefore = claim.ReserveMovements.Count;

        var result = claim.Approve(Ada, builder.Terms, null, Ctx());

        Assert.True(result.IsSuccess);
        Assert.Equal(ClaimStatus.Approved, claim.Status);
        Assert.Equal(movementsBefore, claim.ReserveMovements.Count);
        Assert.False(claim.Financials(builder.Terms).Indemnity.Outstanding.IsPositive());
        Assert.Equal(2, claim.Version);
    }

    [Fact]
    public void Reopened_claim_with_no_Confirmed_Indemnity_paid_and_nothing_outstanding_is_refused()
    {
        // Only a failed Indemnity payment and a Confirmed Expense payment: net Confirmed Indemnity paid is zero.
        var builder = InAssessment()
            .WithReopenCount(1)
            .WithReserve(CostType.Expense, 300.00m)
            .WithPayment(p => p.WithCostType(CostType.Expense).WithGross(300.00m).WithStatus(PaymentStatus.Confirmed))
            .WithPayment(p => p.WithGross(500.00m).WithStatus(PaymentStatus.Failed));
        var claim = builder.Build();

        AssertRefused(claim.Approve(Ada, builder.Terms, null, Ctx()), "INDEMNITY_OUTSTANDING_REQUIRED", claim);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("            ")]
    public void Alert_active_without_an_override_reason_is_refused_with_COVERAGE_OVERRIDE_REQUIRED(string? reason)
    {
        // AC-18.3
        var builder = InAssessment().WithDateOfLoss(UncoveredLoss).WithReserve(CostType.Indemnity, 3000.00m);
        var claim = builder.Build();

        AssertRefused(claim.Approve(Ada, builder.Terms, reason, Ctx()), "COVERAGE_OVERRIDE_REQUIRED", claim);
    }

    [Theory]
    [InlineData(9)]
    [InlineData(1001)]
    public void Alert_active_with_an_override_reason_outside_10_to_1000_is_refused_naming_coverageOverrideReason(int length)
    {
        var builder = InAssessment().WithDateOfLoss(UncoveredLoss).WithReserve(CostType.Indemnity, 3000.00m);
        var claim = builder.Build();

        var result = claim.Approve(Ada, builder.Terms, new string('r', length), Ctx());

        AssertRefused(result, "REASON_LENGTH_INVALID", claim);
        Assert.Equal("coverageOverrideReason", result.Error.Details["field"]);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(1000)]
    public void Alert_active_with_an_override_reason_of_10_or_1000_characters_is_accepted(int length)
    {
        var builder = InAssessment().WithDateOfLoss(UncoveredLoss).WithReserve(CostType.Indemnity, 3000.00m);
        var claim = builder.Build();

        Assert.True(claim.Approve(Ada, builder.Terms, new string('r', length), Ctx()).IsSuccess);
    }

    [Fact]
    public void Alert_active_with_an_override_reason_approves_and_records_the_reason_and_coverage_fact_true()
    {
        // AC-18.4; R3-5: the Approved event records the fact coverageAlert = "true".
        var builder = InAssessment().WithDateOfLoss(UncoveredLoss).WithReserve(CostType.Indemnity, 3000.00m);
        var claim = builder.Build();

        var result = claim.Approve(Ada, builder.Terms, OverrideReason, Ctx());

        Assert.True(result.IsSuccess);
        Assert.Equal(ClaimStatus.Approved, claim.Status);
        var evt = Assert.IsType<ClaimApproved>(result.Value);
        Assert.Equal(OverrideReason, evt.Reason);
        Assert.Equal("true", evt.Summary.Facts[AuditFields.CoverageAlert]);
        Assert.IsType<ApprovedLetterFacts>(evt.Letter);
    }

    [Fact]
    public void Cancelled_policy_raises_the_alert_on_the_cancellation_date()
    {
        var terms = new PolicyTermsBuilder().WithCancellation(ClaimBuilder.DefaultDateOfLoss).Build();
        var claim = new ClaimBuilder(terms)
            .WithStatus(ClaimStatus.InAssessment)
            .WithAssignee(Ada.UserId)
            .WithReserve(CostType.Indemnity, 3000.00m)
            .Build();

        AssertRefused(claim.Approve(Ada, terms, null, Ctx()), "COVERAGE_OVERRIDE_REQUIRED", claim);
    }

    [Theory]
    [InlineData("short")]
    [InlineData(OverrideReason)]
    public void Without_an_alert_no_reason_is_taken_and_any_text_given_is_ignored(string reason)
    {
        var builder = InAssessment().WithReserve(CostType.Indemnity, 3000.00m);
        var claim = builder.Build();

        var result = claim.Approve(Ada, builder.Terms, reason, Ctx());

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value.Reason);
        Assert.Equal("false", result.Value.Summary.Facts[AuditFields.CoverageAlert]);
    }

    [Fact]
    public void Override_reason_is_checked_before_Indemnity_outstanding()
    {
        var builder = InAssessment().WithDateOfLoss(UncoveredLoss);
        var claim = builder.Build();

        AssertRefused(claim.Approve(Ada, builder.Terms, null, Ctx()), "COVERAGE_OVERRIDE_REQUIRED", claim);
        AssertRefused(claim.Approve(Ada, builder.Terms, OverrideReason, Ctx()), "INDEMNITY_OUTSTANDING_REQUIRED", claim);
    }

    [Theory]
    [InlineData(ClaimStatus.Lodged)]
    [InlineData(ClaimStatus.AwaitingInformation)]
    [InlineData(ClaimStatus.Approved)]
    public void Approving_outside_InAssessment_is_refused_with_INVALID_TRANSITION_and_the_allowed_actions(ClaimStatus status)
    {
        // AC-18.6; the status is checked before the inputs (alert and no reason, no reserve).
        var builder = new ClaimBuilder().WithStatus(status).WithAssignee(Ada.UserId).WithDateOfLoss(UncoveredLoss);
        var claim = builder.Build();

        var result = claim.Approve(Ada, builder.Terms, null, Ctx());

        Assert.Equal("INVALID_TRANSITION", result.Error.Code);
        Assert.Equal(status, result.Error.Details["status"]);
        Assert.Equal(status, claim.Status);
        Assert.Equal(1, claim.Version);
    }

    [Fact]
    public void Guards_run_role_closed_assignee_status_then_inputs()
    {
        var terms = new PolicyTermsBuilder().Build();

        Assert.Equal("ROLE_NOT_PERMITTED", Claim(ClaimStatus.Closed, Ben).Approve(Max, terms, null, Ctx(Ben)).Error.Code);
        Assert.Equal("CLAIM_CLOSED", Claim(ClaimStatus.Closed, Ben).Approve(Ada, terms, null, Ctx(Ben)).Error.Code);
        Assert.Equal("NOT_ASSIGNEE", Claim(ClaimStatus.Approved, Ben).Approve(Ada, terms, null, Ctx(Ben)).Error.Code);
        Assert.Equal("INVALID_TRANSITION", Claim(ClaimStatus.Approved, Ada).Approve(Ada, terms, null, Ctx(Ada)).Error.Code);
        Assert.Equal("COVERAGE_OVERRIDE_REQUIRED", Claim(ClaimStatus.InAssessment, Ada).Approve(Ada, terms, null, Ctx(Ada)).Error.Code);
    }

    [Fact]
    public void Non_assignee_is_refused_with_NOT_ASSIGNEE_naming_the_assignee()
    {
        var builder = new ClaimBuilder()
            .WithStatus(ClaimStatus.InAssessment)
            .WithAssignee(Ben.UserId)
            .WithReserve(CostType.Indemnity, 3000.00m);
        var claim = builder.Build();

        var result = claim.Approve(Ada, builder.Terms, null, Ctx(Ben));

        AssertRefused(result, "NOT_ASSIGNEE", claim);
        Assert.Same(Ben, result.Error.Details["assignee"]);
    }

    [Fact]
    public void Null_terms_throw()
    {
        var claim = InAssessment().Build();

        Assert.Throws<ArgumentNullException>(() => claim.Approve(Ada, null!, null, Ctx()));
    }

    private static ClaimBuilder InAssessment() =>
        new ClaimBuilder().WithStatus(ClaimStatus.InAssessment).WithAssignee(Ada.UserId);

    /// <summary>A claim with the coverage alert active and nothing reserved, so every input guard would refuse.</summary>
    private static Claim Claim(ClaimStatus status, Actor assignee) =>
        new ClaimBuilder().WithStatus(status).WithAssignee(assignee.UserId).WithDateOfLoss(UncoveredLoss).Build();

    private static CommandContext Ctx(Actor? assignee = null)
    {
        var builder = new CommandContextBuilder();
        return assignee is null ? builder.Build() : builder.WithAssignee(assignee).Build();
    }

    private static void AssertRefused(Result<ClaimDomainEvent> result, string code, Claim claim)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(code, result.Error.Code);
        Assert.Equal(ClaimStatus.InAssessment, claim.Status);
        Assert.Equal(1, claim.Version);
    }
}
