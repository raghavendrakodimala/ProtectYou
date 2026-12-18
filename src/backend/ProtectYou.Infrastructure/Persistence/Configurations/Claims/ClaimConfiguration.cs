using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Identity;
using DomainPolicy = ProtectYou.Domain.Policy.Policy;

namespace ProtectYou.Infrastructure.Persistence.Configurations.Claims;

/// <summary>
/// Table <c>claims.claims</c> (design.md "Tables", schema <c>claims</c>; LD-01, LD-15, HLD-9.15). The claim number is
/// stored normalized in <c>claim_number</c>; the loss event and the closure are complex properties on the claim row;
/// <c>version</c> is the optimistic concurrency token. No derived value is stored (HLD-9.8). Every foreign key is
/// <c>ON DELETE RESTRICT</c>.
/// </summary>
internal sealed class ClaimConfiguration : IEntityTypeConfiguration<Claim>
{
    private const string OwnerKeyProperty = "ClaimId";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Claim> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("claims", "claims", table =>
        {
            table.HasCheckConstraint("ck_claims_number", "claim_number ~ '^[A-Z]{2}-(MOT|PRP)-[0-9]{6}$'");
            table.HasCheckConstraint(
                "ck_claims_status",
                "status IN ('Lodged', 'InAssessment', 'AwaitingInformation', 'Approved', 'Closed')");
            table.HasCheckConstraint("ck_claims_assignee", "status = 'Lodged' OR assignee_id IS NOT NULL");
            table.HasCheckConstraint("ck_claims_closure", "(status = 'Closed') = (closure_outcome IS NOT NULL)");
            table.HasCheckConstraint(
                "ck_claims_outcome",
                "closure_outcome IN ('Settled', 'Declined', 'Withdrawn', 'Duplicate')");
            table.HasCheckConstraint(
                "ck_claims_follow_up",
                "status NOT IN ('Lodged', 'Closed') OR follow_up_date IS NULL");
            table.HasCheckConstraint("ck_claims_loss_date", "date_of_loss <= (reported_at AT TIME ZONE 'UTC')::date");
            table.HasCheckConstraint("ck_claims_reopen", "reopen_count >= 0");
            table.HasCheckConstraint(
                "ck_claims_declined",
                "closure_outcome <> 'Declined' OR (decline_reason IS NOT NULL AND customer_explanation IS NOT NULL)");
            table.HasCheckConstraint(
                "ck_claims_duplicate",
                "closure_outcome <> 'Duplicate' OR duplicate_of_claim_id IS NOT NULL");
        });

        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Number)
            .IsRequired()
            .HasColumnName("claim_number")
            .HasConversion(number => number.Value, value => ClaimNumber.Normalize(value));
        builder.Property(c => c.PolicyId).IsRequired();
        builder.Property(c => c.Market).IsRequired();
        builder.Property(c => c.Line).IsRequired();
        builder.Property(c => c.Currency).IsRequired();
        builder.Property(c => c.Status).IsRequired();
        builder.Property(c => c.AssigneeId);
        builder.Property(c => c.FollowUpDate);
        builder.Property(c => c.ReopenCount).IsRequired().HasDefaultValue(0);
        builder.Property(c => c.ReportedAt).IsRequired();
        builder.Property(c => c.Version).IsRequired().IsConcurrencyToken();

        builder.ComplexProperty(c => c.Loss, loss =>
        {
            loss.Property(l => l.Description).IsRequired().HasColumnName("loss_description");
            loss.Property(l => l.DateOfLoss).IsRequired().HasColumnName("date_of_loss");
            loss.Property(l => l.Location).IsRequired().HasColumnName("loss_location");
        });

        // The closure is an owned type in the claim row (table splitting), not a complex property: EF Core cannot put
        // a foreign key on a complex-type column, and duplicate_of_claim_id references claims.claims.
        builder.OwnsOne(c => c.Closure, closure =>
        {
            // The owner's key is the claim row's own id (no extra column).
            closure.WithOwner().HasForeignKey(OwnerKeyProperty);
            closure.Property<Guid>(OwnerKeyProperty).HasColumnName("id");

            closure.Property(d => d.Outcome).IsRequired().HasColumnName("closure_outcome");
            closure.Property(d => d.DeclineReason).HasColumnName("decline_reason");
            closure.Property(d => d.CustomerExplanation).HasColumnName("customer_explanation");
            closure.Property(d => d.ReasonText).HasColumnName("closure_text");
            closure.Property(d => d.DuplicateOfClaimId).HasColumnName("duplicate_of_claim_id");

            closure.HasOne<Claim>()
                .WithMany()
                .HasForeignKey(d => d.DuplicateOfClaimId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.HasOne<DomainPolicy>()
            .WithMany()
            .HasForeignKey(c => c.PolicyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(c => c.AssigneeId)
            .OnDelete(DeleteBehavior.Restrict);

        // Exact search by number (NFR-12b, LD-01).
        builder.HasIndex(c => c.Number).IsUnique().HasDatabaseName("ux_claims_number");

        // My open claims (HLD-9.15).
        builder.HasIndex(c => new { c.AssigneeId, c.Status }).HasDatabaseName("ix_claims_assignee_status");

        // Unassigned, pick-up overdue, closed list.
        builder.HasIndex(c => new { c.Status, c.ReportedAt }).HasDatabaseName("ix_claims_status_reported");

        // Overdue flag and sort, open claims only.
        builder.HasIndex(c => c.FollowUpDate).HasDatabaseName("ix_claims_follow_up").HasFilter("status <> 'Closed'");

        // Duplicate check.
        builder.HasIndex(c => c.PolicyId).HasDatabaseName("ix_claims_policy");
    }
}
