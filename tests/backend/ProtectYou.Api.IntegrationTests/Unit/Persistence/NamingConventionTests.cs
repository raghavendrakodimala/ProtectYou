using ProtectYou.Infrastructure.Persistence;

namespace ProtectYou.Api.IntegrationTests.Unit.Persistence;

/// <summary>The snake_case conversion of the naming loop (design.md "Mapping rules" M-6, LD-15).</summary>
public sealed class NamingConventionTests
{
    [Theory]
    [InlineData("PolicyNumber", "policy_number")]
    [InlineData("PK_users", "pk_users")]
    [InlineData("ClaimID", "claim_id")]
    [InlineData("already_snake", "already_snake")]
    [InlineData("SumInsured_Amount", "sum_insured_amount")]
    public void ToSnakeCase_converts_names(string name, string expected) =>
        Assert.Equal(expected, NamingConvention.ToSnakeCase(name));
}
