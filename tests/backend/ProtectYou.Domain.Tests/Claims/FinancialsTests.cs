using System.Globalization;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Domain.Tests.Support;

namespace ProtectYou.Domain.Tests.Claims;

/// <summary>
/// Unit tests for <see cref="Claim.Financials"/>, <see cref="ClaimFinancials"/> and <see cref="CostTypeBalance"/>
/// (T2.06; LLD-2.2 "Derivations", INV-24; DOM-06, DOM-08, DOM-68, DOM-80, DOM-88; AC-30.2, AC-33.x, US-34).
/// The H51 warning has its own class, <see cref="ExcessNotYetDeductedTests"/>.
/// </summary>
public sealed class FinancialsTests
{
    private static readonly Currency Gbp = new(PolicyTermsBuilder.DefaultCurrency);
    private static readonly Currency Aud = new("AUD");

    private static Money InGbp(decimal amount) => new(amount, Gbp);

    private static ClaimBuilder ApprovedClaim(decimal excess = 500.00m) =>
        new ClaimBuilder(new PolicyTermsBuilder().WithExcess(excess).Build())
            .WithStatus(ClaimStatus.Approved)
            .WithAssignee(ClaimBuilder.DefaultActorId);

    private static ClaimFinancials FinancialsOf(ClaimBuilder builder) => builder.Build().Financials(builder.Terms);

    [Fact]
    public void A_claim_with_no_reserve_and_no_payments_is_all_zero_in_the_claim_currency()
    {
        var financials = FinancialsOf(new ClaimBuilder());

        foreach (var balance in new[] { financials.Indemnity, financials.Expense, financials.Total })
        {
            Assert.All(
                new[] { balance.Reserve, balance.Paid, balance.Waiting, balance.Outstanding, balance.AvailableToPay, balance.Incurred, balance.Floor },
                m => Assert.Equal(Money.Zero(Gbp), m));
        }

        Assert.Equal(InGbp(PolicyTermsBuilder.DefaultExcess), financials.PolicyExcess);
        Assert.Equal(InGbp(PolicyTermsBuilder.DefaultExcess), financials.RemainingExcess);
        Assert.Null(financials.ExcessNotYetDeducted);
    }

    [Fact]
    public void AC33_1_paid_outstanding_available_and_incurred()
    {
        var financials = FinancialsOf(ApprovedClaim(excess: 0m)
            .WithReserve(CostType.Indemnity, 3000.00m)
            .WithPayment(p => p.WithGross(1800.00m).WithStatus(PaymentStatus.Confirmed))
            .WithPayment(p => p.WithGross(500.00m)));

        var indemnity = financials.Indemnity;
        Assert.Equal(InGbp(3000.00m), indemnity.Reserve);
        Assert.Equal(InGbp(1800.00m), indemnity.Paid);
        Assert.Equal(InGbp(500.00m), indemnity.Waiting);
        Assert.Equal(InGbp(1200.00m), indemnity.Outstanding);
        Assert.Equal(InGbp(700.00m), indemnity.AvailableToPay);
        Assert.Equal(InGbp(3000.00m), indemnity.Incurred);
        Assert.Equal(InGbp(2300.00m), indemnity.Floor);
    }

    [Fact]
    public void AC33_2_sending_the_waiting_payment_moves_it_to_paid()
    {
        var financials = FinancialsOf(ApprovedClaim(excess: 0m)
            .WithReserve(CostType.Indemnity, 3000.00m)
            .WithPayment(p => p.WithGross(1800.00m).WithStatus(PaymentStatus.Confirmed))
            .WithPayment(p => p.WithGross(500.00m).WithStatus(PaymentStatus.Confirmed)));

        Assert.Equal(InGbp(2300.00m), financials.Indemnity.Paid);
        Assert.Equal(InGbp(700.00m), financials.Indemnity.Outstanding);
        Assert.Equal(InGbp(700.00m), financials.Indemnity.AvailableToPay);
        Assert.Equal(InGbp(0m), financials.Indemnity.Waiting);
    }

    [Fact]
    public void Reserve_is_the_sum_of_movement_deltas_and_equals_the_latest_resulting_total()
    {
        var claim = new ClaimBuilder()
            .WithReserve(CostType.Indemnity, 1000.00m)
            .WithReserve(CostType.Indemnity, 2500.00m)
            .WithReserve(CostType.Indemnity, 1800.00m)
            .Build();

        var financials = claim.Financials(new PolicyTermsBuilder().Build());

        Assert.Equal(InGbp(1800.00m), financials.Indemnity.Reserve);
        Assert.Equal(claim.ReserveMovements[^1].ResultingTotal, financials.Indemnity.Reserve);
    }

    [Fact]
    public void Paid_and_waiting_use_the_net_and_ignore_failed_and_cancelled_payments()
    {
        var financials = FinancialsOf(ApprovedClaim()
            .WithReserve(CostType.Indemnity, 5000.00m)
            .WithPayment(p => p.WithGross(1500.00m).WithExcessApplied(500.00m).WithStatus(PaymentStatus.Confirmed))
            .WithPayment(p => p.WithGross(400.00m))
            .WithPayment(p => p.WithGross(900.00m).WithStatus(PaymentStatus.Failed))
            .WithPayment(p => p.WithGross(700.00m).WithStatus(PaymentStatus.Cancelled)));

        Assert.Equal(InGbp(1000.00m), financials.Indemnity.Paid);
        Assert.Equal(InGbp(400.00m), financials.Indemnity.Waiting);
        Assert.Equal(InGbp(4000.00m), financials.Indemnity.Outstanding);
        Assert.Equal(InGbp(3600.00m), financials.Indemnity.AvailableToPay);
    }

    [Fact]
    public void Cost_types_are_kept_apart_and_the_total_is_their_component_wise_sum()
    {
        // AC-33.3: the Expense amount is never used for Indemnity.
        var financials = FinancialsOf(ApprovedClaim(excess: 0m)
            .WithReserve(CostType.Indemnity, 1000.00m)
            .WithReserve(CostType.Expense, 600.00m)
            .WithPayment(p => p.WithGross(1000.00m).WithStatus(PaymentStatus.Confirmed))
            .WithPayment(p => p.WithCostType(CostType.Expense).WithGross(150.00m).WithStatus(PaymentStatus.Confirmed))
            .WithPayment(p => p.WithCostType(CostType.Expense).WithGross(50.00m)));

        Assert.Equal(InGbp(0m), financials.Indemnity.AvailableToPay);
        Assert.Equal(InGbp(400.00m), financials.Expense.AvailableToPay);

        var (i, e, t) = (financials.Indemnity, financials.Expense, financials.Total);
        Assert.Equal(i.Reserve.Add(e.Reserve), t.Reserve);
        Assert.Equal(i.Paid.Add(e.Paid), t.Paid);
        Assert.Equal(i.Waiting.Add(e.Waiting), t.Waiting);
        Assert.Equal(i.Outstanding.Add(e.Outstanding), t.Outstanding);
        Assert.Equal(i.AvailableToPay.Add(e.AvailableToPay), t.AvailableToPay);
        Assert.Equal(i.Incurred.Add(e.Incurred), t.Incurred);
        Assert.Equal(i.Floor.Add(e.Floor), t.Floor);
    }

    [Fact]
    public void AC30_2_a_confirmed_payment_that_took_the_excess_leaves_none_remaining()
    {
        var financials = FinancialsOf(ApprovedClaim()
            .WithReserve(CostType.Indemnity, 3000.00m)
            .WithPayment(p => p.WithGross(1500.00m).WithExcessApplied(500.00m).WithStatus(PaymentStatus.Confirmed)));

        Assert.Equal(InGbp(500.00m), financials.PolicyExcess);
        Assert.Equal(InGbp(0m), financials.RemainingExcess);
    }

    [Fact]
    public void Expense_payments_never_reduce_the_remaining_excess()
    {
        var financials = FinancialsOf(ApprovedClaim()
            .WithReserve(CostType.Expense, 2000.00m)
            .WithPayment(p => p.WithCostType(CostType.Expense).WithGross(1250.00m).WithStatus(PaymentStatus.Confirmed)));

        Assert.Equal(InGbp(500.00m), financials.RemainingExcess);
    }

    [Fact]
    public void US34_worked_example()
    {
        // Approved claim, policy excess GBP 500.00, nothing paid, Indemnity reserve GBP 3,000.00 (AC-34.1…AC-34.4).
        var terms = new PolicyTermsBuilder().WithExcess(500.00m).Build();
        ClaimBuilder Claim() => new ClaimBuilder(terms)
            .WithStatus(ClaimStatus.Approved)
            .WithAssignee(ClaimBuilder.DefaultActorId)
            .WithReserve(CostType.Indemnity, 3000.00m);

        // AC-34.1: invoice A, gross 1,500.00 → excess 500.00, net 1,000.00.
        var remainingBeforeA = Claim().Build().Financials(terms).RemainingExcess;
        Assert.Equal(InGbp(500.00m), remainingBeforeA);
        var splitA = ExcessCalculator.Split(CostType.Indemnity, InGbp(1500.00m), remainingBeforeA);
        Assert.Equal(InGbp(500.00m), splitA.ExcessApplied);
        Assert.Equal(InGbp(1000.00m), splitA.Net);

        // AC-34.2: A Requested → remaining excess 0.00.
        var afterA = Claim()
            .WithPayment(p => p.WithGross(1500.00m).WithExcessApplied(splitA.ExcessApplied.Amount))
            .Build().Financials(terms);
        Assert.Equal(InGbp(0m), afterA.RemainingExcess);

        // AC-34.3: invoice B, gross 800.00 → excess 0.00, net 800.00.
        var splitB = ExcessCalculator.Split(CostType.Indemnity, InGbp(800.00m), afterA.RemainingExcess);
        Assert.Equal(InGbp(0m), splitB.ExcessApplied);
        Assert.Equal(InGbp(800.00m), splitB.Net);

        // AC-34.4: A and B both sent → Indemnity outstanding 1,200.00.
        var bothSent = Claim()
            .WithPayment(p => p.WithGross(1500.00m).WithExcessApplied(splitA.ExcessApplied.Amount).WithStatus(PaymentStatus.Confirmed))
            .WithPayment(p => p.WithGross(800.00m).WithExcessApplied(splitB.ExcessApplied.Amount).WithStatus(PaymentStatus.Confirmed))
            .Build().Financials(terms);
        Assert.Equal(InGbp(1800.00m), bothSent.Indemnity.Paid);
        Assert.Equal(InGbp(1200.00m), bothSent.Indemnity.Outstanding);
        Assert.Equal(InGbp(0m), bothSent.RemainingExcess);
    }

    [Theory]
    [InlineData(PaymentStatus.Requested, "0.00")]
    [InlineData(PaymentStatus.Confirmed, "0.00")]
    [InlineData(PaymentStatus.Failed, "500.00")]
    [InlineData(PaymentStatus.Cancelled, "500.00")]
    public void Remaining_excess_is_always_the_full_excess_or_zero(PaymentStatus status, string expected)
    {
        // SME-08: each Indemnity payment requested through ExcessCalculator takes the whole remaining excess or none of it.
        var terms = new PolicyTermsBuilder().WithExcess(500.00m).Build();
        var builder = new ClaimBuilder(terms).WithStatus(ClaimStatus.Approved).WithReserve(CostType.Indemnity, 5000.00m);
        var remaining = builder.Build().Financials(terms).RemainingExcess;

        foreach (var gross in new[] { 1500.00m, 800.00m, 600.00m })
        {
            var split = ExcessCalculator.Split(CostType.Indemnity, InGbp(gross), remaining);
            var paymentStatus = split.ExcessApplied.IsPositive() ? status : PaymentStatus.Requested;
            builder.WithPayment(p => p.WithGross(gross).WithExcessApplied(split.ExcessApplied.Amount).WithStatus(paymentStatus));
            remaining = builder.Build().Financials(terms).RemainingExcess;
            Assert.True(remaining == InGbp(500.00m) || remaining == InGbp(0m), $"Remaining excess {remaining.Amount} is neither full nor zero.");
        }

        Assert.Equal(InGbp(decimal.Parse(expected, CultureInfo.InvariantCulture)), remaining);
    }

    [Fact]
    public void Terms_in_another_currency_than_the_claim_throw()
    {
        var claim = new ClaimBuilder().Build();
        var audTerms = new PolicyTermsBuilder().WithMarket("AU", "AUD").Build();

        Assert.Throws<ArgumentException>(() => claim.Financials(audTerms));
    }

    [Fact]
    public void Null_terms_throw()
    {
        Assert.Throws<ArgumentNullException>(() => new ClaimBuilder().Build().Financials(null!));
    }

    // CostTypeBalance and ClaimFinancials as values (LLD-H54 P3).

    [Fact]
    public void CostTypeBalance_derives_the_four_figures_from_reserve_paid_and_waiting()
    {
        var balance = new CostTypeBalance(InGbp(3000.00m), InGbp(1800.00m), InGbp(500.00m));

        Assert.Equal(InGbp(1200.00m), balance.Outstanding);
        Assert.Equal(InGbp(700.00m), balance.AvailableToPay);
        Assert.Equal(InGbp(3000.00m), balance.Incurred);
        Assert.Equal(InGbp(2300.00m), balance.Floor);
    }

    [Fact]
    public void CostTypeBalance_has_value_equality()
    {
        Assert.Equal(
            new CostTypeBalance(InGbp(10m), InGbp(2m), InGbp(3m)),
            new CostTypeBalance(InGbp(10m), InGbp(2m), InGbp(3m)));
    }

    [Fact]
    public void CostTypeBalance_refuses_null_and_mixed_currencies()
    {
        Assert.Throws<ArgumentNullException>(() => new CostTypeBalance(null!, InGbp(0m), InGbp(0m)));
        Assert.Throws<InvalidOperationException>(() => new CostTypeBalance(InGbp(1m), new Money(0m, Aud), InGbp(0m)));
    }

    [Fact]
    public void ClaimFinancials_refuses_mixed_currencies()
    {
        var gbpZero = new CostTypeBalance(InGbp(0m), InGbp(0m), InGbp(0m));
        var audZero = new CostTypeBalance(new Money(0m, Aud), new Money(0m, Aud), new Money(0m, Aud));

        Assert.Throws<ArgumentException>(() => new ClaimFinancials(gbpZero, audZero, InGbp(0m), InGbp(0m), null));
        Assert.Throws<ArgumentException>(() => new ClaimFinancials(gbpZero, gbpZero, new Money(0m, Aud), InGbp(0m), null));
    }

    [Fact]
    public void ClaimFinancials_refuses_a_warning_that_is_not_the_positive_remaining_excess()
    {
        var zero = new CostTypeBalance(InGbp(0m), InGbp(0m), InGbp(0m));

        Assert.Throws<ArgumentException>(() => new ClaimFinancials(zero, zero, InGbp(500m), InGbp(500m), InGbp(400m)));
        Assert.Throws<ArgumentException>(() => new ClaimFinancials(zero, zero, InGbp(500m), InGbp(0m), InGbp(0m)));
        Assert.Equal(InGbp(500m), new ClaimFinancials(zero, zero, InGbp(500m), InGbp(500m), InGbp(500m)).ExcessNotYetDeducted);
    }

    [Fact]
    public void Derived_value_types_are_sealed_records_with_get_only_members()
    {
        foreach (var type in new[] { typeof(ClaimFinancials), typeof(CostTypeBalance) })
        {
            Assert.True(type.IsSealed);
            Assert.NotNull(type.GetMethod("<Clone>$"));
            Assert.All(type.GetProperties(), p => Assert.Null(p.SetMethod));
        }
    }
}
