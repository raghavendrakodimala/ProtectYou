using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Domain.Tests.Support;

namespace ProtectYou.Domain.Tests.Claims;

/// <summary>
/// Audit event id of a claim command (T2.07a; LLD-2.2 "Audit event id of a claim command", LD-04; NFR-09, DOM-39,
/// LD-03): every command that raises a <see cref="ClaimDomainEvent"/> allocates one non-empty version 7 id, sets it on
/// the event and passes it to every row it creates (the reserve movement of <c>SetReserve</c>, the state change of
/// <c>RequestPayment</c>); each command gets its own id; a command that raises no event creates no row.
/// </summary>
public sealed class AuditEventIdTests
{
    private const string Reason = "Repair estimate received from garage";

    private static readonly Actor Ada = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a1"), "Ada Adjuster", Role.Adjuster);
    private static readonly MarketCode Uk = new(PolicyTermsBuilder.DefaultMarket);
    private static readonly Guid RepairerId = Guid.Parse("0197a000-0000-7000-8000-0000000000d1");
    private static readonly DateOnly FollowUp = new(2026, 2, 10);

    [Fact]
    public void Every_command_sets_a_non_empty_version_7_id_on_its_event_and_no_two_commands_share_one()
    {
        // One claim through T2.04, T2.05, T2.07 and T2.08, all at the same request instant.
        var builder = new ClaimBuilder();
        var claim = builder.Build();
        var ctx = Ctx();

        ClaimDomainEvent[] events =
        [
            claim.PickUp(Ada, new CommandContextBuilder().Build()).Value,
            claim.AskForInformation(Ada, Reason, FollowUp, ctx).Value,
            claim.RecordInformationReceived(Ada, ctx).Value,
            claim.SetFollowUpDate(Ada, FollowUp.AddDays(1), ctx).Value,
            claim.SetReserve(Ada, CostType.Indemnity, "3000.00", Reason, ctx).Value!,
            claim.Approve(Ada, builder.Terms, null, ctx).Value,
            claim.BackToAssessment(Ada, Reason, ctx).Value,
            claim.Approve(Ada, builder.Terms, null, ctx).Value,
            claim.RequestPayment(Ada, Indemnity("1500.00"), Repairer(), builder.Terms, ctx).Value,
        ];

        Assert.All(events, e =>
        {
            Assert.NotEqual(Guid.Empty, e.AuditEventId);
            Assert.Equal(7, e.AuditEventId.Version);
        });
        Assert.Equal(events.Length, events.Select(e => e.AuditEventId).Distinct().Count());
    }

    [Fact]
    public void SetReserve_movement_carries_its_event_id()
    {
        var claim = InAssessment().Build();

        var evt = claim.SetReserve(Ada, CostType.Indemnity, "3000.00", Reason, Ctx()).Value!;

        var movement = Assert.Single(claim.ReserveMovements);
        Assert.Equal(evt.AuditEventId, movement.AuditEventId);
        Assert.NotEqual(Guid.Empty, movement.AuditEventId);
        Assert.NotEqual(movement.Id, movement.AuditEventId);
    }

    [Fact]
    public void Each_SetReserve_movement_carries_the_id_of_its_own_event()
    {
        var claim = InAssessment().Build();
        var ctx = Ctx();

        var first = claim.SetReserve(Ada, CostType.Indemnity, "3000.00", Reason, ctx).Value!;
        var second = claim.SetReserve(Ada, CostType.Indemnity, "3500.00", Reason, ctx).Value!;

        Assert.Equal(2, claim.ReserveMovements.Count);
        Assert.Equal(first.AuditEventId, claim.ReserveMovements[0].AuditEventId);
        Assert.Equal(second.AuditEventId, claim.ReserveMovements[1].AuditEventId);
        Assert.NotEqual(first.AuditEventId, second.AuditEventId);
    }

    [Fact]
    public void SetReserve_to_the_same_total_raises_no_event_and_creates_no_row()
    {
        var claim = InAssessment().WithReserve(CostType.Indemnity, 3000.00m).Build();
        var before = claim.ReserveMovements[0];

        var result = claim.SetReserve(Ada, CostType.Indemnity, "3000.00", Reason, Ctx());

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value);
        Assert.Same(before, Assert.Single(claim.ReserveMovements));
    }

    [Fact]
    public void RequestPayment_state_change_carries_its_event_id()
    {
        var builder = new ClaimBuilder()
            .WithStatus(ClaimStatus.Approved)
            .WithAssignee(Ada.UserId)
            .WithReserve(CostType.Indemnity, 3000.00m);
        var claim = builder.Build();
        var ctx = Ctx();

        var first = claim.RequestPayment(Ada, Indemnity("1500.00"), Repairer(), builder.Terms, ctx).Value;
        var second = claim.RequestPayment(Ada, Indemnity("800.00"), Repairer(), builder.Terms, ctx).Value;

        Assert.Equal(first.AuditEventId, Assert.Single(claim.Payments[0].History).AuditEventId);
        Assert.Equal(second.AuditEventId, Assert.Single(claim.Payments[1].History).AuditEventId);
        Assert.NotEqual(first.AuditEventId, second.AuditEventId);
    }

    private static ClaimBuilder InAssessment() =>
        new ClaimBuilder().WithStatus(ClaimStatus.InAssessment).WithAssignee(Ada.UserId);

    private static PaymentInstruction Indemnity(string gross) =>
        new(CostType.Indemnity, PayeeType.Repairer, RepairerId, null, gross, null);

    private static PayeeInfo Repairer() => new(PayeeType.Repairer, RepairerId, Uk, null);

    private static CommandContext Ctx() => new CommandContextBuilder().WithAssignee(Ada).Build();
}
