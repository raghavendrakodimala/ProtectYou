using ProtectYou.Domain.Claims.Flags;

namespace ProtectYou.Infrastructure.Caseload;

/// <summary>
/// One claim's flag facts with the claim's id (LLD-2.8). A data carrier without invariants (H54-1 P4). Read it with
/// <c>Select</c> only: EF Core cannot filter or order on a member of a constructor-built row, so filtering and
/// flagged-first ordering use <see cref="EfFlagFactsQuery.Flags"/>.
/// </summary>
/// <param name="ClaimId">The claim's id.</param>
/// <param name="Facts">The facts the seven flag predicates read.</param>
public sealed record ClaimFlagFactsRow(Guid ClaimId, ClaimFlagFacts Facts);

/// <summary>
/// One claim's seven needs-attention flags and their OR, computed in the database from the Domain's
/// <see cref="FlagRules"/> (LLD-2.8, FR-96…FR-102). Initialiser-built (not positional), so EF Core can filter and order
/// on every member, the flagged-first <c>ORDER BY</c> and the list filters included.
/// </summary>
public sealed record ClaimFlags
{
    /// <summary>The claim's id.</summary>
    public required Guid ClaimId { get; init; }

    /// <summary>(a) Follow-up overdue.</summary>
    public required bool FollowUpOverdue { get; init; }

    /// <summary>(b) A repairer thread awaits a reply.</summary>
    public required bool ReplyOwed { get; init; }

    /// <summary>(c) Pick-up overdue.</summary>
    public required bool PickUpOverdue { get; init; }

    /// <summary>(e) Coverage alert.</summary>
    public required bool CoverageAlert { get; init; }

    /// <summary>(g) No reserve set.</summary>
    public required bool NoReserveSet { get; init; }

    /// <summary>(h) No follow-up date.</summary>
    public required bool NoFollowUpDate { get; init; }

    /// <summary>(i) Payment needs action.</summary>
    public required bool PaymentNeedsAction { get; init; }

    /// <summary>The OR of the seven flags.</summary>
    public required bool IsFlagged { get; init; }
}
