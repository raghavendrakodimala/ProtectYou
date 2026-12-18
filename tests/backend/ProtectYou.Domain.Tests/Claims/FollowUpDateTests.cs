using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Domain.Tests.Support;

namespace ProtectYou.Domain.Tests.Claims;

/// <summary>
/// Set follow-up date (T2.04; INV-20, INV-35; LLD-2.10 <c>FollowUpDateSet</c>; LLD-3.1 side-effects table; FR-38,
/// §4.13): the assignee sets a date of business today or later in <c>InAssessment</c>, <c>AwaitingInformation</c> or
/// <c>Approved</c>; the status does not change; no reason.
/// </summary>
public sealed class FollowUpDateTests
{
    private static readonly Actor Ada = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a1"), "Ada Adjuster", Role.Adjuster);
    private static readonly DateOnly Today = DateOnly.FromDateTime(CommandContextBuilder.DefaultNow.UtcDateTime);

    [Theory]
    [InlineData(ClaimStatus.InAssessment)]
    [InlineData(ClaimStatus.AwaitingInformation)]
    [InlineData(ClaimStatus.Approved)]
    public void Assignee_sets_the_follow_up_date_without_changing_the_status(ClaimStatus status)
    {
        var claim = Assigned(status).WithVersion(2).Build();

        var result = claim.SetFollowUpDate(Ada, Today.AddDays(3), Ctx());

        Assert.True(result.IsSuccess);
        Assert.Equal(Today.AddDays(3), claim.FollowUpDate);
        Assert.Equal(status, claim.Status);
        Assert.Equal(Ada.UserId, claim.AssigneeId);
        Assert.Equal(3, claim.Version);
    }

    [Fact]
    public void Event_is_FollowUpDateSet_with_only_the_follow_up_change_and_a_claim_link()
    {
        var previous = Today.AddDays(1);
        var claim = Assigned(ClaimStatus.Approved).WithFollowUpDate(previous).Build();

        var evt = Assert.IsType<FollowUpDateSet>(claim.SetFollowUpDate(Ada, Today.AddDays(9), Ctx()).Value);

        Assert.Equal(AuditEventType.FollowUpDateSet, evt.Type);
        Assert.Null(evt.StatusBefore);
        Assert.Null(evt.StatusAfter);
        Assert.Null(evt.Reason);
        Assert.Null(evt.Letter);
        Assert.Null(evt.DuplicateOriginal);
        Assert.Equal(LinkedEntityType.Claim, evt.Link!.EntityType);
        Assert.Equal(claim.Id, evt.Link.EntityId);
        var change = Assert.Single(evt.Summary.Changes);
        Assert.Equal(AuditFields.FollowUpDate, change.Field);
        Assert.Equal(previous.ToString("yyyy-MM-dd"), change.Before);
        Assert.Equal(Today.AddDays(9).ToString("yyyy-MM-dd"), change.After);
        Assert.Empty(evt.Summary.Facts);
    }

    [Fact]
    public void First_follow_up_date_has_no_previous_value()
    {
        var claim = Assigned(ClaimStatus.InAssessment).Build();

        var change = Assert.Single(claim.SetFollowUpDate(Ada, Today, Ctx()).Value.Summary.Changes);

        Assert.Null(change.Before);
        Assert.Equal(Today.ToString("yyyy-MM-dd"), change.After);
    }

    [Fact]
    public void Date_before_business_today_is_refused_with_FOLLOW_UP_DATE_IN_PAST()
    {
        var claim = Assigned(ClaimStatus.InAssessment).WithFollowUpDate(Today.AddDays(4)).Build();

        var result = claim.SetFollowUpDate(Ada, Today.AddDays(-1), Ctx());

        Assert.Equal("FOLLOW_UP_DATE_IN_PAST", result.Error.Code);
        Assert.Equal(Today.AddDays(4), claim.FollowUpDate);
        Assert.Equal(1, claim.Version);
    }

    [Fact]
    public void Business_today_comes_from_the_context_never_from_a_clock()
    {
        var future = new CommandContextBuilder().OnBusinessDay(new DateOnly(2090, 6, 1)).Build();
        var past = new CommandContextBuilder().OnBusinessDay(new DateOnly(2001, 6, 1)).Build();

        Assert.Equal("FOLLOW_UP_DATE_IN_PAST", Assigned(ClaimStatus.InAssessment).Build().SetFollowUpDate(Ada, new DateOnly(2090, 5, 31), future).Error.Code);
        Assert.True(Assigned(ClaimStatus.InAssessment).Build().SetFollowUpDate(Ada, new DateOnly(2001, 6, 1), past).IsSuccess);
    }

    [Fact]
    public void Lodged_claim_is_refused_with_INVALID_TRANSITION()
    {
        var claim = new ClaimBuilder().Build();

        var result = claim.SetFollowUpDate(Ada, Today, Ctx());

        Assert.Equal("INVALID_TRANSITION", result.Error.Code);
        Assert.Equal(ClaimStatus.Lodged, result.Error.Details["status"]);
        Assert.Null(claim.FollowUpDate);
        Assert.Equal(1, claim.Version);
    }

    [Fact]
    public void Closed_claim_is_refused_with_CLAIM_CLOSED()
    {
        // Closed without closure details: impossible state, arranged to test LLD-2.5 step 2.
        var claim = Assigned(ClaimStatus.Closed).Build();

        var result = claim.SetFollowUpDate(Ada, Today, Ctx());

        Assert.Equal("CLAIM_CLOSED", result.Error.Code);
        Assert.Null(claim.FollowUpDate);
        Assert.Equal(1, claim.Version);
    }

    private static ClaimBuilder Assigned(ClaimStatus status) =>
        new ClaimBuilder().WithStatus(status).WithAssignee(Ada.UserId);

    private static CommandContext Ctx() => new CommandContextBuilder().Build();
}
