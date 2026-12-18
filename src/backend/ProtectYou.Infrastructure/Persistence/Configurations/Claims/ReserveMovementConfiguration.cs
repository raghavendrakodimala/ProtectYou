using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProtectYou.Domain.Claims;

namespace ProtectYou.Infrastructure.Persistence.Configurations.Claims;

/// <summary>
/// Table <c>claims.reserve_movements</c> (design.md "Tables", schema <c>claims</c>; append-only, DOM-10). The change
/// and the resulting total share the row's one <c>char(3)</c> <c>currency</c> column (design.md "Mapping rules" M-3).
/// The claim is the shadow foreign key <c>claim_id</c>, filled from <c>Claim.ReserveMovements</c>.
/// </summary>
internal sealed class ReserveMovementConfiguration : IEntityTypeConfiguration<ReserveMovement>
{
    private const string ClaimIdProperty = "ClaimId";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ReserveMovement> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("reserve_movements", "claims", table =>
        {
            table.HasCheckConstraint("ck_rm_cost_type", "cost_type IN ('Indemnity', 'Expense')");
            table.HasCheckConstraint("ck_rm_kind", "kind IN ('Initial', 'Adjustment', 'Release')");
            table.HasCheckConstraint("ck_rm_total", "resulting_total >= 0");
            table.HasCheckConstraint("ck_rm_release", "kind <> 'Release' OR delta_amount < 0");
            table.HasCheckConstraint("ck_rm_nonzero", "delta_amount <> 0 OR kind = 'Initial'");
        });

        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property<Guid>(ClaimIdProperty).IsRequired();
        builder.Property(m => m.CostType).IsRequired();
        builder.Property(m => m.Kind).IsRequired();
        builder.Property(m => m.Reason);
        builder.Property(m => m.ActorId).IsRequired();
        builder.Property(m => m.OccurredAt).IsRequired();
        builder.Property(m => m.AuditEventId).IsRequired();

        builder.ComplexProperty(m => m.Delta, money =>
        {
            money.Property(x => x.Amount).IsRequired().HasColumnName("delta_amount");
            money.Property(x => x.Currency).IsRequired().HasColumnName("currency");
        });

        builder.ComplexProperty(m => m.ResultingTotal, money =>
        {
            money.Property(x => x.Amount).IsRequired().HasColumnName("resulting_total");
            money.Property(x => x.Currency).IsRequired().HasColumnName("currency");
        });

        builder.HasOne<Claim>()
            .WithMany(c => c.ReserveMovements)
            .HasForeignKey(ClaimIdProperty)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Balances per cost type and flag g.
        builder.HasIndex(ClaimIdProperty, nameof(ReserveMovement.CostType), nameof(ReserveMovement.OccurredAt))
            .HasDatabaseName("ix_rm_claim_cost_time");
    }
}
