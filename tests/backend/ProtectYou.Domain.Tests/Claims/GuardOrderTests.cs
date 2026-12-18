using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Domain.Tests.Support;

namespace ProtectYou.Domain.Tests.Claims;

/// <summary>
/// LLD-2.5 guard order for the T2.04 commands (INV-03, INV-04, INV-05, INV-35; A2-T2.04; AC-28.1): role → closed →
/// assignee → status → inputs. Each refusal changes nothing (no state, no version). <c>NOT_ASSIGNEE</c> names the
/// assignee from <see cref="CommandContext.Assignee"/>; a missing or mismatched one is a programming error.
/// </summary>
public sealed class GuardOrderTests
{
    private const string Reason = "Need the repair estimate.";

    private static readonly Actor Ada = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a1"), "Ada Adjuster", Role.Adjuster);
    private static readonly Actor Ben = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a2"), "Ben Adjuster", Role.Adjuster);
    private static readonly Actor Cleo = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a4"), "Cleo Adjuster", Role.Adjuster);
    private static readonly Actor Max = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a3"), "Max Manager", Role.Manager);
    private static readonly DateOnly Today = DateOnly.FromDateTime(CommandContextBuilder.DefaultNow.UtcDateTime);
    private static readonly DateOnly Yesterday = Today.AddDays(-1);

    /// <summary>The assignee-only commands of T2.04, each called with invalid inputs where it takes any.</summary>
    public static TheoryData<string> AssigneeCommands() => new() { "AskForInformation", "RecordInformationReceived", "SetFollowUpDate" };

    /// <summary>Every T2.04 command.</summary>
    public static TheoryData<string> AllCommands() =>
        new() { "PickUp", "AskForInformation", "RecordInformationReceived", "SetFollowUpDate" };

    [Theory]
    [MemberData(nameof(AllCommands))]
    public void Role_is_checked_first_even_on_a_closed_claim_of_another_assignee(string command)
    {
        // Closed without closure details: impossible state, arranged so every later guard would also refuse.
        var claim = Claim(ClaimStatus.Closed, Ben);

        var result = Run(command, claim, Max, Ctx(Ben));

        AssertRefused(result, "ROLE_NOT_PERMITTED", claim, ClaimStatus.Closed);
    }

    [Theory]
    [MemberData(nameof(AllCommands))]
    public void Closed_is_checked_before_the_assignee(string command)
    {
        var claim = Claim(ClaimStatus.Closed, Ben);

        var result = Run(command, claim, Ada, Ctx(Ben));

        AssertRefused(result, "CLAIM_CLOSED", claim, ClaimStatus.Closed);
    }

    [Theory]
    [MemberData(nameof(AssigneeCommands))]
    public void Assignee_is_checked_before_the_status_and_names_the_assignee(string command)
    {
        // Lodged with an assignee: impossible state (INV-02), arranged so the status guard would also refuse.
        var claim = Claim(ClaimStatus.Lodged, Ben);

        var result = Run(command, claim, Ada, Ctx(Ben));

        AssertRefused(result, "NOT_ASSIGNEE", claim, ClaimStatus.Lodged);
        var arg = Assert.Single(result.Error.Args);
        Assert.Equal("assignee", arg.Name);
        Assert.Equal(Ben.DisplayName, arg.Value);
        Assert.Same(Ben, result.Error.Details["assignee"]);
    }

    [Theory]
    [InlineData("AskForInformation", ClaimStatus.InAssessment)]
    [InlineData("RecordInformationReceived", ClaimStatus.AwaitingInformation)]
    [InlineData("SetFollowUpDate", ClaimStatus.Approved)]
    public void Non_assignee_is_refused_with_NOT_ASSIGNEE_in_a_status_that_allows_the_command(string command, ClaimStatus status)
    {
        var claim = Claim(status, Ben);

        var result = Run(command, claim, Ada, Ctx(Ben), validInputs: true);

        AssertRefused(result, "NOT_ASSIGNEE", claim, status);
    }

    [Theory]
    [MemberData(nameof(AssigneeCommands))]
    public void Status_is_checked_before_the_inputs(string command)
    {
        var claim = Claim(ClaimStatus.Lodged, null);

        var result = Run(command, claim, Ada, Ctx(null));

        AssertRefused(result, "INVALID_TRANSITION", claim, ClaimStatus.Lodged);
        Assert.Equal(ClaimStatus.Lodged, result.Error.Details["status"]);
    }

    [Fact]
    public void Ask_for_information_checks_role_closed_assignee_status_reason_then_date()
    {
        Assert.Equal("ROLE_NOT_PERMITTED", Claim(ClaimStatus.Closed, Ben).AskForInformation(Max, null, Yesterday, Ctx(Ben)).Error.Code);
        Assert.Equal("CLAIM_CLOSED", Claim(ClaimStatus.Closed, Ben).AskForInformation(Ada, null, Yesterday, Ctx(Ben)).Error.Code);
        Assert.Equal("NOT_ASSIGNEE", Claim(ClaimStatus.Approved, Ben).AskForInformation(Ada, null, Yesterday, Ctx(Ben)).Error.Code);
        Assert.Equal("INVALID_TRANSITION", Claim(ClaimStatus.Approved, Ada).AskForInformation(Ada, null, Yesterday, Ctx(Ada)).Error.Code);
        Assert.Equal("REASON_LENGTH_INVALID", Claim(ClaimStatus.InAssessment, Ada).AskForInformation(Ada, null, Yesterday, Ctx(Ada)).Error.Code);
        Assert.Equal("FOLLOW_UP_DATE_IN_PAST", Claim(ClaimStatus.InAssessment, Ada).AskForInformation(Ada, Reason, Yesterday, Ctx(Ada)).Error.Code);
    }

    [Fact]
    public void Assignee_needs_no_context_assignee()
    {
        var claim = Claim(ClaimStatus.InAssessment, Ada);

        Assert.True(claim.SetFollowUpDate(Ada, Today, Ctx(null)).IsSuccess);
    }

    [Fact]
    public void Pick_up_is_open_to_any_adjuster_and_runs_no_assignee_guard()
    {
        var claim = Claim(ClaimStatus.Lodged, null);

        Assert.True(claim.PickUp(Cleo, Ctx(null)).IsSuccess);
    }

    [Theory]
    [MemberData(nameof(AssigneeCommands))]
    public void Missing_context_assignee_for_a_non_assignee_is_a_programming_error(string command)
    {
        var claim = Claim(ClaimStatus.InAssessment, Ben);

        Assert.Throws<InvalidOperationException>(() => Run(command, claim, Ada, Ctx(null)));
        Assert.Equal(1, claim.Version);
    }

    [Theory]
    [MemberData(nameof(AssigneeCommands))]
    public void Mismatched_context_assignee_is_a_programming_error(string command)
    {
        var claim = Claim(ClaimStatus.InAssessment, Ben);

        Assert.Throws<InvalidOperationException>(() => Run(command, claim, Ada, Ctx(Cleo)));
        Assert.Equal(1, claim.Version);
    }

    [Fact]
    public void Each_success_bumps_the_version_exactly_once()
    {
        var claim = Claim(ClaimStatus.Lodged, null);

        Assert.True(claim.PickUp(Ada, Ctx(null)).IsSuccess);
        Assert.Equal(2, claim.Version);
        Assert.True(claim.SetFollowUpDate(Ada, Today, Ctx(Ada)).IsSuccess);
        Assert.Equal(3, claim.Version);
        Assert.True(claim.AskForInformation(Ada, Reason, Today.AddDays(2), Ctx(Ada)).IsSuccess);
        Assert.Equal(4, claim.Version);
        Assert.True(claim.RecordInformationReceived(Ada, Ctx(Ada)).IsSuccess);
        Assert.Equal(5, claim.Version);
    }

    private static Claim Claim(ClaimStatus status, Actor? assignee) =>
        new ClaimBuilder().WithStatus(status).WithAssignee(assignee?.UserId).Build();

    private static CommandContext Ctx(Actor? assignee)
    {
        var builder = new CommandContextBuilder();
        return assignee is null ? builder.Build() : builder.WithAssignee(assignee).Build();
    }

    /// <summary>Runs a command; by default with inputs every input guard refuses (no reason, a past date).</summary>
    private static Result<ClaimDomainEvent> Run(string command, Claim claim, Actor actor, CommandContext ctx, bool validInputs = false) =>
        command switch
        {
            "PickUp" => claim.PickUp(actor, ctx),
            "AskForInformation" => claim.AskForInformation(actor, validInputs ? Reason : null, validInputs ? Today : Yesterday, ctx),
            "RecordInformationReceived" => claim.RecordInformationReceived(actor, ctx),
            "SetFollowUpDate" => claim.SetFollowUpDate(actor, validInputs ? Today : Yesterday, ctx),
            _ => throw new ArgumentOutOfRangeException(nameof(command), command, null),
        };

    private static void AssertRefused(Result<ClaimDomainEvent> result, string code, Claim claim, ClaimStatus status)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(code, result.Error.Code);
        Assert.Equal(status, claim.Status);
        Assert.Equal(1, claim.Version);
    }
}
