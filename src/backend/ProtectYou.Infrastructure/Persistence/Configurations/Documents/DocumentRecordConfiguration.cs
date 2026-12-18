using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Documents;

namespace ProtectYou.Infrastructure.Persistence.Configurations.Documents;

/// <summary>
/// Table <c>documents.documents</c> (design.md "Tables", schema <c>documents</c>; append-only, DOM-26, SEC-08). The
/// claim is the only foreign key: <c>uploaded_by</c> has none, because the ER model draws no relationship for it.
/// </summary>
internal sealed class DocumentRecordConfiguration : IEntityTypeConfiguration<DocumentRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DocumentRecord> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("documents", "documents", table =>
        {
            table.HasCheckConstraint("ck_doc_size", "size_bytes BETWEEN 1 AND 10485760");
            table.HasCheckConstraint("ck_doc_name_len", "char_length(original_file_name) BETWEEN 1 AND 255");
            table.HasCheckConstraint(
                "ck_doc_content_type",
                "content_type IN ('application/pdf', 'image/jpeg', 'image/png')");
        });

        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.Property(d => d.ClaimId).IsRequired();
        builder.Property(d => d.Type).IsRequired().HasColumnName("document_type");
        builder.Property(d => d.OriginalFileName).IsRequired();
        builder.Property(d => d.SizeBytes).IsRequired();
        builder.Property(d => d.ContentType).IsRequired();
        builder.Property(d => d.StorageKey).IsRequired();
        builder.Property(d => d.UploadedBy).IsRequired();
        builder.Property(d => d.UploadedAt).IsRequired();

        builder.HasOne<Claim>()
            .WithMany()
            .HasForeignKey(d => d.ClaimId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(d => d.StorageKey).IsUnique().HasDatabaseName("ux_documents_storage_key");

        // A claim's documents in time order.
        builder.HasIndex(d => new { d.ClaimId, d.UploadedAt }).HasDatabaseName("ix_documents_claim_time");
    }
}
