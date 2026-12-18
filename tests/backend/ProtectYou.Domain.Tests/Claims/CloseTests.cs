using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Domain.Tests.Support;

namespace ProtectYou.Domain.Tests.Claims;

/// <summary>
/// Close (T2.10; LLD-3.1 T6–T9, INV-12…INV-17, INV-35; LLD-2.5 guard order; SQ-05; LLD-2.10 <c>Closed</c>; FR-29…FR-33,
/// FR-36; AC-20.x…AC-23.x): the outcome rules against the status and the Confirmed Indemnity paid, one negative
/// <c>Release</c> per cost type with something outstanding, follow-up cleared, assignee kept or set, and the
/// <see cref="ClaimClosed"/> event with its summary, the T2.13 <see cref="DeclinedLetterFacts"/> (Declined) and the
/// duplicate original (Duplicate).
/// </summary>
public sealed class CloseTests
{
    private const string Explanation = "Wear and tear is excluded under section 4 of your policy.";
    private const string WithdrawText = "Claimant phoned to withdraw the claim";
    private const string DuplicateText = "Same collision reported twice";

    private static readonly Actor Ada = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a1"), "Ada Adjuster", Role.Adjuster);
    private static readonly Actor Ben = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a2"), "Ben Adjuster", Role.Adjuster);
    private static readonly Actor Max = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a3"), "Max Manager", Role.Manager);
    private static readonly Currency Gbp = new(PolicyTermsBuilder.DefaultCurrency);
    private static readonly DateOnly FollowUp = new(2026, 2, 10);

    /// <summary>A date of loss after the default expiry (2026-05-31): the coverage alert is active.</summary>
    private static readonly DateOnly UncoveredLoss = PolicyTermsBuilder.DefaultExpiry.AddDays(1);

    private static readonly CloseRequest Settled = new(ClosureOutcome.Settled, null, null, null, null);
    private static readonly CloseRequest Declined = new(ClosureOutcome.Declined, "Excluded", Explanation, null, null);
    private static readonly CloseRequest Withdrawn = new(ClosureOutcome.Withdrawn, null, null, WithdrawText, null);
    private static readonly CloseRequest Duplicate = new(ClosureOutcome.Duplicate, null, null, DuplicateText, "UK-MOT-000123");

    public static TheoryData<ClosureOutcome> AllOutcomes =>
        [ClosureOutcome.Settled, ClosureOutcome.Declined, ClosureOutcome.Withdrawn, ClosureOutcome.Duplicate];

    public static TheoryData<ClosureOutcome> UnsettledOutcomes =>
        [ClosureOutcome.Declined, ClosureOutcome.Withdrawn, ClosureOutcome.Duplicate];

    [Fact]
    public void Settled_closes_with_one_release_per_cost_type_follow_up_cleared_and_assignee_kept()
    {
        // AC-20.1, AC-20.2, INV-14, INV-17
        var builder = SettleableClaim().WithVersion(12);
        var claim = builder.Build();
        var movementsBefore = claim.ReserveMovements.Count;

        var result = claim.Close(Ada, Settled, builder.Terms, null, Ctx());

        Assert.True(result.IsSuccess);
        Assert.Equal(ClaimStatus.Closed, claim.Status);
        Assert.Equal(ClosureOutcome.Settled, claim.Closure!.Outcome);
        Assert.Null(claim.FollowUpDate);
        Assert.Equal(Ada.UserId, claim.AssigneeId);
        Assert.Equal(13, claim.Version);
        var releases = claim.ReserveMovements.Skip(movementsBefore).ToList();
        Assert.Collection(
            releases,
            m =>
            {
                Assert.Equal(CostType.Indemnity, m.CostType);
                Assert.Equal(ReserveMovementKind.Release, m.Kind);
                Assert.Equal(InGbp(-1200.00m), m.Delta);
                Assert.Equal(InGbp(1800.00m), m.ResultingTotal);
                Assert.Equal(Ada.UserId, m.ActorId);
                Assert.Equal(CommandContextBuilder.DefaultNow, m.OccurredAt);
            },
            m =>
            {
                Assert.Equal(CostType.Expense, m.CostType);
                Assert.Equal(ReserveMovementKind.Release, m.Kind);
                Assert.Equal(InGbp(-250.00m), m.Delta);
                Assert.Equal(InGbp(250.00m), m.ResultingTotal);
            });
        var financials = claim.Financials(builder.Terms);
        Assert.Equal(Money.Zero(Gbp), financials.Indemnity.Outstanding);
        Assert.Equal(Money.Zero(Gbp), financials.Expense.Outstanding);
    }

    [Fact]
    public void Each_release_movement_delta_is_the_ReleasesOnClose_amount_unchanged()
    {
        // R7.5-1: Delta = CostTypeRelease.Amount (negative); the summary carries the positive amount.
        var builder = SettleableClaim();
        var claim = builder.Build();
        var expected = claim.ReleasesOnClose();
        var movementsBefore = claim.ReserveMovements.Count;

        claim.Close(Ada, Settled, builder.Terms, null, Ctx());

        var releases = claim.ReserveMovements.Skip(movementsBefore).ToList();
        Assert.Equal(expected.Select(r => (r.CostType, r.Amount)), releases.Select(m => (m.CostType, m.Delta)));
    }

    [Fact]
    public void Settled_event_is_ClaimClosed_with_status_outcome_releases_and_cleared_follow_up_and_no_letter()
    {
        // LLD-2.10 Closed; SQ-05 "ClaimClosed with releases, no letter facts".
        var builder = SettleableClaim();
        var claim = builder.Build();
        var movementsBefore = claim.ReserveMovements.Count;

        var evt = Assert.IsType<ClaimClosed>(claim.Close(Ada, Settled, builder.Terms, null, Ctx()).Value);

        var indemnityRelease = claim.ReserveMovements[movementsBefore];
        var expenseRelease = claim.ReserveMovements[movementsBefore + 1];
        Assert.Equal(AuditEventType.Closed, evt.Type);
        Assert.Equal(ClaimStatus.Approved, evt.StatusBefore);
        Assert.Equal(ClaimStatus.Closed, evt.StatusAfter);
        Assert.Null(evt.Reason);
        Assert.Null(evt.Letter);
        Assert.Null(evt.DuplicateOriginal);
        Assert.Equal(LinkedEntityType.Claim, evt.Link!.EntityType);
        Assert.Equal(claim.Id, evt.Link.EntityId);
        Assert.Collection(
            evt.Summary.Changes,
            c => AssertChange(c, AuditFields.Status, "Approved", "Closed"),
            c => AssertChange(c, AuditFields.Release(1, AuditFields.ReleasePartAmount), null, "GBP 1200.00"),
            c => AssertChange(c, AuditFields.Release(2, AuditFields.ReleasePartAmount), null, "GBP 250.00"),
            c => AssertChange(c, AuditFields.FollowUpDate, "2026-02-10", null));
        Assert.Equal(
            new Dictionary<string, string>
            {
                [AuditFields.Outcome] = "Settled",
                [AuditFields.Release(1, AuditFields.ReleasePartCostType)] = "Indemnity",
                [AuditFields.Release(1, AuditFields.ReleasePartMovementId)] = indemnityRelease.Id.ToString("D"),
                [AuditFields.Release(2, AuditFields.ReleasePartCostType)] = "Expense",
                [AuditFields.Release(2, AuditFields.ReleasePartMovementId)] = expenseRelease.Id.ToString("D"),
            },
            evt.Summary.Facts);
    }

    [Fact]
    public void Every_release_movement_carries_the_event_audit_event_id()
    {
        // LLD-2.2 "Audit event id of a claim command".
        var builder = SettleableClaim();
        var claim = builder.Build();
        var movementsBefore = claim.ReserveMovements.Count;

        var evt = claim.Close(Ada, Settled, builder.Terms, null, Ctx()).Value;

        Assert.NotEqual(Guid.Empty, evt.AuditEventId);
        Assert.Equal(7, evt.AuditEventId.Version);
        var releases = claim.ReserveMovements.Skip(movementsBefore).ToList();
        Assert.Equal(2, releases.Count);
        Assert.All(releases, m => Assert.Equal(evt.AuditEventId, m.AuditEventId));
    }

    [Fact]
    public void No_zero_release_for_a_cost_type_with_nothing_outstanding()
    {
        // AC-20.6, EC-49: Expense never reserved.
        var builder = Approved()
            .WithReserve(CostType.Indemnity, 3000.00m)
            .WithPayment(p => p.WithGross(1800.00m).WithStatus(PaymentStatus.Confirmed));
        var claim = builder.Build();

        claim.Close(Ada, Settled, builder.Terms, null, Ctx());

        var release = Assert.Single(claim.ReserveMovements, m => m.Kind == ReserveMovementKind.Release);
        Assert.Equal(CostType.Indemnity, release.CostType);
        Assert.Equal(InGbp(-1200.00m), release.Delta);
    }

    [Fact]
    public void No_release_at_all_when_reserves_equal_paid()
    {
        // AC-20.6, EC-49: Expense reserve equal to Expense paid, Indemnity fully paid.
        var builder = Approved()
            .WithReserve(CostType.Indemnity, 1800.00m)
            .WithReserve(CostType.Expense, 250.00m)
            .WithPayment(p => p.WithGross(1800.00m).WithStatus(PaymentStatus.Confirmed))
            .WithPayment(p => p.WithCostType(CostType.Expense).WithGross(250.00m).WithStatus(PaymentStatus.Confirmed));
        var claim = builder.Build();

        var evt = claim.Close(Ada, Settled, builder.Terms, null, Ctx()).Value;

        Assert.DoesNotContain(claim.ReserveMovements, m => m.Kind == ReserveMovementKind.Release);
        Assert.DoesNotContain(evt.Summary.Facts.Keys, k => k.StartsWith("release.", StringComparison.Ordinal));
    }

    [Fact]
    public void Settled_with_no_Confirmed_Indemnity_is_refused_with_OUTCOME_MISMATCH()
    {
        // AC-20.3: a Failed or Cancelled Indemnity payment is not paid; Expense paid does not count.
        var builder = Approved()
            .WithReserve(CostType.Indemnity, 3000.00m)
            .WithReserve(CostType.Expense, 500.00m)
            .WithPayment(p => p.WithGross(1000.00m).WithStatus(PaymentStatus.Failed))
            .WithPayment(p => p.WithGross(900.00m).WithStatus(PaymentStatus.Cancelled))
            .WithPayment(p => p.WithCostType(CostType.Expense).WithGross(250.00m).WithStatus(PaymentStatus.Confirmed));
        var claim = builder.Build();

        AssertRefused(claim, c => c.Close(Ada, Settled, builder.Terms, null, Ctx()), "OUTCOME_MISMATCH");
    }

    [Theory]
    [MemberData(nameof(UnsettledOutcomes))]
    public void Declined_Withdrawn_or_Duplicate_with_Confirmed_Indemnity_is_refused_with_OUTCOME_MISMATCH(ClosureOutcome outcome)
    {
        // AC-21.7, EC-22 (including a reopened claim with Indemnity paid).
        var builder = Approved()
            .WithReopenCount(1)
            .WithReserve(CostType.Indemnity, 3000.00m)
            .WithPayment(p => p.WithGross(1000.00m).WithStatus(PaymentStatus.Confirmed));
        var claim = builder.Build();

        AssertRefused(
            claim,
            c => c.Close(Ada, Request(outcome), builder.Terms, ValidOriginal(builder), Ctx(ClosureDetailsTests.DeclineSnapshot())),
            "OUTCOME_MISMATCH");
    }

    [Theory]
    [MemberData(nameof(AllOutcomes))]
    public void A_Requested_payment_of_either_cost_type_is_refused_with_PAYMENT_PENDING(ClosureOutcome outcome)
    {
        // AC-20.4, INV-12
        foreach (var costType in (CostType[])[CostType.Indemnity, CostType.Expense])
        {
            var builder = SettleableClaim().WithPayment(p => p.WithCostType(costType).WithGross(100.00m));
            var claim = builder.Build();

            AssertRefused(
                claim,
                c => c.Close(Ada, Request(outcome), builder.Terms, ValidOriginal(builder), Ctx(ClosureDetailsTests.DeclineSnapshot())),
                "PAYMENT_PENDING");
        }
    }

    [Fact]
    public void PAYMENT_PENDING_comes_before_the_close_details()
    {
        // LLD-2.5: a close with a waiting payment always says "A payment is waiting…" (AC-20.4).
        var builder = Approved().WithPayment(p => p.WithCostType(CostType.Expense).WithGross(100.00m));
        var claim = builder.Build();
        var noDetails = new CloseRequest(ClosureOutcome.Declined, null, null, null, null);

        AssertRefused(claim, c => c.Close(Ada, noDetails, builder.Terms, null, Ctx()), "PAYMENT_PENDING");
    }

    [Fact]
    public void Close_details_come_before_OUTCOME_MISMATCH()
    {
        var builder = Approved()
            .WithReserve(CostType.Indemnity, 3000.00m)
            .WithPayment(p => p.WithGross(1000.00m).WithStatus(PaymentStatus.Confirmed));
        var claim = builder.Build();
        var noText = new CloseRequest(ClosureOutcome.Withdrawn, null, null, null, null);

        AssertRefused(claim, c => c.Close(Ada, noText, builder.Terms, null, Ctx()), "REASON_LENGTH_INVALID");
    }

    [Theory]
    [InlineData(ClaimStatus.InAssessment)]
    [InlineData(ClaimStatus.AwaitingInformation)]
    [InlineData(ClaimStatus.Lodged)]
    public void Settled_outside_Approved_is_refused_with_INVALID_TRANSITION_and_the_allowed_actions(ClaimStatus status)
    {
        // AC-20.5, AC-23.2, INV-13: status is checked before the payments.
        var builder = new ClaimBuilder()
            .WithStatus(status)
            .WithAssignee(status == ClaimStatus.Lodged ? null : Ada.UserId)
            .WithReserve(CostType.Indemnity, 3000.00m)
            .WithPayment(p => p.WithGross(1000.00m).WithStatus(PaymentStatus.Confirmed))
            .WithPayment(p => p.WithGross(100.00m));
        var claim = builder.Build();

        var result = AssertRefused(claim, c => c.Close(Ada, Settled, builder.Terms, null, Ctx()), "INVALID_TRANSITION");

        Assert.Equal(status, result.Error.Details["status"]);
        var allowed = Assert.IsAssignableFrom<IReadOnlySet<ClaimAction>>(result.Error.Details["allowedActions"]);
        Assert.DoesNotContain(ClaimAction.CloseSettled, allowed);
    }

    [Fact]
    public void Settled_after_a_late_invoice_reopen_closes_with_no_Indemnity_movement()
    {
        // INV-13, H50, AC-18.5: Indemnity reserve equals paid; only the Expense remainder is released.
        var builder = Approved()
            .WithReopenCount(1)
            .WithReserve(CostType.Indemnity, 2000.00m)
            .WithReserve(CostType.Expense, 400.00m)
            .WithPayment(p => p.WithGross(2000.00m).WithStatus(PaymentStatus.Confirmed))
            .WithPayment(p => p.WithCostType(CostType.Expense).WithGross(300.00m).WithStatus(PaymentStatus.Confirmed));
        var claim = builder.Build();

        var result = claim.Close(Ada, Settled, builder.Terms, null, Ctx());

        Assert.True(result.IsSuccess);
        var release = Assert.Single(claim.ReserveMovements, m => m.Kind == ReserveMovementKind.Release);
        Assert.Equal(CostType.Expense, release.CostType);
        Assert.Equal(InGbp(-100.00m), release.Delta);
    }

    [Fact]
    public void The_H51_excess_warning_never_blocks_close()
    {
        // H51, LD-22, EXCESS-WARNING: A (excess 500.00) failed, B (no excess) Confirmed → warning 500.00.
        var terms = new PolicyTermsBuilder().WithExcess(500.00m).Build();
        var builder = new ClaimBuilder(terms)
            .WithStatus(ClaimStatus.Approved)
            .WithAssignee(Ada.UserId)
            .WithReserve(CostType.Indemnity, 2500.00m)
            .WithPayment(p => p.WithGross(1500.00m).WithExcessApplied(500.00m).WithStatus(PaymentStatus.Failed))
            .WithPayment(p => p.WithGross(800.00m).WithStatus(PaymentStatus.Confirmed));
        var claim = builder.Build();
        Assert.Equal(InGbp(500.00m), claim.Financials(terms).ExcessNotYetDeducted);

        var result = claim.Close(Ada, Settled, terms, null, Ctx());

        Assert.True(result.IsSuccess);
        Assert.Equal(ClaimStatus.Closed, claim.Status);
    }

    [Fact]
    public void Declined_closes_with_release_and_carries_the_T2_13_DeclinedLetterFacts()
    {
        // AC-21.1, TA-H05, LD-27: the letter facts carry the reason code and the market, never a label.
        var builder = InAssessment().WithReserve(CostType.Indemnity, 3000.00m);
        var claim = builder.Build();

        var evt = Assert.IsType<ClaimClosed>(claim.Close(Ada, Declined, builder.Terms, null, Ctx(ClosureDetailsTests.DeclineSnapshot())).Value);

        Assert.Equal(ClaimStatus.Closed, claim.Status);
        Assert.Equal(ClosureOutcome.Declined, claim.Closure!.Outcome);
        Assert.Equal("Excluded", claim.Closure.DeclineReason);
        Assert.Equal(Explanation, claim.Closure.CustomerExplanation);
        Assert.Equal(InGbp(-3000.00m), Assert.Single(claim.ReserveMovements, m => m.Kind == ReserveMovementKind.Release).Delta);
        Assert.Equal(Explanation, evt.Reason);
        Assert.Equal(ClaimStatus.InAssessment, evt.StatusBefore);
        var letter = Assert.IsType<DeclinedLetterFacts>(evt.Letter);
        Assert.Equal(LetterTriggers.Declined, letter.Trigger);
        Assert.Equal(claim.Number, letter.ClaimNumber);
        Assert.Equal(claim.Market, letter.Market);
        Assert.Equal(claim.Claimant.Id, letter.ClaimantId);
        Assert.Equal(claim.Claimant.Name, letter.ClaimantName);
        Assert.Equal("Excluded", letter.DeclineReasonCode);
        Assert.Equal(Explanation, letter.CustomerExplanation);
        Assert.Equal("Declined", evt.Summary.Facts[AuditFields.Outcome]);
        Assert.Equal("Excluded", evt.Summary.Facts[AuditFields.DeclineReason]);
        Assert.Null(evt.DuplicateOriginal);
    }

    [Fact]
    public void Declined_with_Expense_paid_and_no_Indemnity_paid_closes_and_keeps_Expense_paid()
    {
        // AC-21.8
        var builder = InAssessment()
            .WithReserve(CostType.Expense, 250.00m)
            .WithPayment(p => p.WithCostType(CostType.Expense).WithGross(250.00m).WithStatus(PaymentStatus.Confirmed));
        var claim = builder.Build();

        var result = claim.Close(Ada, Declined, builder.Terms, null, Ctx(ClosureDetailsTests.DeclineSnapshot()));

        Assert.True(result.IsSuccess);
        Assert.Equal(InGbp(250.00m), claim.Financials(builder.Terms).Expense.Paid);
    }

    [Fact]
    public void Declined_BelowExcess_on_an_Approved_claim_with_no_Indemnity_paid_closes()
    {
        // AC-21.9, EC-10
        var builder = Approved().WithReserve(CostType.Indemnity, 400.00m);
        var claim = builder.Build();
        var request = new CloseRequest(ClosureOutcome.Declined, "BelowExcess", "The repair cost is within your policy excess.", null, null);

        var result = claim.Close(Ada, request, builder.Terms, null, Ctx(ClosureDetailsTests.DeclineSnapshot()));

        Assert.True(result.IsSuccess);
        Assert.IsType<DeclinedLetterFacts>(result.Value.Letter);
    }

    [Fact]
    public void OutsidePolicyPeriod_follows_the_claims_coverage_alert()
    {
        // AC-21.3, AC-21.4: the alert comes from the policy terms and the date of loss.
        var request = new CloseRequest(ClosureOutcome.Declined, "OutsidePolicyPeriod", Explanation, null, null);
        var covered = InAssessment().Build();
        var uncovered = InAssessment().WithDateOfLoss(UncoveredLoss).Build();
        var terms = new PolicyTermsBuilder().Build();

        AssertRefused(
            covered,
            c => c.Close(Ada, request, terms, null, Ctx(ClosureDetailsTests.DeclineSnapshot())),
            "OUTSIDE_POLICY_PERIOD_NOT_ALLOWED");
        Assert.True(uncovered.Close(Ada, request, terms, null, Ctx(ClosureDetailsTests.DeclineSnapshot())).IsSuccess);
    }

    [Fact]
    public void InformationNotProvided_on_an_IN_claim_is_refused_through_configuration()
    {
        // AC-21.5, H42: IN excludes InformationNotProvided (configuration).
        var terms = new PolicyTermsBuilder().WithMarket("IN", "INR").Build();
        var claim = new ClaimBuilder(terms).WithNumber("IN-PRP-000301").WithStatus(ClaimStatus.InAssessment).WithAssignee(Ada.UserId).Build();
        var request = new CloseRequest(ClosureOutcome.Declined, "InformationNotProvided", Explanation, null, null);

        AssertRefused(
            claim,
            c => c.Close(Ada, request, terms, null, Ctx(ClosureDetailsTests.DeclineSnapshot())),
            "DECLINE_REASON_NOT_ALLOWED_IN_MARKET");
    }

    [Fact]
    public void Withdrawn_from_AwaitingInformation_closes_with_the_text_and_no_letter()
    {
        // AC-22.1
        var builder = new ClaimBuilder()
            .WithStatus(ClaimStatus.AwaitingInformation)
            .WithAssignee(Ada.UserId)
            .WithFollowUpDate(FollowUp)
            .WithReserve(CostType.Indemnity, 1500.00m);
        var claim = builder.Build();

        var evt = claim.Close(Ada, Withdrawn, builder.Terms, null, Ctx()).Value;

        Assert.Equal(ClaimStatus.Closed, claim.Status);
        Assert.Equal(ClosureOutcome.Withdrawn, claim.Closure!.Outcome);
        Assert.Equal(WithdrawText, claim.Closure.ReasonText);
        Assert.Null(claim.FollowUpDate);
        Assert.Single(claim.ReserveMovements, m => m.Kind == ReserveMovementKind.Release);
        Assert.Equal(WithdrawText, evt.Reason);
        Assert.Null(evt.Letter);
        Assert.Null(evt.DuplicateOriginal);
    }

    [Fact]
    public void Duplicate_closes_and_carries_the_original_for_DuplicateRecorded()
    {
        // AC-22.2: the original's entry is written by Application from DuplicateOriginal.
        var builder = InAssessment().WithNumber("UK-MOT-000124");
        var claim = builder.Build();
        var original = ValidOriginal(builder);

        var evt = claim.Close(Ada, Duplicate, builder.Terms, original, Ctx()).Value;

        Assert.Equal(ClaimStatus.Closed, claim.Status);
        Assert.Equal(ClosureOutcome.Duplicate, claim.Closure!.Outcome);
        Assert.Equal(original.ClaimId, claim.Closure.DuplicateOfClaimId);
        Assert.Equal(DuplicateText, claim.Closure.ReasonText);
        Assert.Same(original, evt.DuplicateOriginal);
        Assert.Equal(DuplicateText, evt.Reason);
        Assert.Null(evt.Letter);
        Assert.Equal("Duplicate", evt.Summary.Facts[AuditFields.Outcome]);
        Assert.Equal("UK-MOT-000123", evt.Summary.Facts[AuditFields.OriginalClaimNumber]);
    }

    [Fact]
    public void Duplicate_of_an_Approved_claim_with_no_Indemnity_paid_closes()
    {
        // AC-22.4
        var builder = Approved().WithReserve(CostType.Indemnity, 1000.00m);
        var claim = builder.Build();

        Assert.True(claim.Close(Ada, Duplicate, builder.Terms, ValidOriginal(builder), Ctx()).IsSuccess);
    }

    [Fact]
    public void Duplicate_with_an_invalid_original_is_refused_with_DUPLICATE_ORIGINAL_INVALID()
    {
        // AC-22.3: missing, self, another policy, itself a Duplicate.
        var builder = InAssessment();
        var claim = builder.Build();
        var number = ClaimNumber.Normalize("UK-MOT-000123");
        DuplicateCandidate?[] originals =
        [
            null,
            new(claim.Id, claim.PolicyId, null, claim.Number),
            new(Guid.CreateVersion7(), Guid.CreateVersion7(), null, number),
            new(Guid.CreateVersion7(), claim.PolicyId, ClosureOutcome.Duplicate, number),
        ];

        foreach (var original in originals)
        {
            AssertRefused(claim, c => c.Close(Ada, Duplicate, builder.Terms, original, Ctx()), "DUPLICATE_ORIGINAL_INVALID");
        }
    }

    [Fact]
    public void Any_adjuster_closes_an_unassigned_Lodged_claim_and_becomes_its_assignee()
    {
        // AC-23.1, INV-17, INV-02
        var builder = new ClaimBuilder().WithStatus(ClaimStatus.Lodged).WithAssignee(null);
        var claim = builder.Build();

        var evt = claim.Close(Ben, Withdrawn, builder.Terms, null, Ctx()).Value;

        Assert.Equal(ClaimStatus.Closed, claim.Status);
        Assert.Equal(Ben.UserId, claim.AssigneeId);
        Assert.Empty(claim.ReserveMovements);
        Assert.Collection(
            evt.Summary.Changes,
            c => AssertChange(c, AuditFields.Status, "Lodged", "Closed"),
            c => AssertChange(c, AuditFields.Assignee, null, Ben.UserId.ToString("D")));
    }

    [Fact]
    public void A_Manager_is_refused_with_ROLE_NOT_PERMITTED_first()
    {
        // INV-04, LLD-2.5 step 1 (also before NOT_ASSIGNEE and the status).
        var builder = new ClaimBuilder().WithStatus(ClaimStatus.InAssessment).WithAssignee(Ben.UserId);
        var claim = builder.Build();

        AssertRefused(claim, c => c.Close(Max, Settled, builder.Terms, null, Ctx(Ben)), "ROLE_NOT_PERMITTED");
    }

    [Fact]
    public void A_closed_claim_is_refused_with_CLAIM_CLOSED()
    {
        // INV-05
        var builder = new ClaimBuilder().WithStatus(ClaimStatus.Closed).WithAssignee(Ben.UserId);
        var claim = builder.Build();

        AssertRefused(claim, c => c.Close(Ada, Withdrawn, builder.Terms, null, Ctx(Ben)), "CLAIM_CLOSED");
    }

    [Fact]
    public void A_non_assignee_is_refused_with_NOT_ASSIGNEE_before_the_status()
    {
        // INV-03, AC-28.1; Settled from InAssessment would be INVALID_TRANSITION.
        var builder = new ClaimBuilder().WithStatus(ClaimStatus.InAssessment).WithAssignee(Ben.UserId);
        var claim = builder.Build();

        var result = AssertRefused(claim, c => c.Close(Ada, Settled, builder.Terms, null, Ctx(Ben)), "NOT_ASSIGNEE");

        Assert.Same(Ben, result.Error.Details["assignee"]);
    }

    [Fact]
    public void Null_arguments_throw()
    {
        var builder = InAssessment();
        var claim = builder.Build();

        Assert.Throws<ArgumentNullException>(() => claim.Close(null!, Withdrawn, builder.Terms, null, Ctx()));
        Assert.Throws<ArgumentNullException>(() => claim.Close(Ada, null!, builder.Terms, null, Ctx()));
        Assert.Throws<ArgumentNullException>(() => claim.Close(Ada, Withdrawn, null!, null, Ctx()));
        Assert.Throws<ArgumentNullException>(() => claim.Close(Ada, Withdrawn, builder.Terms, null, null!));
    }

    /// <summary>
    /// The AC-20.1 claim: <c>Approved</c>, assigned to Ada, policy excess 0, Indemnity reserve 3,000.00 with 1,800.00
    /// Confirmed, Expense reserve 500.00 with 250.00 Confirmed, follow-up date set.
    /// </summary>
    private static ClaimBuilder SettleableClaim() =>
        Approved()
            .WithFollowUpDate(FollowUp)
            .WithReserve(CostType.Indemnity, 3000.00m)
            .WithReserve(CostType.Expense, 500.00m)
            .WithPayment(p => p.WithGross(1800.00m).WithStatus(PaymentStatus.Confirmed))
            .WithPayment(p => p.WithCostType(CostType.Expense).WithGross(250.00m).WithStatus(PaymentStatus.Confirmed));

    private static ClaimBuilder Approved() =>
        new ClaimBuilder(new PolicyTermsBuilder().WithExcess(0m).Build())
            .WithStatus(ClaimStatus.Approved)
            .WithAssignee(Ada.UserId);

    private static ClaimBuilder InAssessment() =>
        new ClaimBuilder().WithStatus(ClaimStatus.InAssessment).WithAssignee(Ada.UserId);

    private static DuplicateCandidate ValidOriginal(ClaimBuilder builder) =>
        new(Guid.CreateVersion7(), builder.Terms.PolicyId, null, ClaimNumber.Normalize("UK-MOT-000123"));

    private static CloseRequest Request(ClosureOutcome outcome) => outcome switch
    {
        ClosureOutcome.Settled => Settled,
        ClosureOutcome.Declined => Declined,
        ClosureOutcome.Withdrawn => Withdrawn,
        _ => Duplicate,
    };

    private static Money InGbp(decimal amount) => new(amount, Gbp);

    private static CommandContext Ctx(BusinessDefaultsSnapshot defaults) =>
        new CommandContextBuilder().WithDefaults(defaults).Build();

    private static CommandContext Ctx(Actor? assignee = null)
    {
        var builder = new CommandContextBuilder();
        return assignee is null ? builder.Build() : builder.WithAssignee(assignee).Build();
    }

    private static void AssertChange(AuditChange change, string field, string? before, string? after)
    {
        Assert.Equal(field, change.Field);
        Assert.Equal(before, change.Before);
        Assert.Equal(after, change.After);
    }

    /// <summary>Asserts the refusal and that nothing changed (status, version, movements, follow-up, closure, assignee).</summary>
    private static Result<ClaimDomainEvent> AssertRefused(Claim claim, Func<Claim, Result<ClaimDomainEvent>> act, string code)
    {
        var status = claim.Status;
        var version = claim.Version;
        var movements = claim.ReserveMovements.Count;
        var followUp = claim.FollowUpDate;
        var assignee = claim.AssigneeId;

        var result = act(claim);

        Assert.False(result.IsSuccess);
        Assert.Equal(code, result.Error.Code);
        Assert.Equal(status, claim.Status);
        Assert.Equal(version, claim.Version);
        Assert.Equal(movements, claim.ReserveMovements.Count);
        Assert.Equal(followUp, claim.FollowUpDate);
        Assert.Equal(assignee, claim.AssigneeId);
        Assert.Null(claim.Closure);
        return result;
    }
}
