using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using ProtectYou.Application.Caseload;
using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Claims.Flags;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Persistence;
using DomainPolicy = ProtectYou.Domain.Policy.Policy;

namespace ProtectYou.Infrastructure.Caseload;

/// <summary>
/// The flag facts as one EF-translatable projection with correlated subqueries (LLD-2.8 "Facts projection", LD-10,
/// ADR-0006, RK-2 prototype). No raw SQL: every fact translates, so no SA-05 fallback is used. Each fact is derived
/// from rows only; thresholds and the clock live in the Domain's <see cref="FlagRules"/>. Scoped; read-only.
/// </summary>
/// <remarks>
/// RK-2 finding: EF Core translates a <c>Select</c> into the positional <see cref="ClaimFlagFacts"/> but cannot filter
/// or order on a member of a constructor-built value. <see cref="Flags"/> therefore substitutes the facts' source
/// expressions into each Domain predicate (member access on the constructor call resolves to its argument) and
/// builds an initialiser-shaped <see cref="ClaimFlags"/>, which EF Core can filter, order and page. The predicates
/// themselves are the Domain's, unchanged.
/// </remarks>
/// <param name="context">The request's context.</param>
public sealed class EfFlagFactsQuery(WorkbenchDbContext context) : IFlagFactsQuery
{
    /// <summary>The shadow foreign key of payments and reserve movements (the aggregate holds no claim id).</summary>
    private const string ClaimIdProperty = "ClaimId";

    /// <summary>The flag facts of every claim as an unevaluated query; read with <c>Select</c> only.</summary>
    /// <returns>One <see cref="ClaimFlagFactsRow"/> per claim.</returns>
    public IQueryable<ClaimFlagFactsRow> Facts() => Facts(null);

    /// <inheritdoc />
    public async Task<ClaimFlagFacts?> GetFactsAsync(Guid claimId, CancellationToken ct)
    {
        var rows = await Facts(claimId).Select(r => r.Facts).Take(1).ToListAsync(ct);
        return rows.Count == 0 ? null : rows[0];
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<NeedsAttentionFlag>> GetFlagsAsync(Guid claimId, FlagEvaluationContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);

        var rows = await Flags(new FlagRules(context), claimId).Take(1).ToListAsync(ct);
        if (rows.Count == 0)
        {
            return [];
        }

        var f = rows[0];
        var set = new List<NeedsAttentionFlag>(7);
        if (f.FollowUpOverdue) { set.Add(NeedsAttentionFlag.FollowUpOverdue); }
        if (f.ReplyOwed) { set.Add(NeedsAttentionFlag.ReplyOwed); }
        if (f.PickUpOverdue) { set.Add(NeedsAttentionFlag.PickUpOverdue); }
        if (f.CoverageAlert) { set.Add(NeedsAttentionFlag.CoverageAlert); }
        if (f.NoReserveSet) { set.Add(NeedsAttentionFlag.NoReserveSet); }
        if (f.NoFollowUpDate) { set.Add(NeedsAttentionFlag.NoFollowUpDate); }
        if (f.PaymentNeedsAction) { set.Add(NeedsAttentionFlag.PaymentNeedsAction); }
        return set;
    }

    /// <summary>The facts of every claim, or of one claim filtered before the projection.</summary>
    private IQueryable<ClaimFlagFactsRow> Facts(Guid? claimId)
    {
        var c = Expression.Parameter(typeof(Claim), "c");
        var p = Expression.Parameter(typeof(DomainPolicy), "p");
        var row = Expression.New(
            typeof(ClaimFlagFactsRow).GetConstructors().Single(),
            Expression.Property(c, nameof(Claim.Id)),
            FactsOf(c, p));
        return Source(Expression.Lambda<Func<Claim, DomainPolicy, ClaimFlagFactsRow>>(row, c, p), claimId);
    }

    /// <summary>
    /// The seven flags and their OR for every claim, evaluated by the database from the given rules, as an unevaluated
    /// query that can be filtered, ordered and paged further.
    /// </summary>
    /// <param name="rules">The Domain predicates built from the read's context.</param>
    /// <returns>One <see cref="ClaimFlags"/> per claim.</returns>
    public IQueryable<ClaimFlags> Flags(FlagRules rules) => Flags(rules, null);

    /// <summary>The flags of every claim, or of one claim filtered before the projection.</summary>
    private IQueryable<ClaimFlags> Flags(FlagRules rules, Guid? claimId)
    {
        ArgumentNullException.ThrowIfNull(rules);

        var c = Expression.Parameter(typeof(Claim), "c");
        var p = Expression.Parameter(typeof(DomainPolicy), "p");
        var facts = FactsOf(c, p);

        MemberAssignment Bind(string member, Expression<Func<ClaimFlagFacts, bool>> predicate) =>
            Expression.Bind(typeof(ClaimFlags).GetProperty(member)!, Resolve(predicate, facts));

        var flags = Expression.MemberInit(
            Expression.New(typeof(ClaimFlags)),
            Expression.Bind(typeof(ClaimFlags).GetProperty(nameof(ClaimFlags.ClaimId))!, Expression.Property(c, nameof(Claim.Id))),
            Bind(nameof(ClaimFlags.FollowUpOverdue), rules.FollowUpOverdue),
            Bind(nameof(ClaimFlags.ReplyOwed), rules.ReplyOwed),
            Bind(nameof(ClaimFlags.PickUpOverdue), rules.PickUpOverdue),
            Bind(nameof(ClaimFlags.CoverageAlert), rules.CoverageAlert),
            Bind(nameof(ClaimFlags.NoReserveSet), rules.NoReserveSet),
            Bind(nameof(ClaimFlags.NoFollowUpDate), rules.NoFollowUpDate),
            Bind(nameof(ClaimFlags.PaymentNeedsAction), rules.PaymentNeedsAction),
            Bind(nameof(ClaimFlags.IsFlagged), rules.IsFlagged));
        return Source(Expression.Lambda<Func<Claim, DomainPolicy, ClaimFlags>>(flags, c, p), claimId);
    }

    /// <summary>The claim joined to its policy, shaped by <paramref name="shape"/>.</summary>
    private IQueryable<T> Source<T>(Expression<Func<Claim, DomainPolicy, T>> shape, Guid? claimId)
    {
        var claims = context.Set<Claim>().AsNoTracking();
        if (claimId is { } id)
        {
            claims = claims.Where(c => c.Id == id);
        }

        return claims.Join(context.Set<DomainPolicy>().AsNoTracking(), c => c.PolicyId, p => p.Id, shape);
    }

    /// <summary>The constructor call of <see cref="ClaimFlagFacts"/> over a claim and its policy.</summary>
    private NewExpression FactsOf(ParameterExpression c, ParameterExpression p)
    {
        Expression<Func<Claim, DomainPolicy, ClaimFlagFacts>> shape = (claim, policy) => new ClaimFlagFacts(
            claim.Status,
            claim.Market.Value,
            claim.FollowUpDate,
            claim.ReportedAt,
            claim.Loss.DateOfLoss,
            policy.InceptionDate,
            policy.ExpiryDate,
            policy.CancellationDate,

            // A repairer thread whose latest message (occurred_at, then sequence) is inbound.
            context.Set<Message>().Any(m => m.ClaimId == claim.Id
                && m.RecipientType == RecipientType.Repairer
                && m.Direction == MessageDirection.Inbound
                && !context.Set<Message>().Any(n => n.ClaimId == claim.Id
                    && n.RepairerId == m.RepairerId
                    && (n.OccurredAt > m.OccurredAt || (n.OccurredAt == m.OccurredAt && n.Sequence > m.Sequence)))),

            context.Set<AuditEvent>()
                .Where(a => a.ClaimId == claim.Id && (a.Type == AuditEventType.PickedUp || a.Type == AuditEventType.Reopened))
                .Max(a => (DateTimeOffset?)a.OccurredAt),
            context.Set<ReserveMovement>()
                .Where(m => EF.Property<Guid>(m, ClaimIdProperty) == claim.Id
                    && m.CostType == CostType.Indemnity
                    && m.Kind != ReserveMovementKind.Release)
                .Max(m => (DateTimeOffset?)m.OccurredAt),
            claim.ReopenCount,
            context.Set<Payment>()
                .Where(x => EF.Property<Guid>(x, ClaimIdProperty) == claim.Id
                    && x.CostType == CostType.Indemnity
                    && x.Status == PaymentStatus.Confirmed)
                .Sum(x => (decimal?)x.Net.Amount) ?? 0m,

            // A Failed payment that no payment names as its retry.
            context.Set<Payment>().Any(f => EF.Property<Guid>(f, ClaimIdProperty) == claim.Id
                && f.Status == PaymentStatus.Failed
                && !context.Set<Payment>().Any(r => r.RetryOfPaymentId == f.Id)),

            // Requested only: S2 payments awaiting approval included, Authorised excluded (DQ-2).
            context.Set<Payment>()
                .Where(x => EF.Property<Guid>(x, ClaimIdProperty) == claim.Id && x.Status == PaymentStatus.Requested)
                .Min(x => (DateTimeOffset?)x.RequestedAt),

            // S4 facts (DOM-102): the Indemnity reserve is the sum of its movements' changes.
            context.Set<ReserveMovement>()
                .Where(m => EF.Property<Guid>(m, ClaimIdProperty) == claim.Id && m.CostType == CostType.Indemnity)
                .Sum(m => (decimal?)m.Delta.Amount) ?? 0m,
            policy.Excess.Amount,
            policy.Line);

        var body = new Replacer(shape.Parameters[0], c).Visit(shape.Body);
        return (NewExpression)new Replacer(shape.Parameters[1], p).Visit(body);
    }

    /// <summary>A predicate over the facts as an expression over the facts' source, with no constructor member access left.</summary>
    private static Expression Resolve(Expression<Func<ClaimFlagFacts, bool>> predicate, NewExpression facts)
    {
        var substituted = new Replacer(predicate.Parameters[0], facts).Visit(predicate.Body);
        return new ConstructorMemberResolver().Visit(substituted);
    }

    /// <summary>Replaces one parameter with an expression.</summary>
    private sealed class Replacer(ParameterExpression target, Expression replacement) : ExpressionVisitor
    {
        /// <inheritdoc />
        protected override Expression VisitParameter(ParameterExpression node) => node == target ? replacement : base.VisitParameter(node);
    }

    /// <summary>Whether the expression is <c>claim.Market.Value</c>.</summary>
    private static bool IsMarketText(Expression expression) =>
        expression is MemberExpression { Member.Name: nameof(MarketCode.Value), Expression: MemberExpression { Type: var type } }
        && type == typeof(MarketCode);

    /// <summary>
    /// Turns <c>new ClaimFlagFacts(a, b, …).Member</c> into the constructor argument that initialises <c>Member</c>
    /// (the record's positional parameters and properties share their names).
    /// </summary>
    private sealed class ConstructorMemberResolver : ExpressionVisitor
    {
        /// <inheritdoc />
        protected override Expression VisitBinary(BinaryExpression node)
        {
            // The market column is stored through a value converter (<c>MarketCode</c> to text), so EF Core cannot
            // translate <c>Market.Value</c> in a filter. The rules compare the market text with a code constant;
            // compare the converted column with the same code as a <c>MarketCode</c> instead (the same SQL equality).
            if (node.NodeType == ExpressionType.Equal)
            {
                var left = Visit(node.Left);
                var right = Visit(node.Right);
                if (IsMarketText(left) && right is ConstantExpression { Value: string code })
                {
                    return Expression.Equal(((MemberExpression)left).Expression!, Expression.Constant(new MarketCode(code)));
                }

                if (IsMarketText(right) && left is ConstantExpression { Value: string leftCode })
                {
                    return Expression.Equal(Expression.Constant(new MarketCode(leftCode)), ((MemberExpression)right).Expression!);
                }

                return node.Update(left, node.Conversion, right);
            }

            return base.VisitBinary(node);
        }

        /// <inheritdoc />
        protected override Expression VisitMember(MemberExpression node)
        {
            if (node.Expression is NewExpression { Constructor: not null } created && created.Type == typeof(ClaimFlagFacts))
            {
                var parameters = created.Constructor.GetParameters();
                for (var i = 0; i < parameters.Length; i++)
                {
                    if (string.Equals(parameters[i].Name, node.Member.Name, StringComparison.Ordinal))
                    {
                        return Visit(created.Arguments[i]);
                    }
                }
            }

            return base.VisitMember(node);
        }
    }
}
