using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Policy;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Domain.Tests.Support;

namespace ProtectYou.Domain.Tests.Claims;

/// <summary>
/// AC-67.10, the domain part: an approval request never expires. Whatever the clock says, a payment awaiting approval stays
/// awaiting approval and the Claims Manager can still decide it. The threshold is GBP 5,000.00 (the demo value).
/// </summary>
public sealed class PaymentApprovalNoExpiryTests
{
    private static readonly Actor Ada = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a1"), "Ada Adjuster", Role.Adjuster);
    private static readonly Actor Max = new(Guid.Parse("0197a000-0000-7000-8000-0000000000a3"), "Max Manager", Role.Manager);
    private static readonly Guid RepairerId = Guid.Parse("0197a000-0000-7000-8000-0000000000d1");

    [Theory]
    [InlineData(3)]
    [InlineData(30)]
    [InlineData(400)]
    public void AC_67_10_a_payment_awaiting_approval_for_days_is_still_awaiting_and_can_still_be_approved(int days)
    {
        var claim = Awaiting().Build();
        var payment = Assert.Single(claim.Payments);
        var later = Context(payment.RequestedAt.AddDays(days));

        Assert.True(payment.IsAwaitingApproval());
        Assert.Equal(PaymentStatus.Requested, payment.Status);
        var history = payment.History.Count;

        var result = claim.ApprovePayment(Max, 1, later);

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.Error.Code);
        Assert.Equal(PaymentStatus.Authorised, payment.Status);
        Assert.Equal(history + 1, payment.History.Count);
    }

    [Fact]
    public void AC_67_10_a_payment_awaiting_approval_for_days_can_still_be_rejected()
    {
        var claim = Awaiting().Build();
        var payment = Assert.Single(claim.Payments);

        var result = claim.RejectPayment(Max, 1, "Invoice not itemised; resubmit with a breakdown", Context(payment.RequestedAt.AddDays(30)));

        Assert.True(result.IsSuccess, result.IsSuccess ? string.Empty : result.Error.Code);
        Assert.Equal(PaymentStatus.Rejected, payment.Status);
    }

    private static ClaimBuilder Awaiting() =>
        new ClaimBuilder(new PolicyTermsBuilder().WithExcess(500.00m).Build())
            .WithStatus(ClaimStatus.Approved)
            .WithAssignee(Ada.UserId)
            .WithReserve(CostType.Indemnity, 20000.00m)
            .WithPayment(p => p.WithPayee(PayeeType.Repairer, RepairerId).WithGross(6500.00m).WithExcessApplied(500.00m).RequiringApproval());

    private static CommandContext Context(DateTimeOffset at) =>
        new CommandContextBuilder().WithApprovalThreshold(5000.00m).WithAssignee(Ada).At(at).Build();
}
