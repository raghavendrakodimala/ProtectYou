using System.Globalization;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Tests.Claims;

/// <summary>
/// Unit tests for <see cref="ExcessCalculator.Split"/> and the <see cref="ExcessSplit"/> guarantees (T2.06; LLD-2.2
/// "Derivations" and r7.5 note; DOM-87, DOM-88; US-34, US-35, US-36).
/// </summary>
public sealed class ExcessCalculatorTests
{
    private static readonly Currency Gbp = new("GBP");
    private static readonly Currency Aud = new("AUD");

    private static Money InGbp(decimal amount) => new(amount, Gbp);

    [Fact]
    public void US34_invoice_A_takes_the_full_excess()
    {
        // AC-34.1: gross 1,500.00 with remaining excess 500.00 → excess 500.00, net 1,000.00.
        var split = ExcessCalculator.Split(CostType.Indemnity, InGbp(1500.00m), InGbp(500.00m));

        Assert.Equal(InGbp(500.00m), split.ExcessApplied);
        Assert.Equal(InGbp(1000.00m), split.Net);
    }

    [Fact]
    public void US34_invoice_B_takes_no_excess_once_it_is_used()
    {
        // AC-34.3: gross 800.00 with remaining excess 0.00 → excess 0.00, net 800.00.
        var split = ExcessCalculator.Split(CostType.Indemnity, InGbp(800.00m), InGbp(0.00m));

        Assert.Equal(InGbp(0.00m), split.ExcessApplied);
        Assert.Equal(InGbp(800.00m), split.Net);
    }

    [Fact]
    public void Indemnity_gross_just_above_the_excess_leaves_the_smallest_net()
    {
        // AC-36.2: gross 500.01, remaining 500.00 → excess 500.00, net 0.01.
        var split = ExcessCalculator.Split(CostType.Indemnity, InGbp(500.01m), InGbp(500.00m));

        Assert.Equal(InGbp(500.00m), split.ExcessApplied);
        Assert.Equal(InGbp(0.01m), split.Net);
    }

    [Fact]
    public void Indemnity_gross_within_the_excess_is_absorbed_in_full()
    {
        // The refusal of AC-36.1 is EvaluatePayment's (T2.08); the split itself takes min(remaining, gross).
        var split = ExcessCalculator.Split(CostType.Indemnity, InGbp(300.00m), InGbp(500.00m));

        Assert.Equal(InGbp(300.00m), split.ExcessApplied);
        Assert.Equal(InGbp(0.00m), split.Net);
    }

    [Fact]
    public void Expense_takes_no_excess_whatever_remains()
    {
        // AC-35.1: Expense gross AUD 1,250.00 with remaining excess AUD 600.00 → excess 0.00, net 1,250.00.
        var split = ExcessCalculator.Split(CostType.Expense, new Money(1250.00m, Aud), new Money(600.00m, Aud));

        Assert.Equal(new Money(0m, Aud), split.ExcessApplied);
        Assert.Equal(new Money(1250.00m, Aud), split.Net);
    }

    [Theory]
    [InlineData(CostType.Indemnity, "1500.00", "500.00")]
    [InlineData(CostType.Indemnity, "800.00", "0.00")]
    [InlineData(CostType.Indemnity, "500.00", "500.00")]
    [InlineData(CostType.Indemnity, "500.01", "500.00")]
    [InlineData(CostType.Indemnity, "0.01", "500.00")]
    [InlineData(CostType.Indemnity, "0.00", "0.00")]
    [InlineData(CostType.Expense, "1250.00", "600.00")]
    [InlineData(CostType.Expense, "0.01", "0.00")]
    public void Split_guarantees_same_currency_non_negative_parts_that_sum_to_gross(CostType type, string gross, string remaining)
    {
        var grossMoney = InGbp(decimal.Parse(gross, CultureInfo.InvariantCulture));
        var split = ExcessCalculator.Split(type, grossMoney, InGbp(decimal.Parse(remaining, CultureInfo.InvariantCulture)));

        Assert.Equal(Gbp, split.ExcessApplied.Currency);
        Assert.Equal(Gbp, split.Net.Currency);
        Assert.False(split.ExcessApplied.IsNegative());
        Assert.False(split.Net.IsNegative());
        Assert.Equal(grossMoney, split.ExcessApplied.Add(split.Net));
        if (type == CostType.Expense)
        {
            Assert.Equal(Money.Zero(Gbp), split.ExcessApplied);
        }
    }

    [Theory]
    [InlineData(CostType.Indemnity)]
    [InlineData(CostType.Expense)]
    public void A_remaining_excess_in_another_currency_throws(CostType type)
    {
        Assert.Throws<InvalidOperationException>(
            () => ExcessCalculator.Split(type, InGbp(100.00m), new Money(50.00m, Aud)));
    }

    [Fact]
    public void A_negative_gross_or_remaining_excess_is_a_programming_error()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ExcessCalculator.Split(CostType.Indemnity, InGbp(-1.00m), InGbp(0m)));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ExcessCalculator.Split(CostType.Indemnity, InGbp(1.00m), InGbp(-1.00m)));
    }

    [Fact]
    public void Null_amounts_throw()
    {
        Assert.Throws<ArgumentNullException>(() => ExcessCalculator.Split(CostType.Indemnity, null!, InGbp(0m)));
        Assert.Throws<ArgumentNullException>(() => ExcessCalculator.Split(CostType.Indemnity, InGbp(0m), null!));
    }

    [Fact]
    public void ExcessSplit_has_no_public_constructor_and_get_only_members()
    {
        // LLD-2.2 r7.5: only ExcessCalculator.Split builds one; a with-expression cannot bypass it (LLD-H54 P3).
        var type = typeof(ExcessSplit);

        Assert.True(type.IsSealed);
        Assert.Empty(type.GetConstructors());
        Assert.All(
            type.GetProperties(),
            p => Assert.Null(p.SetMethod));
    }
}
