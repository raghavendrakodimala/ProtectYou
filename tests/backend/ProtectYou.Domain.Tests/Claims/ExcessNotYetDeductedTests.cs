using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Domain.Tests.Support;

namespace ProtectYou.Domain.Tests.Claims;

/// <summary>
/// Unit tests for the H51 warning <see cref="ClaimFinancials.ExcessNotYetDeducted"/> (T2.06; LD-22, LLD-2.2
/// "Derivations"; DOM-91, AC-30.3, SAR-3-06). The warning is a <see cref="Money"/> value or null, never a flag,
/// and computing it changes nothing on the claim.
/// </summary>
public sealed class ExcessNotYetDeductedTests
{
    private const decimal PolicyExcess = 500.00m;
    private const decimal GrossA = 1500.00m;
    private const decimal GrossB = 800.00m;

    private static readonly Currency Gbp = new(PolicyTermsBuilder.DefaultCurrency);

    private static ClaimBuilder ApprovedClaim() =>
        new ClaimBuilder(new PolicyTermsBuilder().WithExcess(PolicyExcess).Build())
            .WithStatus(ClaimStatus.Approved)
            .WithAssignee(ClaimBuilder.DefaultActorId)
            .WithReserve(CostType.Indemnity, 3000.00m);

    /// <summary>Payment A (gross 1,500.00, excess 500.00) and payment B (gross 800.00, excess 0.00) in the given states.</summary>
    private static ClaimBuilder WithPaymentsAB(PaymentStatus a, PaymentStatus b) =>
        ApprovedClaim()
            .WithPayment(p => p.WithGross(GrossA).WithExcessApplied(PolicyExcess).WithStatus(a))
            .WithPayment(p => p.WithGross(GrossB).WithExcessApplied(0m).WithStatus(b));

    private static ClaimFinancials FinancialsOf(ClaimBuilder builder) => builder.Build().Financials(builder.Terms);

    [Fact]
    public void AC30_3_step1_A_requested_with_the_full_excess_shows_no_warning()
    {
        var builder = ApprovedClaim()
            .WithPayment(p => p.WithGross(GrossA).WithExcessApplied(PolicyExcess));

        var financials = FinancialsOf(builder);

        Assert.Equal(new Money(0m, Gbp), financials.RemainingExcess);
        Assert.Null(financials.ExcessNotYetDeducted);
    }

    [Fact]
    public void AC30_3_step2_B_requested_with_no_excess_still_shows_no_warning()
    {
        var financials = FinancialsOf(WithPaymentsAB(PaymentStatus.Requested, PaymentStatus.Requested));

        Assert.Equal(new Money(0m, Gbp), financials.RemainingExcess);
        Assert.Null(financials.ExcessNotYetDeducted);
    }

    [Fact]
    public void AC30_3_step3_A_fails_shows_the_full_excess_and_leaves_B_unchanged()
    {
        var builder = WithPaymentsAB(PaymentStatus.Failed, PaymentStatus.Requested);
        var claim = builder.Build();

        var financials = claim.Financials(builder.Terms);

        Assert.Equal(new Money(PolicyExcess, Gbp), financials.RemainingExcess);
        Assert.Equal(new Money(PolicyExcess, Gbp), financials.ExcessNotYetDeducted);
        var b = claim.Payments[1];
        Assert.Equal(PaymentStatus.Requested, b.Status);
        Assert.Equal(new Money(GrossB, Gbp), b.Gross);
        Assert.Equal(new Money(0m, Gbp), b.ExcessApplied);
        Assert.Equal(new Money(GrossB, Gbp), b.Net);
    }

    [Fact]
    public void AC30_3_step4_B_confirmed_still_shows_the_warning()
    {
        var financials = FinancialsOf(WithPaymentsAB(PaymentStatus.Failed, PaymentStatus.Confirmed));

        Assert.Equal(new Money(PolicyExcess, Gbp), financials.ExcessNotYetDeducted);
    }

    [Fact]
    public void No_indemnity_payment_shows_no_warning()
    {
        var financials = FinancialsOf(ApprovedClaim());

        Assert.Equal(new Money(PolicyExcess, Gbp), financials.RemainingExcess);
        Assert.Null(financials.ExcessNotYetDeducted);
    }

    [Theory]
    [InlineData(PaymentStatus.Requested)]
    [InlineData(PaymentStatus.Confirmed)]
    public void Excess_applied_on_a_waiting_or_confirmed_payment_shows_no_warning(PaymentStatus status)
    {
        var financials = FinancialsOf(ApprovedClaim()
            .WithPayment(p => p.WithGross(GrossA).WithExcessApplied(PolicyExcess).WithStatus(status)));

        Assert.Equal(new Money(0m, Gbp), financials.RemainingExcess);
        Assert.Null(financials.ExcessNotYetDeducted);
    }

    [Theory]
    [InlineData(PaymentStatus.Requested)]
    [InlineData(PaymentStatus.Confirmed)]
    public void Expense_payments_only_show_no_warning(PaymentStatus status)
    {
        var financials = FinancialsOf(ApprovedClaim()
            .WithReserve(CostType.Expense, 1000.00m)
            .WithPayment(p => p.WithCostType(CostType.Expense).WithGross(400.00m).WithStatus(status)));

        Assert.Equal(new Money(PolicyExcess, Gbp), financials.RemainingExcess);
        Assert.Null(financials.ExcessNotYetDeducted);
    }

    [Theory]
    [InlineData(PaymentStatus.Failed)]
    [InlineData(PaymentStatus.Cancelled)]
    public void Only_final_unsuccessful_indemnity_payments_show_no_warning(PaymentStatus status)
    {
        var financials = FinancialsOf(ApprovedClaim()
            .WithPayment(p => p.WithGross(GrossA).WithExcessApplied(PolicyExcess).WithStatus(status)));

        Assert.Equal(new Money(PolicyExcess, Gbp), financials.RemainingExcess);
        Assert.Null(financials.ExcessNotYetDeducted);
    }

    [Fact]
    public void A_policy_with_no_excess_never_shows_the_warning()
    {
        var builder = new ClaimBuilder(new PolicyTermsBuilder().WithExcess(0m).Build())
            .WithStatus(ClaimStatus.Approved)
            .WithReserve(CostType.Indemnity, 3000.00m)
            .WithPayment(p => p.WithGross(GrossB));

        Assert.Null(FinancialsOf(builder).ExcessNotYetDeducted);
    }

    [Fact]
    public void The_warning_is_a_money_value_and_computing_it_changes_nothing()
    {
        // Not a flag (LD-22): the member is a nullable Money, and reading it moves nothing and never bumps the version.
        Assert.Equal(typeof(Money), typeof(ClaimFinancials).GetProperty(nameof(ClaimFinancials.ExcessNotYetDeducted))!.PropertyType);

        var builder = WithPaymentsAB(PaymentStatus.Failed, PaymentStatus.Requested);
        var claim = builder.Build();
        var versionBefore = claim.Version;
        var statusBefore = claim.Status;
        var paymentStatusesBefore = claim.Payments.Select(p => p.Status).ToList();
        var movementsBefore = claim.ReserveMovements.Count;

        _ = claim.Financials(builder.Terms);

        Assert.Equal(versionBefore, claim.Version);
        Assert.Equal(statusBefore, claim.Status);
        Assert.Equal(paymentStatusesBefore, claim.Payments.Select(p => p.Status));
        Assert.Equal(movementsBefore, claim.ReserveMovements.Count);
    }
}
