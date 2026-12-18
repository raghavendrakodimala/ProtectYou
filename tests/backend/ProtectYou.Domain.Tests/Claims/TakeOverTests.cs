using System.Globalization;
using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Domain.Tests.Support;

namespace ProtectYou.Domain.Tests.Claims;

/// <summary>
/// Take over (T2.11; LLD-3.1 T11, INV-19, INV-35; LLD-2.5 guard order; SQ-07; LLD-2.10 <c>TakenOver</c>; FR-42, FR-43,
/// AC-29.x; DOM-106): an adjuster takes over an open claim assigned to someone else with a 10–1000 character reason
/// and becomes the assignee; nothing else changes. Refused for a Manager (<c>ROLE_NOT_PERMITTED</c>) and for a closed
/// claim, an unassigned claim or the actor's own claim (<c>TAKE_OVER_NOT_ALLOWED</c>).
/// </summary>
public sealed class TakeOverTests
{
    private const string Reason = "Ada is on leave until next month";

    private static readonly Actor Ada = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a1"), "Ada Adjuster", Role.Adjuster);
    private static readonly Actor Ben = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a2"), "Ben Adjuster", Role.Adjuster);
    private static readonly Actor Max = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a3"), "Max Manager", Role.Manager);
    private static readonly DateOnly FollowUp = new(2026, 2, 10);

    public static TheoryData<ClaimStatus> OpenAssignedStatuses =>
        [ClaimStatus.InAssessment, ClaimStatus.AwaitingInformation, ClaimStatus.Approved];

    [Theory]
    [MemberData(nameof(OpenAssignedStatuses))]
    public void Adjuster_takes_over_an_open_claim_assigned_to_someone_else_and_nothing_else_changes(ClaimStatus status)
    {
        // AC-29.x, INV-19: follow-up, reserves and payments untouched; the Requested payment stays Requested.
        var builder = AssignedToAda(status).WithVersion(14);
        var claim = builder.Build();
        var movements = claim.ReserveMovements.ToList();
        var financialsBefore = claim.Financials(builder.Terms);

        var result = claim.TakeOver(Ben, Reason, Ctx());

        Assert.True(result.IsSuccess);
        Assert.Equal(Ben.UserId, claim.AssigneeId);
        Assert.Equal(status, claim.Status);
        Assert.Equal(15, claim.Version);
        Assert.Equal(FollowUp, claim.FollowUpDate);
        Assert.Equal(0, claim.ReopenCount);
        Assert.Equal(movements, claim.ReserveMovements);
        var payment = Assert.Single(claim.Payments);
        Assert.Equal(PaymentStatus.Requested, payment.Status);
        var financials = claim.Financials(builder.Terms);
        Assert.Equal(financialsBefore.Expense.Outstanding, financials.Expense.Outstanding);
        Assert.Equal(financialsBefore.RemainingExcess, financials.RemainingExcess);
    }

    [Fact]
    public void Event_is_ClaimTakenOver_with_reason_former_and_new_assignee_and_a_claim_link()
    {
        // LLD-2.10 TakenOver: assignee before/after; reason; link the claim; no status change recorded.
        var claim = AssignedToAda(ClaimStatus.InAssessment).Build();

        var evt = Assert.IsType<ClaimTakenOver>(claim.TakeOver(Ben, Reason, Ctx()).Value);

        Assert.Equal(AuditEventType.TakenOver, evt.Type);
        Assert.Null(evt.StatusBefore);
        Assert.Null(evt.StatusAfter);
        Assert.Equal(Reason, evt.Reason);
        Assert.Null(evt.Letter);
        Assert.Null(evt.DuplicateOriginal);
        Assert.Equal(LinkedEntityType.Claim, evt.Link!.EntityType);
        Assert.Equal(claim.Id, evt.Link.EntityId);
        var change = Assert.Single(evt.Summary.Changes);
        Assert.Equal(AuditFields.Assignee, change.Field);
        Assert.Equal(Ada.UserId.ToString("D"), change.Before);
        Assert.Equal(Ben.UserId.ToString("D"), change.After);
        Assert.Empty(evt.Summary.Facts);
    }

    [Fact]
    public void Event_carries_one_version_7_audit_event_id_allocated_at_ctx_now()
    {
        // G1: one Guid.CreateVersion7(ctx.Now) after the guards.
        var claim = AssignedToAda(ClaimStatus.InAssessment).Build();
        var ctx = Ctx();

        var evt = claim.TakeOver(Ben, Reason, ctx).Value;

        Assert.Equal(7, evt.AuditEventId.Version);
        Assert.Equal(
            ctx.Now.ToUnixTimeMilliseconds(),
            long.Parse(evt.AuditEventId.ToString("N")[..12], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Take_over_needs_no_assignee_in_the_context()
    {
        // Take over replaces the assignee check (LLD-2.5 step 3): the context carries no assignee and nothing throws.
        var claim = AssignedToAda(ClaimStatus.Approved).Build();

        Assert.True(claim.TakeOver(Ben, Reason, new CommandContextBuilder().Build()).IsSuccess);
    }

    [Fact]
    public void Manager_is_refused_with_ROLE_NOT_PERMITTED()
    {
        // AC-29.x; role is checked first, also on a claim that would otherwise give TAKE_OVER_NOT_ALLOWED.
        var open = AssignedToAda(ClaimStatus.InAssessment).Build();
        var closed = AssignedToAda(ClaimStatus.Closed).Build();

        AssertRefused(open.TakeOver(Max, Reason, Ctx()), "ROLE_NOT_PERMITTED", open, Ada.UserId);
        AssertRefused(closed.TakeOver(Max, null, Ctx()), "ROLE_NOT_PERMITTED", closed, Ada.UserId);
    }

    [Fact]
    public void Closed_claim_is_refused_with_TAKE_OVER_NOT_ALLOWED_not_CLAIM_CLOSED()
    {
        // AC-29.5, LLD-2.5 step 2 exception.
        var claim = AssignedToAda(ClaimStatus.Closed).Build();

        AssertRefused(claim.TakeOver(Ben, null, Ctx()), "TAKE_OVER_NOT_ALLOWED", claim, Ada.UserId);
    }

    [Fact]
    public void Unassigned_claim_is_refused_with_TAKE_OVER_NOT_ALLOWED()
    {
        var claim = new ClaimBuilder().WithStatus(ClaimStatus.Lodged).Build();

        AssertRefused(claim.TakeOver(Ben, null, Ctx()), "TAKE_OVER_NOT_ALLOWED", claim, null);
    }

    [Theory]
    [MemberData(nameof(OpenAssignedStatuses))]
    public void Own_claim_is_refused_with_TAKE_OVER_NOT_ALLOWED(ClaimStatus status)
    {
        var claim = AssignedToAda(status).Build();

        AssertRefused(claim.TakeOver(Ada, null, Ctx()), "TAKE_OVER_NOT_ALLOWED", claim, Ada.UserId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(9)]
    [InlineData(1001)]
    public void Reason_outside_10_to_1000_is_refused_with_REASON_LENGTH_INVALID_naming_the_reason_field(int? length)
    {
        var claim = AssignedToAda(ClaimStatus.InAssessment).Build();
        var reason = length is null ? null : new string('r', length.Value);

        var result = claim.TakeOver(Ben, reason, Ctx());

        AssertRefused(result, "REASON_LENGTH_INVALID", claim, Ada.UserId);
        Assert.Equal("reason", result.Error.Details["field"]);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(1000)]
    public void Reason_of_10_or_1000_characters_is_accepted(int length)
    {
        Assert.True(AssignedToAda(ClaimStatus.InAssessment).Build().TakeOver(Ben, new string('r', length), Ctx()).IsSuccess);
    }

    /// <summary>A claim assigned to Ada with a follow-up date, an Expense reserve and a Requested Expense payment.</summary>
    private static ClaimBuilder AssignedToAda(ClaimStatus status) =>
        new ClaimBuilder()
            .WithStatus(status)
            .WithAssignee(Ada.UserId)
            .WithFollowUpDate(FollowUp)
            .WithReserve(CostType.Expense, 400.00m)
            .WithPayment(p => p.WithCostType(CostType.Expense).WithGross(150.00m));

    private static CommandContext Ctx() => new CommandContextBuilder().Build();

    /// <summary>Asserts the refusal and that nothing changed (assignee, version, follow-up).</summary>
    private static void AssertRefused(Result<ClaimDomainEvent> result, string code, Claim claim, Guid? assignee)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(code, result.Error.Code);
        Assert.Equal(assignee, claim.AssigneeId);
        Assert.Equal(1, claim.Version);
    }
}
