using System.Globalization;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Domain.Tests.Support;

namespace ProtectYou.Domain.Tests.Claims;

/// <summary>
/// Unit tests for <see cref="Claim.ReleasesOnClose"/> and <see cref="CostTypeRelease"/> (T2.06; LLD-2.2
/// "Derivations" and r7.5 note; INV-14, DOM-02, EC-49). The release amount is the negative delta; the positive
/// amount users see is the assembler's mapping (R7.5-1), not tested here.
/// </summary>
public sealed class ReleasesOnCloseTests
{
    private static readonly Currency Gbp = new(PolicyTermsBuilder.DefaultCurrency);

    private static Money InGbp(decimal amount) => new(amount, Gbp);

    private static ClaimBuilder ApprovedClaim() =>
        new ClaimBuilder(new PolicyTermsBuilder().WithExcess(0m).Build())
            .WithStatus(ClaimStatus.Approved)
            .WithAssignee(ClaimBuilder.DefaultActorId);

    [Fact]
    public void One_negative_release_per_cost_type_with_outstanding_indemnity_first()
    {
        // Expense reserve arranged first, so the order comes from the rule, not from the arrangement.
        var claim = ApprovedClaim()
            .WithReserve(CostType.Expense, 600.00m)
            .WithReserve(CostType.Indemnity, 3000.00m)
            .WithPayment(p => p.WithGross(1000.00m).WithStatus(PaymentStatus.Confirmed))
            .WithPayment(p => p.WithCostType(CostType.Expense).WithGross(200.00m).WithStatus(PaymentStatus.Confirmed))
            .Build();

        var releases = claim.ReleasesOnClose();

        Assert.Collection(
            releases,
            r =>
            {
                Assert.Equal(CostType.Indemnity, r.CostType);
                Assert.Equal(InGbp(-2000.00m), r.Amount);
            },
            r =>
            {
                Assert.Equal(CostType.Expense, r.CostType);
                Assert.Equal(InGbp(-400.00m), r.Amount);
            });
    }

    [Fact]
    public void Each_release_is_minus_the_outstanding_of_its_cost_type()
    {
        var builder = ApprovedClaim()
            .WithReserve(CostType.Indemnity, 2500.00m)
            .WithReserve(CostType.Expense, 300.00m)
            .WithPayment(p => p.WithGross(700.00m).WithStatus(PaymentStatus.Confirmed));
        var claim = builder.Build();
        var financials = claim.Financials(builder.Terms);

        var releases = claim.ReleasesOnClose();

        Assert.Equal(Money.Zero(Gbp).Subtract(financials.Indemnity.Outstanding), releases[0].Amount);
        Assert.Equal(Money.Zero(Gbp).Subtract(financials.Expense.Outstanding), releases[1].Amount);
    }

    [Fact]
    public void No_release_when_nothing_is_outstanding()
    {
        // Indemnity fully paid, Expense never reserved: EC-49, no zero-value release.
        var claim = ApprovedClaim()
            .WithReserve(CostType.Indemnity, 1000.00m)
            .WithPayment(p => p.WithGross(1000.00m).WithStatus(PaymentStatus.Confirmed))
            .Build();

        Assert.Empty(claim.ReleasesOnClose());
    }

    [Fact]
    public void A_claim_with_no_reserve_has_no_release()
    {
        Assert.Empty(new ClaimBuilder().Build().ReleasesOnClose());
    }

    [Fact]
    public void A_reserve_set_back_to_zero_has_no_release()
    {
        var claim = ApprovedClaim()
            .WithReserve(CostType.Indemnity, 1000.00m)
            .WithReserve(CostType.Indemnity, 0m)
            .Build();

        Assert.Empty(claim.ReleasesOnClose());
    }

    [Fact]
    public void Only_the_cost_type_with_outstanding_is_released()
    {
        var claim = ApprovedClaim()
            .WithReserve(CostType.Indemnity, 1000.00m)
            .WithReserve(CostType.Expense, 450.00m)
            .WithPayment(p => p.WithGross(1000.00m).WithStatus(PaymentStatus.Confirmed))
            .Build();

        var release = Assert.Single(claim.ReleasesOnClose());
        Assert.Equal(CostType.Expense, release.CostType);
        Assert.Equal(InGbp(-450.00m), release.Amount);
    }

    [Fact]
    public void Failed_and_cancelled_payments_do_not_reduce_the_release()
    {
        var claim = ApprovedClaim()
            .WithReserve(CostType.Indemnity, 1000.00m)
            .WithPayment(p => p.WithGross(300.00m).WithStatus(PaymentStatus.Failed))
            .WithPayment(p => p.WithGross(200.00m).WithStatus(PaymentStatus.Cancelled))
            .Build();

        Assert.Equal(InGbp(-1000.00m), Assert.Single(claim.ReleasesOnClose()).Amount);
    }

    [Fact]
    public void Computing_the_releases_changes_nothing()
    {
        var claim = ApprovedClaim().WithReserve(CostType.Indemnity, 1000.00m).Build();
        var movementsBefore = claim.ReserveMovements.Count;
        var versionBefore = claim.Version;

        _ = claim.ReleasesOnClose();

        Assert.Equal(movementsBefore, claim.ReserveMovements.Count);
        Assert.Equal(versionBefore, claim.Version);
    }

    // CostTypeRelease (LLD-H54 P3).

    [Fact]
    public void CostTypeRelease_accepts_a_negative_amount()
    {
        var release = new CostTypeRelease(CostType.Expense, InGbp(-0.01m));

        Assert.Equal(CostType.Expense, release.CostType);
        Assert.Equal(InGbp(-0.01m), release.Amount);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("0.01")]
    [InlineData("100.00")]
    public void CostTypeRelease_refuses_a_zero_or_positive_amount(string amount)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new CostTypeRelease(CostType.Indemnity, InGbp(decimal.Parse(amount, CultureInfo.InvariantCulture))));
    }

    [Fact]
    public void CostTypeRelease_refuses_a_null_amount()
    {
        Assert.Throws<ArgumentNullException>(() => new CostTypeRelease(CostType.Indemnity, null!));
    }

    [Fact]
    public void CostTypeRelease_is_a_sealed_record_with_get_only_members_and_value_equality()
    {
        var type = typeof(CostTypeRelease);

        Assert.True(type.IsSealed);
        Assert.All(type.GetProperties(), p => Assert.Null(p.SetMethod));
        Assert.Equal(new CostTypeRelease(CostType.Indemnity, InGbp(-5m)), new CostTypeRelease(CostType.Indemnity, InGbp(-5m)));
    }
}
