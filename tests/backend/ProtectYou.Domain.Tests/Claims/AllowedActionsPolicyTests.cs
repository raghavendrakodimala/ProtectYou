using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Domain.Tests.Support;

namespace ProtectYou.Domain.Tests.Claims;

/// <summary>
/// Unit tests for <see cref="AllowedActionsPolicy"/> (T2.03; LLD-2.6 both tables, DQ-3, LD-28; DOM-01, DOM-52, DOM-63;
/// FR-07; US-04, US-05, US-42): the claim actions per actor kind (assignee, other adjuster, Manager) per status, the
/// payment actions per payment state, and the Retry reason code.
/// </summary>
public sealed class AllowedActionsPolicyTests
{
    private static readonly Actor Assignee = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a1"), "Assignee", Role.Adjuster);
    private static readonly Actor OtherAdjuster = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a2"), "Other", Role.Adjuster);
    private static readonly Actor Manager = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a3"), "Manager", Role.Manager);

    private static readonly ClaimAction[] Appends =
        [ClaimAction.AddFileNote, ClaimAction.SendRepairerMessage, ClaimAction.LogRepairerReply, ClaimAction.AttachDocument, ClaimAction.EmailClaimant];

    private static readonly ClaimAction[] CloseUnsettled =
        [ClaimAction.CloseDeclined, ClaimAction.CloseWithdrawn, ClaimAction.CloseDuplicate];

    private static readonly ClaimAction[] AssigneeInState =
        [ClaimAction.SetReserve, ClaimAction.SetFollowUpDate, ClaimAction.RequestExpensePayment];

    // LLD-2.6 first table, assignee column, without OpenTransferPage (added only with a waiting payment).
    private static readonly Dictionary<ClaimStatus, ClaimAction[]> AssigneeRow = new()
    {
        [ClaimStatus.InAssessment] =
            [ClaimAction.AskForInformation, ClaimAction.Approve, .. CloseUnsettled, .. AssigneeInState, .. Appends],
        [ClaimStatus.AwaitingInformation] =
            [ClaimAction.RecordInformationReceived, .. CloseUnsettled, .. AssigneeInState, .. Appends],
        [ClaimStatus.Approved] =
        [
            ClaimAction.BackToAssessment, ClaimAction.CloseSettled, .. CloseUnsettled, .. AssigneeInState,
            ClaimAction.RequestIndemnityPayment, .. Appends,
        ],
        [ClaimStatus.Closed] = [ClaimAction.Reopen, .. Appends],
    };

    private static Claim AssignedClaim(ClaimStatus status, Action<ClaimBuilder>? arrange = null)
    {
        var builder = new ClaimBuilder().WithStatus(status).WithAssignee(Assignee.UserId);
        arrange?.Invoke(builder);
        return builder.Build();
    }

    private static void AssertSet<T>(IEnumerable<T> expected, IReadOnlySet<T> actual) =>
        Assert.True(actual.SetEquals(expected), $"Expected [{string.Join(", ", expected)}] but got [{string.Join(", ", actual)}]");

    // ---- Claim actions (For) ----

    [Fact]
    public void Unassigned_Lodged_claim_offers_pick_up_unsettled_closes_and_appends_to_any_adjuster()
    {
        var claim = new ClaimBuilder().Build();

        AssertSet([ClaimAction.PickUp, .. CloseUnsettled, .. Appends], AllowedActionsPolicy.For(claim, OtherAdjuster));
        AssertSet([ClaimAction.PickUp, .. CloseUnsettled, .. Appends], AllowedActionsPolicy.For(claim, Assignee));
    }

    [Theory]
    [InlineData(ClaimStatus.InAssessment)]
    [InlineData(ClaimStatus.AwaitingInformation)]
    [InlineData(ClaimStatus.Approved)]
    [InlineData(ClaimStatus.Closed)]
    public void Assignee_gets_the_assignee_row_without_a_waiting_payment(ClaimStatus status)
    {
        var claim = AssignedClaim(status);

        AssertSet(AssigneeRow[status], AllowedActionsPolicy.For(claim, Assignee));
    }

    [Theory]
    [InlineData(ClaimStatus.InAssessment)]
    [InlineData(ClaimStatus.AwaitingInformation)]
    [InlineData(ClaimStatus.Approved)]
    public void Assignee_gets_OpenTransferPage_only_with_a_waiting_payment(ClaimStatus status)
    {
        var claim = AssignedClaim(status, b => b
            .WithPayment(p => p.WithCostType(CostType.Expense).WithStatus(PaymentStatus.Confirmed))
            .WithPayment(p => p.WithCostType(CostType.Expense).WithStatus(PaymentStatus.Requested)));

        AssertSet([.. AssigneeRow[status], ClaimAction.OpenTransferPage], AllowedActionsPolicy.For(claim, Assignee));
    }

    [Theory]
    [InlineData(PaymentStatus.Confirmed)]
    [InlineData(PaymentStatus.Failed)]
    [InlineData(PaymentStatus.Cancelled)]
    public void No_OpenTransferPage_when_no_payment_is_waiting(PaymentStatus status)
    {
        var claim = AssignedClaim(ClaimStatus.Approved, b => b.WithPayment(p => p.WithStatus(status)));

        Assert.DoesNotContain(ClaimAction.OpenTransferPage, AllowedActionsPolicy.For(claim, Assignee));
    }

    [Fact]
    public void Closed_claim_with_a_leftover_requested_payment_never_offers_OpenTransferPage()
    {
        var claim = AssignedClaim(ClaimStatus.Closed, b => b.WithPayment());

        AssertSet(AssigneeRow[ClaimStatus.Closed], AllowedActionsPolicy.For(claim, Assignee));
    }

    [Theory]
    [InlineData(ClaimStatus.InAssessment)]
    [InlineData(ClaimStatus.AwaitingInformation)]
    [InlineData(ClaimStatus.Approved)]
    public void Other_adjuster_on_an_assigned_open_claim_gets_take_over_and_appends(ClaimStatus status)
    {
        var claim = AssignedClaim(status, b => b.WithPayment());

        AssertSet([ClaimAction.TakeOver, .. Appends], AllowedActionsPolicy.For(claim, OtherAdjuster));
    }

    [Fact]
    public void Any_adjuster_may_reopen_and_append_a_closed_claim()
    {
        var claim = AssignedClaim(ClaimStatus.Closed);

        AssertSet([ClaimAction.Reopen, .. Appends], AllowedActionsPolicy.For(claim, OtherAdjuster));
    }

    [Theory]
    [InlineData(ClaimStatus.Lodged, false)]
    [InlineData(ClaimStatus.InAssessment, true)]
    [InlineData(ClaimStatus.AwaitingInformation, true)]
    [InlineData(ClaimStatus.Approved, true)]
    [InlineData(ClaimStatus.Closed, true)]
    public void Manager_gets_no_claim_action(ClaimStatus status, bool assigned)
    {
        var claim = new ClaimBuilder().WithStatus(status).WithAssignee(assigned ? Assignee.UserId : null).WithPayment().Build();

        Assert.Empty(AllowedActionsPolicy.For(claim, Manager));
    }

    [Fact]
    public void Manager_assigned_by_id_still_gets_no_claim_action()
    {
        var claim = new ClaimBuilder().WithStatus(ClaimStatus.InAssessment).WithAssignee(Manager.UserId).Build();

        Assert.Empty(AllowedActionsPolicy.For(claim, Manager));
    }

    [Theory]
    [InlineData(ClaimStatus.InAssessment)]
    [InlineData(ClaimStatus.AwaitingInformation)]
    [InlineData(ClaimStatus.Closed)]
    public void CloseSettled_never_appears_outside_Approved(ClaimStatus status)
    {
        var claim = AssignedClaim(status);

        Assert.DoesNotContain(ClaimAction.CloseSettled, AllowedActionsPolicy.For(claim, Assignee));
        Assert.DoesNotContain(ClaimAction.CloseSettled, AllowedActionsPolicy.For(claim, OtherAdjuster));
    }

    [Theory]
    [InlineData(ClaimStatus.Lodged)]
    [InlineData(ClaimStatus.InAssessment)]
    [InlineData(ClaimStatus.AwaitingInformation)]
    [InlineData(ClaimStatus.Approved)]
    [InlineData(ClaimStatus.Closed)]
    public void Every_offered_action_is_allowed_by_the_lifecycle(ClaimStatus status)
    {
        var claim = new ClaimBuilder()
            .WithStatus(status)
            .WithAssignee(status == ClaimStatus.Lodged ? null : Assignee.UserId)
            .WithPayment()
            .Build();

        foreach (var actor in new[] { Assignee, OtherAdjuster })
        {
            Assert.All(AllowedActionsPolicy.For(claim, actor), a => Assert.True(ClaimLifecycle.IsAllowed(status, a)));
        }
    }

    // ---- Payment actions (ForPayment) ----

    [Theory]
    [InlineData(ClaimStatus.InAssessment)]
    [InlineData(ClaimStatus.AwaitingInformation)]
    [InlineData(ClaimStatus.Approved)]
    public void Requested_payment_offers_send_simulate_rejection_and_cancel_to_the_assignee(ClaimStatus status)
    {
        var claim = AssignedClaim(status, b => b.WithPayment(p => p.WithCostType(CostType.Expense)));

        AssertSet(
            [PaymentAction.Send, PaymentAction.SimulateBankRejection, PaymentAction.Cancel],
            AllowedActionsPolicy.ForPayment(claim, claim.Payments[0], Assignee));
    }

    [Fact]
    public void Confirmed_payment_offers_record_as_made_in_error()
    {
        var claim = AssignedClaim(ClaimStatus.Approved, b => b.WithPayment(p => p.WithStatus(PaymentStatus.Confirmed)));

        AssertSet([PaymentAction.RecordAsMadeInError], AllowedActionsPolicy.ForPayment(claim, claim.Payments[0], Assignee));
    }

    [Fact]
    public void Cancelled_payment_offers_nothing()
    {
        var claim = AssignedClaim(ClaimStatus.Approved, b => b.WithPayment(p => p.WithStatus(PaymentStatus.Cancelled)));

        Assert.Empty(AllowedActionsPolicy.ForPayment(claim, claim.Payments[0], Assignee));
    }

    [Fact]
    public void Failed_Indemnity_payment_on_an_Approved_claim_offers_retry()
    {
        var claim = AssignedClaim(ClaimStatus.Approved, b => b.WithPayment(p => p.WithStatus(PaymentStatus.Failed)));

        AssertSet([PaymentAction.Retry], AllowedActionsPolicy.ForPayment(claim, claim.Payments[0], Assignee));
    }

    [Theory]
    [InlineData(ClaimStatus.InAssessment)]
    [InlineData(ClaimStatus.AwaitingInformation)]
    [InlineData(ClaimStatus.Approved)]
    public void Failed_Expense_payment_offers_retry_in_every_assignee_state(ClaimStatus status)
    {
        var claim = AssignedClaim(status, b => b.WithPayment(p => p.WithCostType(CostType.Expense).WithStatus(PaymentStatus.Failed)));

        AssertSet([PaymentAction.Retry], AllowedActionsPolicy.ForPayment(claim, claim.Payments[0], Assignee));
    }

    [Theory]
    [InlineData(ClaimStatus.InAssessment)]
    [InlineData(ClaimStatus.AwaitingInformation)]
    public void Failed_Indemnity_payment_on_a_claim_not_Approved_offers_no_retry(ClaimStatus status)
    {
        var claim = AssignedClaim(status, b => b.WithPayment(p => p.WithStatus(PaymentStatus.Failed)));

        Assert.Empty(AllowedActionsPolicy.ForPayment(claim, claim.Payments[0], Assignee));
    }

    [Fact]
    public void Failed_payment_already_retried_offers_nothing()
    {
        var claim = AssignedClaim(ClaimStatus.Approved, b => b
            .WithPayment(p => p.WithStatus(PaymentStatus.Failed))
            .WithPayment());
        PrivateAccess.Set(claim.Payments[1], nameof(Payment.RetryOfPaymentId), (Guid?)claim.Payments[0].Id);

        Assert.Empty(AllowedActionsPolicy.ForPayment(claim, claim.Payments[0], Assignee));
    }

    [Theory]
    [InlineData(PaymentStatus.Requested)]
    [InlineData(PaymentStatus.Confirmed)]
    [InlineData(PaymentStatus.Failed)]
    [InlineData(PaymentStatus.Cancelled)]
    public void Other_adjuster_and_Manager_get_no_payment_action(PaymentStatus status)
    {
        var claim = AssignedClaim(ClaimStatus.Approved, b => b.WithPayment(p => p.WithStatus(status)));

        Assert.Empty(AllowedActionsPolicy.ForPayment(claim, claim.Payments[0], OtherAdjuster));
        Assert.Empty(AllowedActionsPolicy.ForPayment(claim, claim.Payments[0], Manager));
    }

    [Theory]
    [InlineData(PaymentStatus.Requested)]
    [InlineData(PaymentStatus.Confirmed)]
    [InlineData(PaymentStatus.Failed)]
    [InlineData(PaymentStatus.Cancelled)]
    public void Closed_claim_offers_no_payment_action_even_to_its_assignee(PaymentStatus status)
    {
        var claim = AssignedClaim(ClaimStatus.Closed, b => b.WithPayment(p => p.WithCostType(CostType.Expense).WithStatus(status)));

        Assert.Empty(AllowedActionsPolicy.ForPayment(claim, claim.Payments[0], Assignee));
    }

    // ---- Retry reason code (RetryUnavailableReason, LD-28, R7.5-3) ----

    [Theory]
    [InlineData(ClaimStatus.InAssessment)]
    [InlineData(ClaimStatus.AwaitingInformation)]
    public void Failed_Indemnity_payment_on_a_claim_not_Approved_gives_the_reason_code(ClaimStatus status)
    {
        var claim = AssignedClaim(status, b => b.WithPayment(p => p.WithStatus(PaymentStatus.Failed)));

        var reason = AllowedActionsPolicy.RetryUnavailableReason(claim, claim.Payments[0]);

        Assert.Equal(DomainErrors.RetryIndemnityNotApprovedCode, reason);
        Assert.Equal("RETRY_INDEMNITY_NOT_APPROVED", reason);
    }

    [Fact]
    public void Failed_Indemnity_payment_on_a_Closed_claim_gives_no_reason()
    {
        // T2.08 (LLD-2.6 code audit): a closed claim offers no payment action, so no disabled Retry either.
        var claim = AssignedClaim(ClaimStatus.Closed, b => b.WithPayment(p => p.WithStatus(PaymentStatus.Failed)));

        Assert.Null(AllowedActionsPolicy.RetryUnavailableReason(claim, claim.Payments[0]));
    }

    [Fact]
    public void Reason_code_is_a_display_only_catalogue_entry()
    {
        var claim = AssignedClaim(ClaimStatus.InAssessment, b => b.WithPayment(p => p.WithStatus(PaymentStatus.Failed)));

        var reason = AllowedActionsPolicy.RetryUnavailableReason(claim, claim.Payments[0]);

        var entry = Assert.Single(DomainErrors.Catalogue, e => e.Code == reason);
        Assert.True(entry.DisplayOnly);
    }

    [Fact]
    public void Failed_Indemnity_payment_on_an_Approved_claim_gives_no_reason()
    {
        var claim = AssignedClaim(ClaimStatus.Approved, b => b.WithPayment(p => p.WithStatus(PaymentStatus.Failed)));

        Assert.Null(AllowedActionsPolicy.RetryUnavailableReason(claim, claim.Payments[0]));
    }

    [Theory]
    [InlineData(ClaimStatus.InAssessment)]
    [InlineData(ClaimStatus.AwaitingInformation)]
    [InlineData(ClaimStatus.Approved)]
    public void Failed_Expense_payment_gives_no_reason(ClaimStatus status)
    {
        var claim = AssignedClaim(status, b => b.WithPayment(p => p.WithCostType(CostType.Expense).WithStatus(PaymentStatus.Failed)));

        Assert.Null(AllowedActionsPolicy.RetryUnavailableReason(claim, claim.Payments[0]));
    }

    [Theory]
    [InlineData(PaymentStatus.Requested)]
    [InlineData(PaymentStatus.Confirmed)]
    [InlineData(PaymentStatus.Cancelled)]
    public void Indemnity_payment_that_has_not_failed_gives_no_reason(PaymentStatus status)
    {
        var claim = AssignedClaim(ClaimStatus.InAssessment, b => b.WithPayment(p => p.WithStatus(status)));

        Assert.Null(AllowedActionsPolicy.RetryUnavailableReason(claim, claim.Payments[0]));
    }

    [Fact]
    public void Failed_Indemnity_payment_already_retried_gives_no_reason()
    {
        var claim = AssignedClaim(ClaimStatus.InAssessment, b => b
            .WithPayment(p => p.WithStatus(PaymentStatus.Failed))
            .WithPayment(p => p.WithStatus(PaymentStatus.Confirmed)));
        PrivateAccess.Set(claim.Payments[1], nameof(Payment.RetryOfPaymentId), (Guid?)claim.Payments[0].Id);

        Assert.Null(AllowedActionsPolicy.RetryUnavailableReason(claim, claim.Payments[0]));
    }
}
