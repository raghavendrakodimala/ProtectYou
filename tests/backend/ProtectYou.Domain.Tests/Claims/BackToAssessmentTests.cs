using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Domain.Tests.Support;

namespace ProtectYou.Domain.Tests.Claims;

/// <summary>
/// Back to assessment (T2.05; LLD-3.1 T5, INV-11, INV-35, INV-36; LLD-2.10 <c>BackToAssessment</c>; FR-28,
/// AC-19.1…19.3, EC-47): the assignee moves an <c>Approved</c> claim back to <c>InAssessment</c> with a 10–1000
/// character reason; refused with <c>PAYMENT_PENDING</c> while an Indemnity payment is waiting; a waiting Expense
/// payment does not block; no letter.
/// </summary>
public sealed class BackToAssessmentTests
{
    private const string Reason = "New evidence on cause of loss";

    private static readonly Actor Ada = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a1"), "Ada Adjuster", Role.Adjuster);
    private static readonly Actor Ben = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a2"), "Ben Adjuster", Role.Adjuster);
    private static readonly Actor Max = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a3"), "Max Manager", Role.Manager);

    [Fact]
    public void Assignee_moves_an_approved_claim_with_no_waiting_payment_back_to_assessment()
    {
        // AC-19.1
        var claim = Approved().WithVersion(4).Build();

        var result = claim.BackToAssessment(Ada, Reason, Ctx());

        Assert.True(result.IsSuccess);
        Assert.Equal(ClaimStatus.InAssessment, claim.Status);
        Assert.Equal(Ada.UserId, claim.AssigneeId);
        Assert.Equal(5, claim.Version);
    }

    [Fact]
    public void Event_is_MovedBackToAssessment_with_reason_status_change_no_letter_and_a_claim_link()
    {
        var claim = Approved().Build();

        var evt = Assert.IsType<MovedBackToAssessment>(claim.BackToAssessment(Ada, Reason, Ctx()).Value);

        Assert.Equal(AuditEventType.BackToAssessment, evt.Type);
        Assert.Equal(ClaimStatus.Approved, evt.StatusBefore);
        Assert.Equal(ClaimStatus.InAssessment, evt.StatusAfter);
        Assert.Equal(Reason, evt.Reason);
        Assert.Null(evt.Letter);
        Assert.Null(evt.DuplicateOriginal);
        Assert.Equal(LinkedEntityType.Claim, evt.Link!.EntityType);
        Assert.Equal(claim.Id, evt.Link.EntityId);
        var change = Assert.Single(evt.Summary.Changes);
        Assert.Equal(AuditFields.Status, change.Field);
        Assert.Equal("Approved", change.Before);
        Assert.Equal("InAssessment", change.After);
        Assert.Empty(evt.Summary.Facts);
    }

    [Fact]
    public void Waiting_Indemnity_payment_is_refused_with_PAYMENT_PENDING()
    {
        // AC-19.2
        var claim = Approved().WithPayment(p => p.WithGross(500.00m)).Build();

        var result = claim.BackToAssessment(Ada, Reason, Ctx());

        AssertRefused(result, "PAYMENT_PENDING", claim);
    }

    [Fact]
    public void Waiting_Expense_payment_alone_does_not_block()
    {
        // AC-19.3
        var claim = Approved()
            .WithReserve(CostType.Expense, 400.00m)
            .WithPayment(p => p.WithCostType(CostType.Expense).WithGross(200.00m))
            .Build();

        var result = claim.BackToAssessment(Ada, Reason, Ctx());

        Assert.True(result.IsSuccess);
        Assert.Equal(ClaimStatus.InAssessment, claim.Status);
    }

    [Theory]
    [InlineData(PaymentStatus.Confirmed)]
    [InlineData(PaymentStatus.Failed)]
    [InlineData(PaymentStatus.Cancelled)]
    public void Indemnity_payments_that_are_not_waiting_do_not_block(PaymentStatus status)
    {
        var claim = Approved().WithPayment(p => p.WithGross(500.00m).WithStatus(status)).Build();

        Assert.True(claim.BackToAssessment(Ada, Reason, Ctx()).IsSuccess);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(9)]
    [InlineData(1001)]
    public void Reason_outside_10_to_1000_is_refused_with_REASON_LENGTH_INVALID_naming_the_reason_field(int? length)
    {
        var claim = Approved().Build();
        var reason = length is null ? null : new string('r', length.Value);

        var result = claim.BackToAssessment(Ada, reason, Ctx());

        AssertRefused(result, "REASON_LENGTH_INVALID", claim);
        Assert.Equal("reason", result.Error.Details["field"]);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(1000)]
    public void Reason_of_10_or_1000_characters_is_accepted(int length)
    {
        Assert.True(Approved().Build().BackToAssessment(Ada, new string('r', length), Ctx()).IsSuccess);
    }

    [Fact]
    public void Reason_is_checked_before_the_waiting_payment()
    {
        var claim = Approved().WithPayment(p => p.WithGross(500.00m)).Build();

        AssertRefused(claim.BackToAssessment(Ada, "short", Ctx()), "REASON_LENGTH_INVALID", claim);
    }

    [Theory]
    [InlineData(ClaimStatus.Lodged)]
    [InlineData(ClaimStatus.InAssessment)]
    [InlineData(ClaimStatus.AwaitingInformation)]
    public void Outside_Approved_is_refused_with_INVALID_TRANSITION(ClaimStatus status)
    {
        // The status is checked before the inputs (no reason).
        var claim = new ClaimBuilder().WithStatus(status).WithAssignee(Ada.UserId).Build();

        var result = claim.BackToAssessment(Ada, null, Ctx());

        Assert.Equal("INVALID_TRANSITION", result.Error.Code);
        Assert.Equal(status, result.Error.Details["status"]);
        Assert.Equal(status, claim.Status);
        Assert.Equal(1, claim.Version);
    }

    [Fact]
    public void Guards_run_role_closed_assignee_status_then_inputs()
    {
        Assert.Equal("ROLE_NOT_PERMITTED", Claim(ClaimStatus.Closed, Ben).BackToAssessment(Max, null, Ctx(Ben)).Error.Code);
        Assert.Equal("CLAIM_CLOSED", Claim(ClaimStatus.Closed, Ben).BackToAssessment(Ada, null, Ctx(Ben)).Error.Code);
        Assert.Equal("NOT_ASSIGNEE", Claim(ClaimStatus.InAssessment, Ben).BackToAssessment(Ada, null, Ctx(Ben)).Error.Code);
        Assert.Equal("INVALID_TRANSITION", Claim(ClaimStatus.InAssessment, Ada).BackToAssessment(Ada, null, Ctx(Ada)).Error.Code);
        Assert.Equal("REASON_LENGTH_INVALID", Claim(ClaimStatus.Approved, Ada).BackToAssessment(Ada, null, Ctx(Ada)).Error.Code);
        Assert.Equal("PAYMENT_PENDING", Claim(ClaimStatus.Approved, Ada).BackToAssessment(Ada, Reason, Ctx(Ada)).Error.Code);
    }

    [Fact]
    public void Non_assignee_is_refused_with_NOT_ASSIGNEE_naming_the_assignee()
    {
        var claim = new ClaimBuilder().WithStatus(ClaimStatus.Approved).WithAssignee(Ben.UserId).Build();

        var result = claim.BackToAssessment(Ada, Reason, Ctx(Ben));

        AssertRefused(result, "NOT_ASSIGNEE", claim);
        Assert.Same(Ben, result.Error.Details["assignee"]);
    }

    private static ClaimBuilder Approved() =>
        new ClaimBuilder()
            .WithStatus(ClaimStatus.Approved)
            .WithAssignee(Ada.UserId)
            .WithReserve(CostType.Indemnity, 3000.00m);

    /// <summary>A claim with a waiting Indemnity payment, so every input guard would refuse.</summary>
    private static Claim Claim(ClaimStatus status, Actor assignee) =>
        new ClaimBuilder()
            .WithStatus(status)
            .WithAssignee(assignee.UserId)
            .WithReserve(CostType.Indemnity, 3000.00m)
            .WithPayment(p => p.WithGross(500.00m))
            .Build();

    private static CommandContext Ctx(Actor? assignee = null)
    {
        var builder = new CommandContextBuilder();
        return assignee is null ? builder.Build() : builder.WithAssignee(assignee).Build();
    }

    private static void AssertRefused(Result<ClaimDomainEvent> result, string code, Claim claim)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(code, result.Error.Code);
        Assert.Equal(ClaimStatus.Approved, claim.Status);
        Assert.Equal(1, claim.Version);
    }
}
