using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProtectYou.Domain.Policy;

namespace ProtectYou.Infrastructure.Persistence.Configurations.Policy;

/// <summary>Table <c>policy.policyholders</c> (design.md "Tables", schema <c>policy</c>; reference, read-only).</summary>
internal sealed class PolicyholderConfiguration : IEntityTypeConfiguration<Policyholder>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Policyholder> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("policyholders", "policy");

        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.Name).IsRequired();
    }
}
