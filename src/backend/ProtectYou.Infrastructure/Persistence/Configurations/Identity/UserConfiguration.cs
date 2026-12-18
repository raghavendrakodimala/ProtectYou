using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProtectYou.Domain.Identity;

namespace ProtectYou.Infrastructure.Persistence.Configurations.Identity;

/// <summary>Table <c>identity.users</c> (design.md "Tables", schema <c>identity</c>; HLD-6.1).</summary>
internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<User> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("users", "identity", table =>
            table.HasCheckConstraint("ck_users_role", "role IN ('Adjuster', 'Manager')"));

        builder.HasKey(u => u.Id);
        builder.Property(u => u.Id).ValueGeneratedNever();
        builder.Property(u => u.Username).IsRequired();
        builder.Property(u => u.DisplayName).IsRequired();
        builder.Property(u => u.Role).IsRequired();
        builder.Property(u => u.PasswordHash).IsRequired();

        // ux_users_username is a unique index on the expression lower(username) (sign-in lookup). EF Core 11 and the
        // Npgsql provider cannot model an expression index, so it is not declared here: 0001_InitialSchema creates it
        // with migrationBuilder.Sql (design.md "Mapping rules" M-1).
    }
}
