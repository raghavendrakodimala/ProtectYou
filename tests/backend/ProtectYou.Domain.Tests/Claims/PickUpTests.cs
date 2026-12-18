using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Domain.Tests.Support;

namespace ProtectYou.Domain.Tests.Claims;

/// <summary>
/// Pick up (T2.04; LLD-3.1 T1, INV-06, INV-02, INV-35; LLD-2.10 <c>PickedUp</c>; FR-24, AC-16.1…16.4): any adjuster
/// picks up an unassigned <c>Lodged</c> claim, which becomes <c>InAssessment</c> with the actor as assignee, version + 1
/// and one <see cref="ClaimPickedUp"/> event with its audit summary and link.
/// </summary>
public sealed class PickUpTests
{
    private static readonly Actor Ada = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a1"), "Ada Adjuster", Role.Adjuster);
    private static readonly Actor Ben = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a2"), "Ben Adjuster", Role.Adjuster);
    private static readonly Actor Max = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a3"), "Max Manager", Role.Manager);

    [Fact]
    public void Unassigned_lodged_claim_becomes_in_assessment_with_the_actor_as_assignee()
    {
        var claim = new ClaimBuilder().WithVersion(4).Build();

        var result = claim.PickUp(Ada, new CommandContextBuilder().Build());

        Assert.True(result.IsSuccess);
        Assert.Equal(ClaimStatus.InAssessment, claim.Status);
        Assert.Equal(Ada.UserId, claim.AssigneeId);
        Assert.Equal(5, claim.Version);
    }

    [Fact]
    public void Event_is_ClaimPickedUp_with_status_and_assignee_changes_and_a_claim_link()
    {
        var claim = new ClaimBuilder().Build();

        var evt = claim.PickUp(Ada, new CommandContextBuilder().Build()).Value;

        var pickedUp = Assert.IsType<ClaimPickedUp>(evt);
        Assert.Equal(AuditEventType.PickedUp, pickedUp.Type);
        Assert.Equal(ClaimStatus.Lodged, pickedUp.StatusBefore);
        Assert.Equal(ClaimStatus.InAssessment, pickedUp.StatusAfter);
        Assert.Null(pickedUp.Reason);
        Assert.Null(pickedUp.Letter);
        Assert.Null(pickedUp.DuplicateOriginal);
        Assert.NotNull(pickedUp.Link);
        Assert.Equal(LinkedEntityType.Claim, pickedUp.Link.EntityType);
        Assert.Equal(claim.Id, pickedUp.Link.EntityId);
        Assert.Collection(
            pickedUp.Summary.Changes,
            c => AssertChange(c, AuditFields.Status, "Lodged", "InAssessment"),
            c => AssertChange(c, AuditFields.Assignee, null, Ada.UserId.ToString("D")));
        Assert.Empty(pickedUp.Summary.Facts);
    }

    [Theory]
    [InlineData(ClaimStatus.InAssessment)]
    [InlineData(ClaimStatus.AwaitingInformation)]
    [InlineData(ClaimStatus.Approved)]
    public void Claim_that_is_not_lodged_is_refused_with_INVALID_TRANSITION_and_the_actors_allowed_actions(ClaimStatus status)
    {
        var claim = new ClaimBuilder().WithStatus(status).WithAssignee(Ben.UserId).Build();

        var result = claim.PickUp(Ada, new CommandContextBuilder().WithAssignee(Ben).Build());

        Assert.False(result.IsSuccess);
        Assert.Equal("INVALID_TRANSITION", result.Error.Code);
        Assert.Equal(status, result.Error.Details["status"]);
        var allowed = Assert.IsAssignableFrom<IReadOnlySet<ClaimAction>>(result.Error.Details["allowedActions"]);
        Assert.True(allowed.SetEquals(AllowedActionsPolicy.For(claim, Ada)));
        AssertUnchanged(claim, status, Ben.UserId);
    }

    [Fact]
    public void Lodged_claim_that_already_has_an_assignee_is_refused_with_INVALID_TRANSITION()
    {
        // Impossible state by the flows (INV-02 only allows an unassigned Lodged claim to be picked up); arranged to test the guard.
        var claim = new ClaimBuilder().WithAssignee(Ben.UserId).Build();

        var result = claim.PickUp(Ada, new CommandContextBuilder().WithAssignee(Ben).Build());

        Assert.Equal("INVALID_TRANSITION", result.Error.Code);
        AssertUnchanged(claim, ClaimStatus.Lodged, Ben.UserId);
    }

    [Fact]
    public void Closed_claim_is_refused_with_CLAIM_CLOSED_not_INVALID_TRANSITION()
    {
        // Closed without closure details: impossible state, arranged to test LLD-2.5 step 2 (A2-T2.04).
        var claim = new ClaimBuilder().WithStatus(ClaimStatus.Closed).Build();

        var result = claim.PickUp(Ada, new CommandContextBuilder().Build());

        Assert.Equal("CLAIM_CLOSED", result.Error.Code);
        AssertUnchanged(claim, ClaimStatus.Closed, null);
    }

    [Fact]
    public void Manager_is_refused_with_ROLE_NOT_PERMITTED()
    {
        var claim = new ClaimBuilder().Build();

        var result = claim.PickUp(Max, new CommandContextBuilder().Build());

        Assert.Equal("ROLE_NOT_PERMITTED", result.Error.Code);
        AssertUnchanged(claim, ClaimStatus.Lodged, null);
    }

    [Fact]
    public void Null_actor_or_context_is_a_programming_error()
    {
        var claim = new ClaimBuilder().Build();

        Assert.Throws<ArgumentNullException>(() => claim.PickUp(null!, new CommandContextBuilder().Build()));
        Assert.Throws<ArgumentNullException>(() => claim.PickUp(Ada, null!));
    }

    private static void AssertUnchanged(Claim claim, ClaimStatus status, Guid? assignee)
    {
        Assert.Equal(status, claim.Status);
        Assert.Equal(assignee, claim.AssigneeId);
        Assert.Equal(1, claim.Version);
    }

    private static void AssertChange(AuditChange change, string field, string? before, string? after)
    {
        Assert.Equal(field, change.Field);
        Assert.Equal(before, change.Before);
        Assert.Equal(after, change.After);
    }
}
