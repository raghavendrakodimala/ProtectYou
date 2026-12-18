using System.Collections.Frozen;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// The claim lifecycle table (LLD-3.1 T1–T11, INV-01, DOM-01, FR-23): which <see cref="ClaimAction"/>s a claim in a
/// given <see cref="ClaimStatus"/> admits, whoever acts. Who may act (role, assignment) is
/// <see cref="AllowedActionsPolicy"/>; figure guards are checked in place by the command methods (LLD-2.5).
/// Status changes follow T1–T11; the in-state commands (<c>SetReserve</c>, <c>SetFollowUpDate</c>, payment requests,
/// <c>OpenTransferPage</c>) need an open, assigned claim, an Indemnity payment request needs <c>Approved</c>
/// (AC-35.2), and the appends are allowed in every status (LLD-2.6).
/// </summary>
public static class ClaimLifecycle
{
    private static readonly FrozenSet<ClaimAction> Appends = FrozenSet.Create(
        ClaimAction.AddFileNote,
        ClaimAction.SendRepairerMessage,
        ClaimAction.LogRepairerReply,
        ClaimAction.AttachDocument,
        ClaimAction.EmailClaimant);

    private static readonly FrozenSet<ClaimAction> CloseUnsettled = FrozenSet.Create(
        ClaimAction.CloseDeclined,
        ClaimAction.CloseWithdrawn,
        ClaimAction.CloseDuplicate);

    private static readonly FrozenSet<ClaimAction> AssignedInState = FrozenSet.Create(
        ClaimAction.TakeOver,
        ClaimAction.SetReserve,
        ClaimAction.SetFollowUpDate,
        ClaimAction.RequestExpensePayment,
        ClaimAction.OpenTransferPage);

    private static readonly FrozenDictionary<ClaimStatus, FrozenSet<ClaimAction>> Table =
        new Dictionary<ClaimStatus, FrozenSet<ClaimAction>>
        {
            // T1 PickUp, T6 Close (Declined, Withdrawn, Duplicate).
            [ClaimStatus.Lodged] = Set([ClaimAction.PickUp, .. CloseUnsettled, .. Appends]),

            // T2 AskForInformation, T4 Approve, T7 Close, T11 TakeOver, in-state commands.
            [ClaimStatus.InAssessment] = Set(
                [ClaimAction.AskForInformation, ClaimAction.Approve, .. CloseUnsettled, .. AssignedInState, .. Appends]),

            // T3 RecordInformationReceived, T8 Close, T11 TakeOver, in-state commands.
            [ClaimStatus.AwaitingInformation] = Set(
                [ClaimAction.RecordInformationReceived, .. CloseUnsettled, .. AssignedInState, .. Appends]),

            // T5 BackToAssessment, T9 Close (Settled only from Approved), T11 TakeOver, in-state commands incl. Indemnity.
            [ClaimStatus.Approved] = Set(
            [
                ClaimAction.BackToAssessment,
                ClaimAction.CloseSettled,
                .. CloseUnsettled,
                .. AssignedInState,
                ClaimAction.RequestIndemnityPayment,
                .. Appends,
            ]),

            // T10 Reopen (every outcome, Duplicate included).
            [ClaimStatus.Closed] = Set([ClaimAction.Reopen, .. Appends]),
        }.ToFrozenDictionary();

    /// <summary>Whether a claim in <paramref name="from"/> admits <paramref name="action"/> (INV-01).</summary>
    /// <param name="from">The claim's current status.</param>
    /// <param name="action">The action asked for.</param>
    /// <returns>True when the lifecycle table allows the action in that status.</returns>
    public static bool IsAllowed(ClaimStatus from, ClaimAction action) => ActionsFrom(from).Contains(action);

    /// <summary>Every action the lifecycle table allows in <paramref name="status"/>, whoever acts.</summary>
    /// <param name="status">The claim status.</param>
    /// <returns>The allowed actions (immutable).</returns>
    /// <exception cref="ArgumentOutOfRangeException">The status is not a defined <see cref="ClaimStatus"/>.</exception>
    public static IReadOnlySet<ClaimAction> ActionsFrom(ClaimStatus status) =>
        Table.TryGetValue(status, out var actions)
            ? actions
            : throw new ArgumentOutOfRangeException(nameof(status), status, null);

    private static FrozenSet<ClaimAction> Set(IEnumerable<ClaimAction> actions) => actions.ToFrozenSet();
}
