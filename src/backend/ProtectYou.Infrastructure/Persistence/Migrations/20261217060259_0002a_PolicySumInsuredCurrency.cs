using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProtectYou.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261217060259_0002a_PolicySumInsuredCurrency : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "sum_insured_currency",
            schema: "policy",
            table: "policies",
            type: "char(3)",
            nullable: true);

        // M-3 F1 backfill: a policy with a sum insured takes the policy currency, so the check holds on existing rows.
        migrationBuilder.Sql("UPDATE policy.policies SET sum_insured_currency = currency WHERE sum_insured_amount IS NOT NULL;");

        migrationBuilder.AddCheckConstraint(
            name: "ck_policies_sum_insured",
            schema: "policy",
            table: "policies",
            sql: "(sum_insured_amount IS NULL) = (sum_insured_currency IS NULL) AND (sum_insured_currency IS NULL OR sum_insured_currency = currency)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_policies_sum_insured",
            schema: "policy",
            table: "policies");

        migrationBuilder.DropColumn(
            name: "sum_insured_currency",
            schema: "policy",
            table: "policies");
    }
}
