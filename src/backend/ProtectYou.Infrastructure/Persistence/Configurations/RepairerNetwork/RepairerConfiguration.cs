using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProtectYou.Domain.RepairerNetwork;

namespace ProtectYou.Infrastructure.Persistence.Configurations.RepairerNetwork;

/// <summary>Table <c>repairer_network.repairers</c> (design.md "Tables", schema <c>repairer_network</c>; reference).</summary>
internal sealed class RepairerConfiguration : IEntityTypeConfiguration<Repairer>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Repairer> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("repairers", "repairer_network", table =>
            table.HasCheckConstraint("ck_repairers_type", "repairer_type IN ('MotorRepairer', 'PropertyContractor')"));

        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Name).IsRequired();
        builder.Property(r => r.Type).IsRequired().HasColumnName("repairer_type");
        builder.Property(r => r.Market).IsRequired();

        // Recipient picker by market.
        builder.HasIndex(r => r.Market).HasDatabaseName("ix_repairers_market");
    }
}
