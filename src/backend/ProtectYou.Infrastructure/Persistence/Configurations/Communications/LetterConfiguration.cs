using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Communications;

namespace ProtectYou.Infrastructure.Persistence.Configurations.Communications;

/// <summary>
/// Table <c>communications.letters</c> (design.md "Tables", schema <c>communications</c>; append-only, DOM-75, FR-92).
/// Channel and status are stored as codes, never display text (H52, LD-28). The recipient has no foreign key: it is a
/// claimant or a repairer by <c>recipient_type</c> and <c>recipient_id</c>.
/// </summary>
internal sealed class LetterConfiguration : IEntityTypeConfiguration<Letter>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Letter> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("letters", "communications", table =>
        {
            table.HasCheckConstraint("ck_letters_channel", "channel = 'EmailSimulated'");
            table.HasCheckConstraint("ck_letters_status", "status = 'SentSimulated'");
        });

        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.Property(l => l.ClaimId).IsRequired();
        builder.Property(l => l.TriggerAuditEventId).IsRequired();
        builder.Property(l => l.RecipientType).IsRequired();
        builder.Property(l => l.RecipientId).IsRequired();
        builder.Property(l => l.RecipientName).IsRequired();
        builder.Property(l => l.Channel).IsRequired();
        builder.Property(l => l.TemplateKey).IsRequired();
        builder.Property(l => l.Subject).IsRequired();
        builder.Property(l => l.Body).IsRequired();
        builder.Property(l => l.CreatedAt).IsRequired();
        builder.Property(l => l.Status).IsRequired();

        builder.HasOne<Claim>()
            .WithMany()
            .HasForeignKey(l => l.ClaimId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<AuditEvent>()
            .WithMany()
            .HasForeignKey(l => l.TriggerAuditEventId)
            .OnDelete(DeleteBehavior.Restrict);

        // One letter per trigger event and recipient (FR-92).
        builder.HasIndex(l => new { l.TriggerAuditEventId, l.RecipientType, l.RecipientId })
            .IsUnique()
            .HasDatabaseName("ux_letters_event_recipient");

        // A claim's letters in time order.
        builder.HasIndex(l => new { l.ClaimId, l.CreatedAt }).HasDatabaseName("ix_letters_claim_time");
    }
}
