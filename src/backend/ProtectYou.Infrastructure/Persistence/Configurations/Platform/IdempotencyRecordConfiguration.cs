using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProtectYou.Domain.Identity;

namespace ProtectYou.Infrastructure.Persistence.Configurations.Platform;

/// <summary>
/// Table <c>platform.idempotency_records</c> (design.md "Tables", schema <c>platform</c>; LD-05, SA-02, SA-Q1). The
/// actor is the only foreign key. The table has no body, personal or free-text column.
/// </summary>
internal sealed class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("idempotency_records", "platform");

        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.ActorId).IsRequired();
        builder.Property(r => r.IdempotencyKey).IsRequired();
        builder.Property(r => r.FingerprintHash).IsRequired();
        builder.Property(r => r.ResponseStatus).IsRequired();
        builder.Property(r => r.ClaimId);
        builder.Property(r => r.ClaimNumber);
        builder.Property(r => r.ResourceType);
        builder.Property(r => r.ResourceRef);
        builder.Property(r => r.CommittedVersion);
        builder.Property(r => r.CreatedAt).IsRequired();

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(r => r.ActorId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(r => new { r.ActorId, r.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("ux_idempotency_actor_key");

        // Cleanup at start-up and reseed only.
        builder.HasIndex(r => r.CreatedAt).HasDatabaseName("ix_idempotency_created");
    }
}
