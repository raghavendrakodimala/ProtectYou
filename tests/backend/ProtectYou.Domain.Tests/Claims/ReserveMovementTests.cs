using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Domain.Tests.Support;

namespace ProtectYou.Domain.Tests.Claims;

/// <summary>
/// <c>ReserveMovement.Create</c> (T2.07a; LLD-2.2 "Audit event id of a claim command", LD-04; the row rules of
/// <c>reserve_movements</c>: <c>ck_rm_total</c>, <c>ck_rm_release</c>, <c>ck_rm_nonzero</c>): an <c>Initial</c> movement
/// takes any change, an <c>Adjustment</c> a non-zero one, a <c>Release</c> a negative one, the total is never negative,
/// and every movement carries the non-empty audit event id its command allocated. Breaking a rule is a programming
/// error (an exception), never a refusal. <c>Create</c> is internal and the Domain has no <c>InternalsVisibleTo</c>
/// (LLD-2.2 "Domain test support"), so the tests reach it by reflection through <see cref="PrivateAccess.InvokeStatic"/>.
/// </summary>
public sealed class ReserveMovementTests
{
    private static readonly Currency Sterling = new(PolicyTermsBuilder.DefaultCurrency);
    private static readonly Guid ActorId = Guid.Parse("0197a000-0000-7000-8000-0000000000a1");
    private static readonly Guid AuditEventId = Guid.CreateVersion7(CommandContextBuilder.DefaultNow);

    [Fact]
    public void Movement_carries_the_audit_event_id_and_its_own_version_7_id()
    {
        var ctx = new CommandContextBuilder().Build();

        var movement = Create(ReserveMovementKind.Initial, 3000.00m, 3000.00m, AuditEventId, "Repair estimate", ctx);

        Assert.Equal(AuditEventId, movement.AuditEventId);
        Assert.Equal(7, movement.Id.Version);
        Assert.NotEqual(movement.AuditEventId, movement.Id);
        Assert.Equal(CostType.Indemnity, movement.CostType);
        Assert.Equal(ReserveMovementKind.Initial, movement.Kind);
        Assert.Equal(Gbp(3000.00m), movement.Delta);
        Assert.Equal(Gbp(3000.00m), movement.ResultingTotal);
        Assert.Equal("Repair estimate", movement.Reason);
        Assert.Equal(ActorId, movement.ActorId);
        Assert.Equal(ctx.Now, movement.OccurredAt);
    }

    [Fact]
    public void Empty_audit_event_id_throws()
    {
        var error = Assert.Throws<ArgumentException>(
            () => Create(ReserveMovementKind.Initial, 3000.00m, 3000.00m, Guid.Empty));

        Assert.Equal("auditEventId", error.ParamName);
    }

    [Theory]
    [InlineData(3000.00, 3000.00)]
    [InlineData(0.00, 0.00)]
    [InlineData(-500.00, 0.00)]
    public void Initial_takes_any_change_with_a_total_of_zero_or_more(decimal delta, decimal total)
    {
        var movement = Create(ReserveMovementKind.Initial, delta, total, AuditEventId);

        Assert.Equal(Gbp(delta), movement.Delta);
        Assert.Equal(Gbp(total), movement.ResultingTotal);
    }

    [Theory]
    [InlineData(ReserveMovementKind.Initial, 0.00, -0.01)]
    [InlineData(ReserveMovementKind.Adjustment, -3000.00, -1.00)]
    [InlineData(ReserveMovementKind.Release, -3000.00, -1.00)]
    public void Negative_total_throws_for_every_kind(ReserveMovementKind kind, decimal delta, decimal total)
    {
        var error = Assert.Throws<ArgumentOutOfRangeException>(() => Create(kind, delta, total, AuditEventId));

        Assert.Equal("resultingTotal", error.ParamName);
    }

    [Theory]
    [InlineData(500.00, 3500.00)]
    [InlineData(-500.00, 2500.00)]
    public void Adjustment_takes_a_non_zero_change(decimal delta, decimal total)
    {
        var movement = Create(ReserveMovementKind.Adjustment, delta, total, AuditEventId);

        Assert.Equal(ReserveMovementKind.Adjustment, movement.Kind);
        Assert.Equal(Gbp(delta), movement.Delta);
    }

    [Fact]
    public void Adjustment_with_a_zero_change_throws()
    {
        var error = Assert.Throws<ArgumentOutOfRangeException>(
            () => Create(ReserveMovementKind.Adjustment, 0.00m, 3000.00m, AuditEventId));

        Assert.Equal("delta", error.ParamName);
    }

    [Fact]
    public void Release_takes_a_negative_change()
    {
        var movement = Create(ReserveMovementKind.Release, -3000.00m, 0.00m, AuditEventId);

        Assert.Equal(ReserveMovementKind.Release, movement.Kind);
        Assert.Equal(Gbp(-3000.00m), movement.Delta);
    }

    [Theory]
    [InlineData(0.00, 3000.00)]
    [InlineData(500.00, 3500.00)]
    public void Release_with_a_zero_or_positive_change_throws(decimal delta, decimal total)
    {
        var error = Assert.Throws<ArgumentOutOfRangeException>(
            () => Create(ReserveMovementKind.Release, delta, total, AuditEventId));

        Assert.Equal("delta", error.ParamName);
    }

    private static ReserveMovement Create(
        ReserveMovementKind kind,
        decimal delta,
        decimal total,
        Guid auditEventId,
        string? reason = null,
        CommandContext? ctx = null) =>
        PrivateAccess.InvokeStatic<ReserveMovement>(
            typeof(ReserveMovement),
            "Create",
            CostType.Indemnity,
            kind,
            Gbp(delta),
            Gbp(total),
            reason,
            ActorId,
            auditEventId,
            ctx ?? new CommandContextBuilder().Build());

    private static Money Gbp(decimal amount) => new(amount, Sterling);
}
