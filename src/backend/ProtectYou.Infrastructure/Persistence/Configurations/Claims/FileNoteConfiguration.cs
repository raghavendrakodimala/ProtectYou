using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Identity;

namespace ProtectYou.Infrastructure.Persistence.Configurations.Claims;

/// <summary>Table <c>claims.file_notes</c> (design.md "Tables", schema <c>claims</c>; append-only, DOM-10).</summary>
internal sealed class FileNoteConfiguration : IEntityTypeConfiguration<FileNote>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<FileNote> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("file_notes", "claims", table =>
            table.HasCheckConstraint("ck_notes_len", "char_length(text) BETWEEN 1 AND 4000"));

        builder.HasKey(n => n.Id);
        builder.Property(n => n.Id).ValueGeneratedNever();
        builder.Property(n => n.ClaimId).IsRequired();
        builder.Property(n => n.Text).IsRequired();
        builder.Property(n => n.AuthorId).IsRequired();
        builder.Property(n => n.CreatedAt).IsRequired();

        builder.HasOne<Claim>()
            .WithMany()
            .HasForeignKey(n => n.ClaimId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(n => n.AuthorId)
            .OnDelete(DeleteBehavior.Restrict);

        // A claim's notes in time order.
        builder.HasIndex(n => new { n.ClaimId, n.CreatedAt }).HasDatabaseName("ix_notes_claim_time");
    }
}
