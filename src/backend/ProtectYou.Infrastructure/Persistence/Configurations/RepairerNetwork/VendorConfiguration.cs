using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProtectYou.Domain.RepairerNetwork;

namespace ProtectYou.Infrastructure.Persistence.Configurations.RepairerNetwork;

/// <summary>Table <c>repairer_network.vendors</c> (design.md "Tables", schema <c>repairer_network</c>; reference).</summary>
internal sealed class VendorConfiguration : IEntityTypeConfiguration<Vendor>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Vendor> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("vendors", "repairer_network", table =>
            table.HasCheckConstraint("ck_vendors_type", "vendor_type IN ('Surveyor', 'Assessor', 'Legal')"));

        builder.HasKey(v => v.Id);
        builder.Property(v => v.Id).ValueGeneratedNever();
        builder.Property(v => v.Name).IsRequired();
        builder.Property(v => v.Type).IsRequired().HasColumnName("vendor_type");
        builder.Property(v => v.Market).IsRequired();

        builder.HasIndex(v => v.Market).HasDatabaseName("ix_vendors_market");
    }
}
