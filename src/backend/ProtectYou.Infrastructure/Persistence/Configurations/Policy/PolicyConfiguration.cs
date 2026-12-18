using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using DomainPolicy = ProtectYou.Domain.Policy.Policy;
using Policyholder = ProtectYou.Domain.Policy.Policyholder;

namespace ProtectYou.Infrastructure.Persistence.Configurations.Policy;

/// <summary>
/// Table <c>policy.policies</c> (design.md "Tables", schema <c>policy</c>; reference, read-only; DOM-54). Money is
/// <c>numeric(18,4)</c> plus the policy's <c>char(3)</c> <c>currency</c> column, which the excess shares (HLD-6.7); the
/// optional sum insured has its own <c>sum_insured_currency</c>, null with its amount and otherwise equal to
/// <c>currency</c> (design.md M-3 F1, migration <c>0002a</c>). No check lists a market (SA-Q4).
/// </summary>
internal sealed class PolicyConfiguration : IEntityTypeConfiguration<DomainPolicy>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DomainPolicy> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("policies", "policy", table =>
        {
            table.HasCheckConstraint("ck_policies_line", "line IN ('Motor', 'Property')");
            table.HasCheckConstraint("ck_policies_dates", "inception_date <= expiry_date");
            table.HasCheckConstraint("ck_policies_excess", "excess_amount >= 0");
            table.HasCheckConstraint(
                "ck_policies_risk",
                "(line = 'Motor' AND risk_kind = 'Vehicle' AND vehicle_registration IS NOT NULL"
                + " AND vehicle_make IS NOT NULL AND vehicle_model IS NOT NULL)"
                + " OR (line = 'Property' AND risk_kind = 'Property' AND property_address IS NOT NULL)");
            table.HasCheckConstraint(
                "ck_policies_sum_insured",
                "(sum_insured_amount IS NULL) = (sum_insured_currency IS NULL)"
                + " AND (sum_insured_currency IS NULL OR sum_insured_currency = currency)");
        });

        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.PolicyNumber).IsRequired();
        builder.Property(p => p.Line).IsRequired();
        builder.Property(p => p.Market).IsRequired();
        builder.Property(p => p.Currency).IsRequired().HasColumnName("currency");
        builder.Property(p => p.InceptionDate).IsRequired();
        builder.Property(p => p.ExpiryDate).IsRequired();
        builder.Property(p => p.CancellationDate);

        builder.ComplexProperty(p => p.Excess, money =>
        {
            money.Property(m => m.Amount).IsRequired().HasColumnName("excess_amount");
            money.Property(m => m.Currency).IsRequired().HasColumnName("currency");
        });

        builder.ComplexProperty(p => p.SumInsured, money =>
        {
            money.Property(m => m.Amount).HasColumnName("sum_insured_amount");
            money.Property(m => m.Currency).HasColumnName("sum_insured_currency");
        });

        builder.ComplexProperty(p => p.RiskObject, risk =>
        {
            risk.Property(r => r.Kind).IsRequired().HasColumnName("risk_kind");
            risk.Property(r => r.Registration).HasColumnName("vehicle_registration");
            risk.Property(r => r.Make).HasColumnName("vehicle_make");
            risk.Property(r => r.Model).HasColumnName("vehicle_model");
            risk.Property(r => r.Address).HasColumnName("property_address");
        });

        builder.HasOne<Policyholder>()
            .WithMany()
            .HasForeignKey(p => p.PolicyholderId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(p => p.PolicyNumber).IsUnique().HasDatabaseName("ux_policies_number");
    }
}
