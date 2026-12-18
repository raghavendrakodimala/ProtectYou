using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.Documents;
using ProtectYou.Domain.RepairerNetwork;

namespace ProtectYou.Infrastructure.Persistence.Configurations.Communications;

/// <summary>
/// Tables <c>communications.messages</c> and <c>communications.message_attachments</c> (design.md "Tables", schema
/// <c>communications</c>; append-only, DOM-42). <c>sequence</c> is an always-generated identity. <c>recorded_by</c> has
/// no foreign key, because the ER model draws no relationship for it. <see cref="Message.Attachments"/> is owned
/// (design.md "Mapping rules" M-11): its rows are keyed by (<c>message_id</c>, <c>document_id</c>), and the ownership
/// foreign key is EF's <c>ON DELETE CASCADE</c>, the one accepted exception to RESTRICT.
/// </summary>
internal sealed class MessageConfiguration : IEntityTypeConfiguration<Message>
{
    private const string MessageIdProperty = "MessageId";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Message> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("messages", "communications", table =>
        {
            table.HasCheckConstraint("ck_msg_direction", "direction IN ('Outbound', 'Inbound')");
            table.HasCheckConstraint("ck_msg_len", "char_length(text) BETWEEN 1 AND 4000");

            // S3 (migration 0005): a repairer message names its repairer, a claimant email names none.
            table.HasCheckConstraint(
                "ck_msg_recipient",
                "(recipient_type = 'Repairer' AND repairer_id IS NOT NULL) OR (recipient_type = 'Claimant' AND repairer_id IS NULL)");
        });

        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.Sequence).UseIdentityAlwaysColumn();
        builder.Property(m => m.ClaimId).IsRequired();
        builder.Property(m => m.RecipientType).IsRequired().HasDefaultValue(RecipientType.Repairer).HasSentinel(RecipientType.Repairer);
        builder.Property(m => m.RepairerId);
        builder.Property(m => m.Subject);
        builder.Property(m => m.Direction).IsRequired();
        builder.Property(m => m.Text).IsRequired();
        builder.Property(m => m.RecordedBy).IsRequired();
        builder.Property(m => m.OccurredAt).IsRequired();

        builder.HasOne<Claim>()
            .WithMany()
            .HasForeignKey(m => m.ClaimId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Repairer>()
            .WithMany()
            .HasForeignKey(m => m.RepairerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.OwnsMany(m => m.Attachments, attachment =>
        {
            attachment.ToTable("message_attachments", "communications");
            attachment.WithOwner().HasForeignKey(MessageIdProperty);
            attachment.Property(a => a.DocumentId).IsRequired();
            attachment.HasKey(MessageIdProperty, nameof(MessageAttachment.DocumentId));
            attachment.HasOne<DocumentRecord>()
                .WithMany()
                .HasForeignKey(a => a.DocumentId)
                .OnDelete(DeleteBehavior.Restrict);
            attachment.HasIndex(a => a.DocumentId).HasDatabaseName("ix_ma_document");
        });

        builder.Navigation(m => m.Attachments).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(m => m.Sequence).IsUnique().HasDatabaseName("ux_messages_sequence");

        // Threads and the reply-owed flag.
        builder.HasIndex(m => new { m.ClaimId, m.RepairerId, m.OccurredAt, m.Sequence })
            .IsDescending(false, false, true, true)
            .HasDatabaseName("ix_messages_thread");
    }
}
