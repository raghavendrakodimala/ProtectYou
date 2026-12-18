using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Tests.Claims;

/// <summary>
/// Unit tests for <see cref="PayeeRules.Check"/> (T2.08; INV-27; DOM-82, FR-56, AC-34.6; AUTH-SCOPE): Indemnity to the
/// claim's own claimant or a repairer of the claim's market; Expense to a vendor of the claim's market; anything else
/// <c>PAYEE_NOT_ALLOWED</c> naming the claim's market.
/// </summary>
public sealed class PayeeRulesTests
{
    private static readonly MarketCode Uk = new("UK");
    private static readonly MarketCode Au = new("AU");
    private static readonly Guid ClaimantId = Guid.Parse("0197a000-0000-7000-8000-0000000000c1");
    private static readonly Guid OtherClaimantId = Guid.Parse("0197a000-0000-7000-8000-0000000000c2");
    private static readonly Guid RepairerId = Guid.Parse("0197a000-0000-7000-8000-0000000000d1");
    private static readonly Guid VendorId = Guid.Parse("0197a000-0000-7000-8000-0000000000e1");

    [Fact]
    public void Indemnity_to_the_claims_own_claimant_is_allowed()
    {
        Assert.Null(PayeeRules.Check(CostType.Indemnity, new PayeeInfo(PayeeType.Claimant, ClaimantId, Uk, null), Uk, ClaimantId));
    }

    [Fact]
    public void Indemnity_to_a_repairer_of_the_claims_market_is_allowed()
    {
        Assert.Null(PayeeRules.Check(CostType.Indemnity, new PayeeInfo(PayeeType.Repairer, RepairerId, Uk, null), Uk, ClaimantId));
    }

    [Fact]
    public void Expense_to_a_vendor_of_the_claims_market_is_allowed()
    {
        Assert.Null(PayeeRules.Check(CostType.Expense, new PayeeInfo(PayeeType.Vendor, VendorId, Uk, "Surveyor"), Uk, ClaimantId));
    }

    public static TheoryData<CostType, PayeeType, Guid, string> RefusedPayees() => new()
    {
        // Indemnity: another claim's claimant (AUTH-SCOPE), a repairer of another market, any vendor (AC-34.6).
        { CostType.Indemnity, PayeeType.Claimant, OtherClaimantId, "UK" },
        { CostType.Indemnity, PayeeType.Repairer, RepairerId, "AU" },
        { CostType.Indemnity, PayeeType.Vendor, VendorId, "UK" },
        // Expense: only a vendor of the claim's market.
        { CostType.Expense, PayeeType.Claimant, ClaimantId, "UK" },
        { CostType.Expense, PayeeType.Repairer, RepairerId, "UK" },
        { CostType.Expense, PayeeType.Vendor, VendorId, "AU" },
    };

    [Theory]
    [MemberData(nameof(RefusedPayees))]
    public void Payee_of_the_wrong_kind_or_market_is_refused_naming_the_claims_market(CostType type, PayeeType payeeType, Guid payeeId, string payeeMarket)
    {
        var error = PayeeRules.Check(type, new PayeeInfo(payeeType, payeeId, new MarketCode(payeeMarket), null), Uk, ClaimantId);

        Assert.NotNull(error);
        Assert.Equal("PAYEE_NOT_ALLOWED", error.Code);
        var arg = Assert.Single(error.Args);
        Assert.Equal("market", arg.Name);
        Assert.Equal(MessageArgKind.Code, arg.Kind);
        Assert.Equal("UK", arg.Value);
    }

    [Fact]
    public void Claimant_is_matched_by_id_not_by_market()
    {
        // The claim's own claimant is allowed whatever market the loaded record carries; another claimant never is.
        Assert.Null(PayeeRules.Check(CostType.Indemnity, new PayeeInfo(PayeeType.Claimant, ClaimantId, Au, null), Uk, ClaimantId));
        Assert.NotNull(PayeeRules.Check(CostType.Indemnity, new PayeeInfo(PayeeType.Claimant, OtherClaimantId, Uk, null), Uk, ClaimantId));
    }

    [Fact]
    public void Market_comparison_is_by_value()
    {
        Assert.Null(PayeeRules.Check(CostType.Expense, new PayeeInfo(PayeeType.Vendor, VendorId, new MarketCode("UK"), null), new MarketCode("UK"), ClaimantId));
    }

    [Theory]
    [InlineData(CostType.Indemnity)]
    [InlineData(CostType.Expense)]
    public void Unknown_payee_is_refused_naming_the_claims_market(CostType type)
    {
        // P-3, INV-27: a payee id unknown in reference data arrives as a null PayeeInfo.
        var error = PayeeRules.Check(type, null, Uk, ClaimantId);

        Assert.NotNull(error);
        Assert.Equal("PAYEE_NOT_ALLOWED", error.Code);
        Assert.Null(error.Variant);
        var arg = Assert.Single(error.Args);
        Assert.Equal("market", arg.Name);
        Assert.Equal("UK", arg.Value);
    }

    [Fact]
    public void Unknown_cost_type_or_missing_market_are_programming_errors()
    {
        var payee = new PayeeInfo(PayeeType.Vendor, VendorId, Uk, null);

        Assert.Throws<ArgumentOutOfRangeException>(() => PayeeRules.Check((CostType)99, payee, Uk, ClaimantId));
        Assert.Throws<ArgumentNullException>(() => PayeeRules.Check(CostType.Expense, payee, null!, ClaimantId));
        Assert.Throws<ArgumentNullException>(() => PayeeRules.Check(CostType.Expense, null, null!, ClaimantId));
    }
}
