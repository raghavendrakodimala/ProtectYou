using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Identity;

namespace ProtectYou.Infrastructure.Persistence.Configurations.Claims;

/// <summary>
/// Table <c>claims.payments</c> (design.md "Tables", schema <c>claims</c>; LD-02, LD-08). Gross, excess applied and
/// net share the row's one <c>char(3)</c> <c>currency</c> column (design.md "Mapping rules" M-3). The claim is the
/// shadow foreign key <c>claim_id</c>, filled from <c>Claim.Payments</c>. The payee has no foreign key: it points at a
/// claimant, repairer or vendor by <c>payee_type</c> and <c>payee_id</c> (DOM-82).
/// </summary>
internal sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    private const string ClaimIdProperty = "ClaimId";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("payments", "claims", table =>
        {
            table.HasCheckConstraint("ck_pay_split", "gross_amount = excess_applied + net_amount");
            table.HasCheckConstraint("ck_pay_net", "net_amount > 0");
            table.HasCheckConstraint("ck_pay_excess", "excess_applied >= 0");
            table.HasCheckConstraint("ck_pay_expense", "cost_type <> 'Expense' OR excess_applied = 0");
            table.HasCheckConstraint(
                "ck_pay_payee",
                "(cost_type = 'Indemnity' AND payee_type IN ('Claimant', 'Repairer'))"
                + " OR (cost_type = 'Expense' AND payee_type = 'Vendor')");
            table.HasCheckConstraint("ck_pay_label", "expense_label IS NULL OR cost_type = 'Expense'");
            table.HasCheckConstraint("ck_pay_status", "status IN ('Requested', 'Confirmed', 'Failed', 'Cancelled', 'Authorised', 'Rejected')");
            table.HasCheckConstraint(
                "ck_pay_confirmed",
                "(status = 'Confirmed') = (reference IS NOT NULL AND confirmed_at IS NOT NULL)");
        });

        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property<Guid>(ClaimIdProperty).IsRequired();
        builder.Property(p => p.Number).IsRequired().HasColumnName("payment_number");
        builder.Property(p => p.CostType).IsRequired();
        builder.Property(p => p.PayeeType).IsRequired();
        builder.Property(p => p.PayeeId).IsRequired();
        builder.Property(p => p.ExpenseLabel);
        // M-13: the status is a concurrency token, so a state change issues UPDATE … WHERE id AND status = original; a
        // payment already moved by a parallel command matches no row (ConcurrencyConflict, never the trigger's P0001).
        builder.Property(p => p.Status).IsRequired().IsConcurrencyToken();
        builder.Property(p => p.RequestedAt).IsRequired();
        builder.Property(p => p.RequestedBy).IsRequired();
        builder.Property(p => p.ConfirmedAt);
        builder.Property(p => p.Reference);
        builder.Property(p => p.FailureReason);
        builder.Property(p => p.CancelReason);
        builder.Property(p => p.RetryOfPaymentId);
        // S2 (0004): decided once at request time (INV-43); the append-only guard lets neither column change.
        builder.Property(p => p.RequiresApproval).IsRequired().HasDefaultValue(false);
        builder.Property(p => p.ApprovalTrigger).HasColumnName("approval_trigger");

        builder.ComplexProperty(p => p.Gross, money =>
        {
            money.Property(x => x.Amount).IsRequired().HasColumnName("gross_amount");
            money.Property(x => x.Currency).IsRequired().HasColumnName("currency");
        });

        builder.ComplexProperty(p => p.ExcessApplied, money =>
        {
            money.Property(x => x.Amount).IsRequired().HasColumnName("excess_applied");
            money.Property(x => x.Currency).IsRequired().HasColumnName("currency");
        });

        builder.ComplexProperty(p => p.Net, money =>
        {
            money.Property(x => x.Amount).IsRequired().HasColumnName("net_amount");
            money.Property(x => x.Currency).IsRequired().HasColumnName("currency");
        });

        builder.HasOne<Claim>()
            .WithMany(c => c.Payments)
            .HasForeignKey(ClaimIdProperty)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(p => p.RequestedBy)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Payment>()
            .WithMany()
            .HasForeignKey(p => p.RetryOfPaymentId)
            .OnDelete(DeleteBehavior.Restrict);

        // Per-claim payment number (LD-02).
        builder.HasIndex(ClaimIdProperty, nameof(Payment.Number)).IsUnique().HasDatabaseName("ux_payments_number");

        builder.HasIndex(p => p.Reference)
            .IsUnique()
            .HasDatabaseName("ux_payments_reference")
            .HasFilter("reference IS NOT NULL");

        // One retry per failed payment (DOM-71).
        builder.HasIndex(p => p.RetryOfPaymentId)
            .IsUnique()
            .HasDatabaseName("ux_payments_retry_of")
            .HasFilter("retry_of_payment_id IS NOT NULL");

        // Flag i and the transfer page (HLD-9.15).
        builder.HasIndex(p => new { p.Status, p.RequestedAt }).HasDatabaseName("ix_payments_status_requested");

        builder.HasIndex(ClaimIdProperty).HasDatabaseName("ix_payments_claim");

        // S2 (0004): the Manager's queue (E42), oldest request first.
        builder.HasIndex(p => p.RequestedAt)
            .HasDatabaseName("ix_payments_awaiting_approval")
            .HasFilter("status = 'Requested' AND requires_approval");
    }
}
