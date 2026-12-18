using ProtectYou.Domain.Claims;

namespace ProtectYou.Domain.Tests.Claims;

/// <summary>
/// Unit tests for <see cref="ClaimLifecycle"/> (T2.03; LLD-3.1 T1–T11, LLD-2.6, INV-01; DOM-01, FR-23): every
/// (status, action) pair is allowed or refused exactly as the lifecycle table says.
/// </summary>
public sealed class ClaimLifecycleTests
{
    private static readonly ClaimAction[] Appends =
        [ClaimAction.AddFileNote, ClaimAction.SendRepairerMessage, ClaimAction.LogRepairerReply, ClaimAction.AttachDocument, ClaimAction.EmailClaimant];

    private static readonly ClaimAction[] InState =
        [ClaimAction.SetReserve, ClaimAction.SetFollowUpDate, ClaimAction.RequestExpensePayment, ClaimAction.OpenTransferPage];

    // The expected table, written out independently of the production table.
    private static readonly Dictionary<ClaimStatus, ClaimAction[]> Expected = new()
    {
        [ClaimStatus.Lodged] =
            [ClaimAction.PickUp, ClaimAction.CloseDeclined, ClaimAction.CloseWithdrawn, ClaimAction.CloseDuplicate, .. Appends],
        [ClaimStatus.InAssessment] =
        [
            ClaimAction.AskForInformation, ClaimAction.Approve, ClaimAction.CloseDeclined, ClaimAction.CloseWithdrawn,
            ClaimAction.CloseDuplicate, ClaimAction.TakeOver, .. InState, .. Appends,
        ],
        [ClaimStatus.AwaitingInformation] =
        [
            ClaimAction.RecordInformationReceived, ClaimAction.CloseDeclined, ClaimAction.CloseWithdrawn,
            ClaimAction.CloseDuplicate, ClaimAction.TakeOver, .. InState, .. Appends,
        ],
        [ClaimStatus.Approved] =
        [
            ClaimAction.BackToAssessment, ClaimAction.CloseSettled, ClaimAction.CloseDeclined, ClaimAction.CloseWithdrawn,
            ClaimAction.CloseDuplicate, ClaimAction.TakeOver, ClaimAction.RequestIndemnityPayment, .. InState, .. Appends,
        ],
        [ClaimStatus.Closed] = [ClaimAction.Reopen, .. Appends],
    };

    /// <summary>Every (status, action) pair of the MVP enums.</summary>
    public static TheoryData<ClaimStatus, ClaimAction> AllPairs()
    {
        var data = new TheoryData<ClaimStatus, ClaimAction>();
        foreach (var status in Enum.GetValues<ClaimStatus>())
        {
            foreach (var action in Enum.GetValues<ClaimAction>())
            {
                data.Add(status, action);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(AllPairs))]
    public void IsAllowed_matches_the_lifecycle_table(ClaimStatus status, ClaimAction action)
    {
        var expected = Expected[status].Contains(action);

        Assert.Equal(expected, ClaimLifecycle.IsAllowed(status, action));
    }

    [Theory]
    [InlineData(ClaimStatus.Lodged)]
    [InlineData(ClaimStatus.InAssessment)]
    [InlineData(ClaimStatus.AwaitingInformation)]
    [InlineData(ClaimStatus.Approved)]
    [InlineData(ClaimStatus.Closed)]
    public void ActionsFrom_returns_exactly_the_table_row(ClaimStatus status)
    {
        Assert.True(ClaimLifecycle.ActionsFrom(status).SetEquals(Expected[status]));
    }

    [Theory]
    [InlineData(ClaimStatus.Lodged, ClaimAction.PickUp, true)] // T1
    [InlineData(ClaimStatus.InAssessment, ClaimAction.PickUp, false)]
    [InlineData(ClaimStatus.InAssessment, ClaimAction.AskForInformation, true)] // T2
    [InlineData(ClaimStatus.AwaitingInformation, ClaimAction.AskForInformation, false)]
    [InlineData(ClaimStatus.AwaitingInformation, ClaimAction.RecordInformationReceived, true)] // T3
    [InlineData(ClaimStatus.InAssessment, ClaimAction.RecordInformationReceived, false)]
    [InlineData(ClaimStatus.InAssessment, ClaimAction.Approve, true)] // T4
    [InlineData(ClaimStatus.AwaitingInformation, ClaimAction.Approve, false)]
    [InlineData(ClaimStatus.Approved, ClaimAction.Approve, false)]
    [InlineData(ClaimStatus.Approved, ClaimAction.BackToAssessment, true)] // T5
    [InlineData(ClaimStatus.InAssessment, ClaimAction.BackToAssessment, false)]
    [InlineData(ClaimStatus.Lodged, ClaimAction.CloseDuplicate, true)] // T6
    [InlineData(ClaimStatus.Lodged, ClaimAction.CloseSettled, false)]
    [InlineData(ClaimStatus.InAssessment, ClaimAction.CloseDeclined, true)] // T7
    [InlineData(ClaimStatus.InAssessment, ClaimAction.CloseSettled, false)]
    [InlineData(ClaimStatus.AwaitingInformation, ClaimAction.CloseWithdrawn, true)] // T8
    [InlineData(ClaimStatus.AwaitingInformation, ClaimAction.CloseSettled, false)]
    [InlineData(ClaimStatus.Approved, ClaimAction.CloseSettled, true)] // T9
    [InlineData(ClaimStatus.Closed, ClaimAction.CloseSettled, false)]
    [InlineData(ClaimStatus.Closed, ClaimAction.Reopen, true)] // T10
    [InlineData(ClaimStatus.Approved, ClaimAction.Reopen, false)]
    [InlineData(ClaimStatus.Approved, ClaimAction.TakeOver, true)] // T11
    [InlineData(ClaimStatus.Lodged, ClaimAction.TakeOver, false)]
    [InlineData(ClaimStatus.Closed, ClaimAction.TakeOver, false)]
    [InlineData(ClaimStatus.InAssessment, ClaimAction.RequestIndemnityPayment, false)] // AC-35.2
    [InlineData(ClaimStatus.Approved, ClaimAction.RequestIndemnityPayment, true)]
    [InlineData(ClaimStatus.Lodged, ClaimAction.SetReserve, false)]
    [InlineData(ClaimStatus.Closed, ClaimAction.SetFollowUpDate, false)]
    [InlineData(ClaimStatus.Closed, ClaimAction.AddFileNote, true)]
    public void Transitions_T1_to_T11_and_their_refusals(ClaimStatus status, ClaimAction action, bool allowed)
    {
        Assert.Equal(allowed, ClaimLifecycle.IsAllowed(status, action));
    }

    [Theory]
    [InlineData(ClaimStatus.Lodged)]
    [InlineData(ClaimStatus.InAssessment)]
    [InlineData(ClaimStatus.AwaitingInformation)]
    [InlineData(ClaimStatus.Approved)]
    [InlineData(ClaimStatus.Closed)]
    public void Appends_are_allowed_in_every_status(ClaimStatus status)
    {
        Assert.All(Appends, a => Assert.True(ClaimLifecycle.IsAllowed(status, a)));
    }

    [Fact]
    public void CloseSettled_is_allowed_only_in_Approved()
    {
        var statuses = Enum.GetValues<ClaimStatus>().Where(s => ClaimLifecycle.IsAllowed(s, ClaimAction.CloseSettled));

        Assert.Equal([ClaimStatus.Approved], statuses);
    }

    [Fact]
    public void ActionsFrom_returns_an_immutable_set()
    {
        var actions = ClaimLifecycle.ActionsFrom(ClaimStatus.Closed);

        Assert.False(actions is ISet<ClaimAction> set && !set.IsReadOnly);
    }

    [Fact]
    public void ActionsFrom_throws_for_an_undefined_status()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ClaimLifecycle.ActionsFrom((ClaimStatus)99));
    }
}
