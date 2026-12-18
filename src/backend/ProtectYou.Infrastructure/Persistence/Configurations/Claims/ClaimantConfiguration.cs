using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProtectYou.Domain.Claims;

namespace ProtectYou.Infrastructure.Persistence.Configurations.Claims;

/// <summary>
/// Table <c>claims.claimants</c> (design.md "Tables", schema <c>claims</c>). One claimant per claim: the one-to-one
/// <c>Claim</c> → <c>Claimant</c> uses the shadow foreign key <c>claim_id</c> (LLD-2.1 notes, r7.4), which
/// <c>ux_claimants_claim</c> makes unique; <c>Claimant.Id</c> stays the primary key.
/// </summary>
internal sealed class ClaimantConfiguration : IEntityTypeConfiguration<Claimant>
{
    /// <summary>The shadow foreign key to the claim.</summary>
    internal const string ClaimIdProperty = "ClaimId";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Claimant> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("claimants", "claims");

        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property<Guid>(ClaimIdProperty).IsRequired();
        builder.Property(c => c.Name).IsRequired();
        builder.Property(c => c.Phone).IsRequired();
        builder.Property(c => c.Email).IsRequired();
        builder.Property(c => c.Address).IsRequired();

        builder.HasOne<Claim>()
            .WithOne(c => c.Claimant)
            .HasForeignKey<Claimant>(ClaimIdProperty)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(ClaimIdProperty).IsUnique().HasDatabaseName("ux_claimants_claim");
    }
}
