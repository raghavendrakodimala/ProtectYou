using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Identity;

namespace ProtectYou.Infrastructure.Persistence.Configurations.Audit;

/// <summary>
/// Table <c>audit.audit_events</c> (design.md "Tables", schema <c>audit</c>; append-only, DOM-39, ADR-0004). The
/// <c>sequence</c> identity (LD-16) is a shadow property, read with <c>EF.Property&lt;long&gt;(e, "Sequence")</c>; the
/// summary is <c>jsonb</c> through <see cref="AuditSummaryJsonMapping"/> (M-12); <see cref="AuditEvent.Link"/> is an
/// optional complex property on <c>linked_entity_type</c> and <c>linked_entity_id</c>. The ledger rows' foreign keys to
/// this table are declared here, from the principal side (M-10), so EF inserts the event before its rows.
/// </summary>
internal sealed class AuditEventConfiguration : IEntityTypeConfiguration<AuditEvent>
{
    /// <summary>The shadow property of the <c>sequence</c> identity column (LD-16).</summary>
    internal const string SequenceProperty = "Sequence";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<AuditEvent> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("audit_events", "audit", table =>
        {
            table.HasCheckConstraint(
                "ck_audit_type",
                "event_type IN ('PickedUp', 'InformationRequested', 'InformationReceived', 'Approved', "
                + "'BackToAssessment', 'Closed', 'DuplicateRecorded', 'Reopened', 'TakenOver', 'FollowUpDateSet', "
                + "'ReserveSet', 'PaymentRequested', 'PaymentSent', 'PaymentFailed', 'PaymentCancelled', "
                + "'FileNoteAdded', 'RepairerMessageSent', 'RepairerReplyLogged', 'DocumentAttached', "
                + "'NotificationFailed', 'PaymentAuthorised', 'PaymentRejected', 'ClaimantEmailSent')");
            table.HasCheckConstraint("ck_audit_actor", "actor_id IS NOT NULL OR event_type = 'NotificationFailed'");
        });

        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property<long>(SequenceProperty).UseIdentityAlwaysColumn();
        builder.Property(e => e.ClaimId).IsRequired();
        builder.Property(e => e.Type).IsRequired().HasColumnName("event_type");
        builder.Property(e => e.ActorId);
        builder.Property(e => e.OccurredAt).IsRequired();
        builder.Property(e => e.ClaimVersion);
        builder.Property(e => e.Summary)
            .IsRequired()
            .HasColumnType("jsonb")
            .HasConversion(AuditSummaryJsonMapping.Converter, AuditSummaryJsonMapping.Comparer);
        builder.Property(e => e.Reason);
        builder.Property(e => e.RelatedEventId);

        builder.ComplexProperty(e => e.Link, link =>
        {
            link.Property(l => l.EntityType).IsRequired().HasColumnName("linked_entity_type");
            link.Property(l => l.EntityId).IsRequired().HasColumnName("linked_entity_id");
        });

        builder.HasOne<Claim>()
            .WithMany()
            .HasForeignKey(e => e.ClaimId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(e => e.ActorId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<AuditEvent>()
            .WithMany()
            .HasForeignKey(e => e.RelatedEventId)
            .OnDelete(DeleteBehavior.Restrict);

        // M-10: the ledger rows reference the event that records them (no navigation).
        builder.HasMany<ReserveMovement>()
            .WithOne()
            .HasForeignKey(m => m.AuditEventId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany<PaymentStateChange>()
            .WithOne()
            .HasForeignKey(s => s.AuditEventId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(SequenceProperty).IsUnique().HasDatabaseName("ux_audit_sequence");

        // History keyset (NFR-12c, LD-16).
        builder.HasIndex(nameof(AuditEvent.ClaimId), nameof(AuditEvent.OccurredAt), SequenceProperty)
            .IsDescending(false, true, true)
            .HasDatabaseName("ix_audit_claim_time");

        // Flag g handover, closed instant, S1.
        builder.HasIndex(e => new { e.ClaimId, e.Type, e.OccurredAt }).HasDatabaseName("ix_audit_claim_type_time");

        // One event per committed claim version (LD-03).
        builder.HasIndex(e => new { e.ClaimId, e.ClaimVersion })
            .IsUnique()
            .HasDatabaseName("ux_audit_claim_version")
            .HasFilter("claim_version IS NOT NULL");
    }
}
