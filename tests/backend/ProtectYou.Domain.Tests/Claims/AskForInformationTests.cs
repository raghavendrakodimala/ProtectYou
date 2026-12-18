using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Domain.Tests.Support;

namespace ProtectYou.Domain.Tests.Claims;

/// <summary>
/// Ask for information and information received (T2.04; LLD-3.1 T2, T3; INV-07, INV-08, INV-35, INV-36; LLD-2.10
/// <c>InformationRequested</c>, <c>InformationReceived</c>; FR-25, FR-26, AC-17.1…17.4): the assignee asks with a
/// 10–1000 character reason and a follow-up date of business today or later; receiving the information returns the
/// claim to <c>InAssessment</c> and keeps the follow-up date.
/// </summary>
public sealed class AskForInformationTests
{
    private const string Reason = "Need the repair estimate.";

    private static readonly Actor Ada = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a1"), "Ada Adjuster", Role.Adjuster);
    private static readonly DateOnly Today = DateOnly.FromDateTime(CommandContextBuilder.DefaultNow.UtcDateTime);

    [Fact]
    public void Assignee_asks_for_information_and_the_claim_awaits_it_with_the_follow_up_date()
    {
        var claim = InAssessment().WithVersion(3).Build();

        var result = claim.AskForInformation(Ada, Reason, Today.AddDays(7), Ctx());

        Assert.True(result.IsSuccess);
        Assert.Equal(ClaimStatus.AwaitingInformation, claim.Status);
        Assert.Equal(Today.AddDays(7), claim.FollowUpDate);
        Assert.Equal(Ada.UserId, claim.AssigneeId);
        Assert.Equal(4, claim.Version);
    }

    [Fact]
    public void Event_is_InformationRequested_with_reason_status_and_follow_up_changes_and_a_claim_link()
    {
        var previous = Today.AddDays(2);
        var claim = InAssessment().WithFollowUpDate(previous).Build();

        var evt = Assert.IsType<InformationRequested>(claim.AskForInformation(Ada, Reason, Today.AddDays(7), Ctx()).Value);

        Assert.Equal(AuditEventType.InformationRequested, evt.Type);
        Assert.Equal(ClaimStatus.InAssessment, evt.StatusBefore);
        Assert.Equal(ClaimStatus.AwaitingInformation, evt.StatusAfter);
        Assert.Equal(Reason, evt.Reason);
        Assert.Equal(LinkedEntityType.Claim, evt.Link!.EntityType);
        Assert.Equal(claim.Id, evt.Link.EntityId);
        Assert.Null(evt.Letter);
        Assert.Null(evt.DuplicateOriginal);
        Assert.Collection(
            evt.Summary.Changes,
            c => AssertChange(c, AuditFields.Status, "InAssessment", "AwaitingInformation"),
            c => AssertChange(c, AuditFields.FollowUpDate, previous.ToString("yyyy-MM-dd"), Today.AddDays(7).ToString("yyyy-MM-dd")));
        Assert.Empty(evt.Summary.Facts);
    }

    [Fact]
    public void Follow_up_date_of_business_today_is_accepted()
    {
        var claim = InAssessment().Build();

        Assert.True(claim.AskForInformation(Ada, Reason, Today, Ctx()).IsSuccess);
    }

    [Fact]
    public void Follow_up_date_before_business_today_is_refused_with_FOLLOW_UP_DATE_IN_PAST()
    {
        var claim = InAssessment().Build();

        var result = claim.AskForInformation(Ada, Reason, Today.AddDays(-1), Ctx());

        Assert.Equal("FOLLOW_UP_DATE_IN_PAST", result.Error.Code);
        AssertUnchanged(claim);
    }

    [Fact]
    public void Business_today_comes_from_the_context_never_from_a_clock()
    {
        // The context's business day is far from the real date in both directions.
        var future = new CommandContextBuilder().OnBusinessDay(new DateOnly(2090, 6, 1)).Build();
        var past = new CommandContextBuilder().OnBusinessDay(new DateOnly(2001, 6, 1)).Build();

        Assert.Equal("FOLLOW_UP_DATE_IN_PAST", InAssessment().Build().AskForInformation(Ada, Reason, new DateOnly(2090, 5, 31), future).Error.Code);
        Assert.True(InAssessment().Build().AskForInformation(Ada, Reason, new DateOnly(2001, 6, 1), past).IsSuccess);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(9)]
    [InlineData(1001)]
    public void Reason_outside_10_to_1000_is_refused_with_REASON_LENGTH_INVALID_naming_the_reason_field(int? length)
    {
        var claim = InAssessment().Build();
        var reason = length is null ? null : new string('r', length.Value);

        var result = claim.AskForInformation(Ada, reason, Today.AddDays(1), Ctx());

        Assert.Equal("REASON_LENGTH_INVALID", result.Error.Code);
        Assert.Equal("reason", result.Error.Details["field"]);
        AssertUnchanged(claim);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(1000)]
    public void Reason_of_10_or_1000_characters_is_accepted(int length)
    {
        var claim = InAssessment().Build();

        Assert.True(claim.AskForInformation(Ada, new string('r', length), Today, Ctx()).IsSuccess);
    }

    [Fact]
    public void Reason_is_checked_before_the_follow_up_date()
    {
        var claim = InAssessment().Build();

        var result = claim.AskForInformation(Ada, "short", Today.AddDays(-1), Ctx());

        Assert.Equal("REASON_LENGTH_INVALID", result.Error.Code);
    }

    [Theory]
    [InlineData(ClaimStatus.AwaitingInformation)]
    [InlineData(ClaimStatus.Approved)]
    public void Asking_outside_InAssessment_is_refused_with_INVALID_TRANSITION(ClaimStatus status)
    {
        var claim = new ClaimBuilder().WithStatus(status).WithAssignee(Ada.UserId).Build();

        var result = claim.AskForInformation(Ada, Reason, Today, Ctx());

        Assert.Equal("INVALID_TRANSITION", result.Error.Code);
        Assert.Equal(status, result.Error.Details["status"]);
        Assert.Equal(status, claim.Status);
        Assert.Equal(1, claim.Version);
    }

    [Fact]
    public void Information_received_returns_the_claim_to_InAssessment_and_keeps_the_follow_up_date()
    {
        var followUp = Today.AddDays(5);
        var claim = new ClaimBuilder()
            .WithStatus(ClaimStatus.AwaitingInformation)
            .WithAssignee(Ada.UserId)
            .WithFollowUpDate(followUp)
            .WithVersion(6)
            .Build();

        var result = claim.RecordInformationReceived(Ada, Ctx());

        Assert.True(result.IsSuccess);
        Assert.Equal(ClaimStatus.InAssessment, claim.Status);
        Assert.Equal(followUp, claim.FollowUpDate);
        Assert.Equal(Ada.UserId, claim.AssigneeId);
        Assert.Equal(7, claim.Version);

        var evt = Assert.IsType<InformationReceived>(result.Value);
        Assert.Equal(AuditEventType.InformationReceived, evt.Type);
        Assert.Equal(ClaimStatus.AwaitingInformation, evt.StatusBefore);
        Assert.Equal(ClaimStatus.InAssessment, evt.StatusAfter);
        Assert.Null(evt.Reason);
        Assert.Equal(LinkedEntityType.Claim, evt.Link!.EntityType);
        Assert.Equal(claim.Id, evt.Link.EntityId);
        var change = Assert.Single(evt.Summary.Changes);
        AssertChange(change, AuditFields.Status, "AwaitingInformation", "InAssessment");
        Assert.Empty(evt.Summary.Facts);
    }

    [Theory]
    [InlineData(ClaimStatus.InAssessment)]
    [InlineData(ClaimStatus.Approved)]
    public void Information_received_outside_AwaitingInformation_is_refused_with_INVALID_TRANSITION(ClaimStatus status)
    {
        var claim = new ClaimBuilder().WithStatus(status).WithAssignee(Ada.UserId).Build();

        var result = claim.RecordInformationReceived(Ada, Ctx());

        Assert.Equal("INVALID_TRANSITION", result.Error.Code);
        Assert.Equal(status, claim.Status);
        Assert.Equal(1, claim.Version);
    }

    [Fact]
    public void Ask_and_receive_cycle_bumps_the_version_once_per_command()
    {
        var claim = InAssessment().Build();

        claim.AskForInformation(Ada, Reason, Today.AddDays(1), Ctx());
        claim.RecordInformationReceived(Ada, Ctx());

        Assert.Equal(3, claim.Version);
        Assert.Equal(Today.AddDays(1), claim.FollowUpDate);
    }

    private static ClaimBuilder InAssessment() =>
        new ClaimBuilder().WithStatus(ClaimStatus.InAssessment).WithAssignee(Ada.UserId);

    private static CommandContext Ctx() => new CommandContextBuilder().Build();

    private static void AssertUnchanged(Claim claim)
    {
        Assert.Equal(ClaimStatus.InAssessment, claim.Status);
        Assert.Null(claim.FollowUpDate);
        Assert.Equal(1, claim.Version);
    }

    private static void AssertChange(AuditChange change, string field, string? before, string? after)
    {
        Assert.Equal(field, change.Field);
        Assert.Equal(before, change.Before);
        Assert.Equal(after, change.After);
    }
}
