using System.Collections.Frozen;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// The actions a given actor may take on a claim and on its payments (LLD-2.6; DOM-01, DOM-52, DOM-63; FR-07): the
/// status-based set of <see cref="ClaimLifecycle"/> narrowed by role and assignment. Figure-dependent guards
/// (outstanding, floor, excess) are not pre-checked; the command methods refuse them in place (ui-spec P6).
/// </summary>
public static class AllowedActionsPolicy
{
    private static readonly FrozenSet<ClaimAction> None = FrozenSet<ClaimAction>.Empty;

    private static readonly FrozenSet<PaymentAction> NoPaymentActions = FrozenSet<PaymentAction>.Empty;

    private static readonly FrozenSet<ClaimAction> Appends =
        FrozenSet.Create(ClaimAction.AddFileNote, ClaimAction.SendRepairerMessage, ClaimAction.LogRepairerReply, ClaimAction.AttachDocument, ClaimAction.EmailClaimant);

    // Open to any adjuster on an unassigned claim (LLD-2.5 step 3): pick up and the unsettled closes, plus appends.
    private static readonly FrozenSet<ClaimAction> UnassignedActions =
        FrozenSet.Create(
            ClaimAction.PickUp,
            ClaimAction.CloseDeclined,
            ClaimAction.CloseWithdrawn,
            ClaimAction.CloseDuplicate,
            ClaimAction.AddFileNote,
            ClaimAction.SendRepairerMessage,
            ClaimAction.LogRepairerReply,
            ClaimAction.AttachDocument,
            ClaimAction.EmailClaimant);

    // Never offered to the assignee: they already hold the claim.
    private static readonly FrozenSet<ClaimAction> NotForAssignee = FrozenSet.Create(ClaimAction.PickUp, ClaimAction.TakeOver);

    private static readonly FrozenSet<PaymentAction> WaitingActions =
        FrozenSet.Create(PaymentAction.Send, PaymentAction.SimulateBankRejection, PaymentAction.Cancel);

    // Stretch 2: a payment awaiting approval can only be cancelled by the assignee, and decided by the Manager.
    private static readonly FrozenSet<PaymentAction> AwaitingApprovalActions = FrozenSet.Create(PaymentAction.Cancel);

    private static readonly FrozenSet<PaymentAction> DecisionActions = FrozenSet.Create(PaymentAction.Approve, PaymentAction.Reject);

    private static readonly FrozenSet<PaymentAction> RetryOnly = FrozenSet.Create(PaymentAction.Retry);

    private static readonly FrozenSet<PaymentAction> MadeInErrorOnly = FrozenSet.Create(PaymentAction.RecordAsMadeInError);

    /// <summary>
    /// The claim actions <paramref name="actor"/> may take (LLD-2.6 first table): a Manager none; on a closed claim any
    /// adjuster may reopen and append; on an unassigned claim any adjuster may pick up, close (Declined, Withdrawn,
    /// Duplicate) and append; the assignee gets the status set without take over, with <c>OpenTransferPage</c> only
    /// while at least one payment is waiting; any other adjuster may take over and append.
    /// </summary>
    /// <param name="claim">The claim.</param>
    /// <param name="actor">The signed-in staff member.</param>
    /// <returns>The allowed actions (immutable).</returns>
    public static IReadOnlySet<ClaimAction> For(Claim claim, Actor actor)
    {
        ArgumentNullException.ThrowIfNull(claim);
        ArgumentNullException.ThrowIfNull(actor);

        if (!actor.IsAdjuster())
        {
            return None;
        }

        var fromStatus = ClaimLifecycle.ActionsFrom(claim.Status);

        if (claim.Status == ClaimStatus.Closed)
        {
            return fromStatus;
        }

        if (claim.AssigneeId is null)
        {
            return fromStatus.Where(UnassignedActions.Contains).ToFrozenSet();
        }

        if (claim.AssigneeId == actor.UserId)
        {
            var hasWaitingPayment = claim.Payments.Any(static p => p.IsWaiting());
            return fromStatus
                .Where(a => !NotForAssignee.Contains(a) && (a != ClaimAction.OpenTransferPage || hasWaitingPayment))
                .ToFrozenSet();
        }

        return fromStatus.Where(a => a == ClaimAction.TakeOver || Appends.Contains(a)).ToFrozenSet();
    }

    /// <summary>
    /// The actions <paramref name="actor"/> may take on <paramref name="payment"/> (LLD-2.6 payment table, MVP): only
    /// the assignee of an open claim; <c>Requested</c> → send, simulate a bank rejection, cancel; <c>Failed</c> with no
    /// linked retry → retry, unless <see cref="RetryUnavailableReason"/> gives a reason; <c>Confirmed</c> → record as
    /// made in error; a retried <c>Failed</c> or a <c>Cancelled</c> payment → none. Stretch 2: a <c>Requested</c> payment
    /// awaiting approval → the assignee may only cancel it, and the Claims Manager may approve or reject it (open claim
    /// only); an <c>Authorised</c> payment → send, simulate a bank rejection, cancel (as <c>Requested</c>).
    /// </summary>
    /// <param name="claim">The claim that holds the payment.</param>
    /// <param name="payment">The payment.</param>
    /// <param name="actor">The signed-in staff member.</param>
    /// <returns>The allowed payment actions (immutable).</returns>
    public static IReadOnlySet<PaymentAction> ForPayment(Claim claim, Payment payment, Actor actor)
    {
        ArgumentNullException.ThrowIfNull(claim);
        ArgumentNullException.ThrowIfNull(payment);
        ArgumentNullException.ThrowIfNull(actor);

        if (actor.Role == Role.Manager)
        {
            return claim.Status != ClaimStatus.Closed && payment.IsAwaitingApproval() ? DecisionActions : NoPaymentActions;
        }

        var isAssigneeOfOpenClaim = actor.IsAdjuster()
            && claim.Status != ClaimStatus.Closed
            && claim.AssigneeId == actor.UserId;

        if (!isAssigneeOfOpenClaim)
        {
            return NoPaymentActions;
        }

        return payment.Status switch
        {
            PaymentStatus.Requested when payment.RequiresApproval => AwaitingApprovalActions,
            PaymentStatus.Requested or PaymentStatus.Authorised => WaitingActions,
            PaymentStatus.Failed when !IsRetried(claim, payment) && RetryUnavailableReason(claim, payment) is null => RetryOnly,
            PaymentStatus.Confirmed => MadeInErrorOnly,
            _ => NoPaymentActions,
        };
    }

    /// <summary>
    /// Why Retry is shown disabled (LLD-2.6, DQ-3, LD-28): the reason <b>code</b>
    /// <see cref="DomainErrors.RetryIndemnityNotApprovedCode"/> for a failed Indemnity payment with no linked retry on an
    /// open claim that is not <c>Approved</c>; null in every other case, including a <c>Closed</c> claim (no payment
    /// actions there, so no disabled Retry; T2.08). The Domain returns the code only; the Api resolves its text (H52).
    /// </summary>
    /// <param name="claim">The claim that holds the payment.</param>
    /// <param name="payment">The payment.</param>
    /// <returns>The reason code, or null.</returns>
    public static string? RetryUnavailableReason(Claim claim, Payment payment)
    {
        ArgumentNullException.ThrowIfNull(claim);
        ArgumentNullException.ThrowIfNull(payment);

        return payment.Status == PaymentStatus.Failed
            && payment.CostType == CostType.Indemnity
            && claim.Status is not (ClaimStatus.Approved or ClaimStatus.Closed)
            && !IsRetried(claim, payment)
                ? DomainErrors.RetryIndemnityNotApprovedCode
                : null;
    }

    private static bool IsRetried(Claim claim, Payment failed) =>
        claim.Payments.Any(p => p.RetryOfPaymentId == failed.Id);
}
