using System.Linq.Expressions;

namespace ProtectYou.Domain.Claims.Flags;

/// <summary>
/// The single definition of each needs-attention flag (LLD-2.8, DOM-36, HLD-6.8, ADR-0006, LD-10): one BCL expression
/// tree per flag over <see cref="ClaimFlagFacts"/>, built from a <see cref="FlagEvaluationContext"/>. The read side
/// composes them into its SQL projection; unit tests compile and run the same trees in memory with a fixed clock.
/// Reference values are captured (not inlined as constants), so EF Core sends them as parameters. The S4 advisory is
/// not here and is never part of <see cref="IsFlagged"/> (AC-69.6).
/// </summary>
public sealed class FlagRules
{
    /// <summary>Builds the seven predicates and their OR from the context.</summary>
    /// <param name="context">The business today, the read's instant and the per-market cut-offs.</param>
    public FlagRules(FlagEvaluationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(context.PickUpCutoffs);
        ArgumentNullException.ThrowIfNull(context.PaymentCutoffs);

        var today = context.Today;

        FollowUpOverdue = f =>
            f.Status != ClaimStatus.Closed && f.FollowUpDate != null && f.FollowUpDate.Value < today;

        ReplyOwed = f => f.HasThreadAwaitingReply;

        PickUpOverdue = WithMarketCutoff(
            (f, cutoff) => f.Status == ClaimStatus.Lodged && f.ReportedAt < cutoff,
            context.PickUpCutoffs);

        CoverageAlert = f =>
            f.DateOfLoss < f.InceptionDate
            || f.DateOfLoss > f.ExpiryDate
            || (f.CancellationDate != null && f.DateOfLoss >= f.CancellationDate.Value);

        NoReserveSet = f =>
            f.Status != ClaimStatus.Lodged
            && f.Status != ClaimStatus.Closed
            && !(f.ReopenCount > 0 && f.IndemnityPaid > 0m)
            && (f.LastIndemnityMovementAt == null || f.LastIndemnityMovementAt < f.LastHandoverAt);

        NoFollowUpDate = f =>
            f.Status != ClaimStatus.Lodged && f.Status != ClaimStatus.Closed && f.FollowUpDate == null;

        PaymentNeedsAction = WithMarketCutoff(
            (f, cutoff) => f.Status != ClaimStatus.Closed
                && (f.HasUnretriedFailedPayment
                    || (f.OldestRequestedPaymentAt != null && f.OldestRequestedPaymentAt.Value < cutoff)),
            context.PaymentCutoffs);

        IsFlagged = AnyOf(
            FollowUpOverdue, ReplyOwed, PickUpOverdue, CoverageAlert, NoReserveSet, NoFollowUpDate, PaymentNeedsAction);
    }

    /// <summary>(a) Open ∧ follow-up date set ∧ follow-up date &lt; today (DOM-36(a), FR-96).</summary>
    public Expression<Func<ClaimFlagFacts, bool>> FollowUpOverdue { get; }

    /// <summary>(b) A repairer thread awaits a reply, on any status, Closed included (DOM-36(b), FR-97).</summary>
    public Expression<Func<ClaimFlagFacts, bool>> ReplyOwed { get; }

    /// <summary>(c) <c>Lodged</c> ∧ reported before the market's pick-up cut-off, strictly (DOM-36(c), FR-98).</summary>
    public Expression<Func<ClaimFlagFacts, bool>> PickUpOverdue { get; }

    /// <summary>(e) Date of loss before inception, after expiry, or on or after cancellation; any status (FR-99).</summary>
    public Expression<Func<ClaimFlagFacts, bool>> CoverageAlert { get; }

    /// <summary>
    /// (g) Past <c>Lodged</c> and open, not a reopened claim with Indemnity paid above zero (H50), and no Indemnity
    /// movement since the last pick-up or reopen (DOM-36(g), FR-100).
    /// </summary>
    public Expression<Func<ClaimFlagFacts, bool>> NoReserveSet { get; }

    /// <summary>(h) Past <c>Lodged</c> and open, without a follow-up date (DOM-36(h), FR-101).</summary>
    public Expression<Func<ClaimFlagFacts, bool>> NoFollowUpDate { get; }

    /// <summary>
    /// (i) Open ∧ (a failed payment with no retry ∨ a payment requested before the market's payment cut-off, strictly)
    /// (DOM-36(i), FR-102).
    /// </summary>
    public Expression<Func<ClaimFlagFacts, bool>> PaymentNeedsAction { get; }

    /// <summary>The OR of the seven predicates (flagged-first ordering, counts).</summary>
    public Expression<Func<ClaimFlagFacts, bool>> IsFlagged { get; }

    /// <summary>The predicate of one flag.</summary>
    /// <param name="flag">The flag.</param>
    /// <returns>The flag's expression (the same instance as its property).</returns>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a defined flag.</exception>
    public Expression<Func<ClaimFlagFacts, bool>> For(NeedsAttentionFlag flag) => flag switch
    {
        NeedsAttentionFlag.FollowUpOverdue => FollowUpOverdue,
        NeedsAttentionFlag.ReplyOwed => ReplyOwed,
        NeedsAttentionFlag.PickUpOverdue => PickUpOverdue,
        NeedsAttentionFlag.CoverageAlert => CoverageAlert,
        NeedsAttentionFlag.NoReserveSet => NoReserveSet,
        NeedsAttentionFlag.NoFollowUpDate => NoFollowUpDate,
        NeedsAttentionFlag.PaymentNeedsAction => PaymentNeedsAction,
        _ => throw new ArgumentOutOfRangeException(nameof(flag), flag, null),
    };

    /// <summary>
    /// Replaces the template's cut-off parameter with a conditional over the snapshot's market codes
    /// (<c>Market == "UK" ? cutUK : Market == "IE" ? cutIE : …</c>, translated to <c>CASE</c>). A market the snapshot
    /// does not hold gets <see cref="DateTimeOffset.MinValue"/>, so nothing is earlier than it and the flag stays off.
    /// </summary>
    private static Expression<Func<ClaimFlagFacts, bool>> WithMarketCutoff(
        Expression<Func<ClaimFlagFacts, DateTimeOffset, bool>> template,
        IReadOnlyDictionary<string, DateTimeOffset> cutoffs)
    {
        var facts = template.Parameters[0];
        Expression market = Expression.Property(facts, nameof(ClaimFlagFacts.Market));
        var cutoff = Captured(DateTimeOffset.MinValue);
        foreach (var (code, instant) in cutoffs.OrderByDescending(c => c.Key, StringComparer.Ordinal))
        {
            cutoff = Expression.Condition(Expression.Equal(market, Expression.Constant(code)), Captured(instant), cutoff);
        }

        var body = new ParameterReplacer(template.Parameters[1], cutoff).Visit(template.Body);
        return Expression.Lambda<Func<ClaimFlagFacts, bool>>(body, facts);
    }

    /// <summary>The OR of the predicates' bodies over one shared parameter.</summary>
    private static Expression<Func<ClaimFlagFacts, bool>> AnyOf(params Expression<Func<ClaimFlagFacts, bool>>[] predicates)
    {
        var facts = Expression.Parameter(typeof(ClaimFlagFacts), "f");
        var body = predicates
            .Select(p => new ParameterReplacer(p.Parameters[0], facts).Visit(p.Body))
            .Aggregate(Expression.OrElse);
        return Expression.Lambda<Func<ClaimFlagFacts, bool>>(body, facts);
    }

    /// <summary>A value as a member access on a closure, which EF Core turns into a query parameter.</summary>
    private static Expression Captured<T>(T value)
    {
        Expression<Func<T>> capture = () => value;
        return capture.Body;
    }

    /// <summary>Replaces one parameter with another expression.</summary>
    private sealed class ParameterReplacer(ParameterExpression target, Expression replacement) : ExpressionVisitor
    {
        /// <inheritdoc />
        protected override Expression VisitParameter(ParameterExpression node) =>
            node == target ? replacement : base.VisitParameter(node);
    }
}
