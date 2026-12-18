using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Claims.Flags;

/// <summary>
/// The facts every flag reads, one row per claim (LLD-2.8, HLD-6.8, ADR-0006): projected in SQL by Infrastructure
/// (<c>EfFlagFactsQuery</c>) and built directly in unit tests. MVP members first, then the S4 members (LD-18; defaults keep MVP construction valid). A data carrier without invariants (H54-1 P4).
/// </summary>
/// <param name="Status">The claim status.</param>
/// <param name="Market">The claim's market code (matched against the snapshot's market codes).</param>
/// <param name="FollowUpDate">The follow-up date, if set.</param>
/// <param name="ReportedAt">When the claim was reported.</param>
/// <param name="DateOfLoss">The date of loss.</param>
/// <param name="InceptionDate">The policy's first day of cover.</param>
/// <param name="ExpiryDate">The policy's last day of cover.</param>
/// <param name="CancellationDate">The policy's cancellation date, if cancelled.</param>
/// <param name="HasThreadAwaitingReply">Whether the latest message of any repairer thread of the claim is inbound.</param>
/// <param name="LastHandoverAt">The latest <c>PickedUp</c> or <c>Reopened</c> audit instant, if any.</param>
/// <param name="LastIndemnityMovementAt">The latest non-<c>Release</c> Indemnity reserve movement instant, if any.</param>
/// <param name="ReopenCount">How many times the claim was reopened.</param>
/// <param name="IndemnityPaid">The sum of net <c>Confirmed</c> Indemnity payments, in the claim currency (H50).</param>
/// <param name="HasUnretriedFailedPayment">Whether a <c>Failed</c> payment has no linked retry.</param>
/// <param name="OldestRequestedPaymentAt">The earliest request instant over <c>Requested</c> payments, if any (DQ-2).</param>
/// <param name="IndemnityReserve">S4: the current Indemnity reserve (sum of the Indemnity movements' changes), in the claim currency.</param>
/// <param name="PolicyExcess">S4: the policy excess, in the policy currency.</param>
/// <param name="Line">S4: the policy's line of business.</param>
public sealed record ClaimFlagFacts(
    ClaimStatus Status,
    string Market,
    DateOnly? FollowUpDate,
    DateTimeOffset ReportedAt,
    DateOnly DateOfLoss,
    DateOnly InceptionDate,
    DateOnly ExpiryDate,
    DateOnly? CancellationDate,
    bool HasThreadAwaitingReply,
    DateTimeOffset? LastHandoverAt,
    DateTimeOffset? LastIndemnityMovementAt,
    int ReopenCount,
    decimal IndemnityPaid,
    bool HasUnretriedFailedPayment,
    DateTimeOffset? OldestRequestedPaymentAt,
    decimal IndemnityReserve = 0m,
    decimal PolicyExcess = 0m,
    LineOfBusiness Line = LineOfBusiness.Property);
