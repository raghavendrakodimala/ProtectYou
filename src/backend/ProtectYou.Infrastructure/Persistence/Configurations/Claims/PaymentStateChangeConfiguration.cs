using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProtectYou.Domain.Claims;

namespace ProtectYou.Infrastructure.Persistence.Configurations.Claims;

/// <summary>
/// Table <c>claims.payment_state_changes</c> (design.md "Tables", schema <c>claims</c>; append-only, LD-08). The
/// payment is the shadow foreign key <c>payment_id</c>, filled from <c>Payment.History</c>.
/// The S2 decision amounts (<c>threshold_in_force_amount</c>, <c>amount_at_decision</c>) share the row's one
/// <c>currency</c> column, null together (M-3, <c>ck_psc_decision_money</c>, migration <c>0004</c>).
/// </summary>
internal sealed class PaymentStateChangeConfiguration : IEntityTypeConfiguration<PaymentStateChange>
{
    private const string PaymentIdProperty = "PaymentId";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<PaymentStateChange> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("payment_state_changes", "claims", table =>
            table.HasCheckConstraint(
                "ck_psc_decision_money",
                "(currency IS NULL) = (threshold_in_force_amount IS NULL) AND (currency IS NULL) = (amount_at_decision IS NULL)"));

        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property<Guid>(PaymentIdProperty).IsRequired();
        builder.Property(s => s.From).HasColumnName("from_status");
        builder.Property(s => s.To).IsRequired().HasColumnName("to_status");
        builder.Property(s => s.ActorId).IsRequired();
        builder.Property(s => s.OccurredAt).IsRequired();
        builder.Property(s => s.Reason);
        builder.Property(s => s.Reference);
        builder.Property(s => s.AuditEventId).IsRequired();

        builder.ComplexProperty(s => s.ThresholdInForce, money =>
        {
            money.Property(m => m.Amount).HasColumnName("threshold_in_force_amount");
            money.Property(m => m.Currency).HasColumnName("currency");
        });

        builder.ComplexProperty(s => s.AmountAtDecision, money =>
        {
            money.Property(m => m.Amount).HasColumnName("amount_at_decision");
            money.Property(m => m.Currency).HasColumnName("currency");
        });

        builder.HasOne<Payment>()
            .WithMany(p => p.History)
            .HasForeignKey(PaymentIdProperty)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(PaymentIdProperty, nameof(PaymentStateChange.OccurredAt)).HasDatabaseName("ix_psc_payment_time");
    }
}
