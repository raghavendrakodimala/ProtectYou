using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace ProtectYou.Infrastructure.Persistence;

/// <summary>
/// The snake_case naming loop run at the end of <c>OnModelCreating</c> (LD-15: no naming package). Every table, column
/// (complex-type columns included), key, foreign key and index name of the model is rewritten in snake_case. Names a
/// configuration sets explicitly are already snake_case and stay unchanged, because the conversion is idempotent.
/// </summary>
internal static class NamingConvention
{
    /// <summary>Rewrites every database name in the model in snake_case.</summary>
    /// <param name="modelBuilder">The model being built.</param>
    public static void Apply(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        var entityTypes = modelBuilder.Model.GetEntityTypes().Where(static e => e.GetTableName() is not null).ToList();

        // Tables and columns first: default key, foreign-key and index names are derived from them.
        foreach (var entityType in entityTypes)
        {
            entityType.SetTableName(ToSnakeCase(entityType.GetTableName()!));

            foreach (var property in entityType.GetProperties())
            {
                RenameColumn(property);
            }

            foreach (var complexProperty in entityType.GetComplexProperties())
            {
                RenameComplexColumns(complexProperty.ComplexType);
            }
        }

        foreach (var entityType in entityTypes)
        {
            foreach (var key in entityType.GetKeys())
            {
                key.SetName(ToSnakeCase(key.GetName()!));
            }

            foreach (var foreignKey in entityType.GetForeignKeys())
            {
                foreignKey.SetConstraintName(ToSnakeCase(foreignKey.GetConstraintName()!));
            }

            foreach (var index in entityType.GetIndexes())
            {
                index.SetDatabaseName(ToSnakeCase(index.GetDatabaseName()!));
            }
        }
    }

    /// <summary>
    /// Converts a C# or EF default name to snake_case: an underscore before an upper-case letter that follows a
    /// lower-case letter or digit, or that starts a word after an acronym; everything lower case. Existing
    /// underscores are kept, so a snake_case name is returned unchanged.
    /// </summary>
    /// <param name="name">The name, for example <c>PolicyNumber</c> or <c>PK_users</c>.</param>
    /// <returns>The snake_case name, for example <c>policy_number</c> or <c>pk_users</c>.</returns>
    public static string ToSnakeCase(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        var builder = new StringBuilder(name.Length + 8);
        for (var i = 0; i < name.Length; i++)
        {
            var current = name[i];
            if (char.IsUpper(current) && i > 0 && name[i - 1] != '_')
            {
                var previous = name[i - 1];
                var startsWordAfterAcronym = char.IsUpper(previous) && i + 1 < name.Length && char.IsLower(name[i + 1]);
                if (char.IsLower(previous) || char.IsDigit(previous) || startsWordAfterAcronym)
                {
                    builder.Append('_');
                }
            }

            builder.Append(char.ToLowerInvariant(current));
        }

        return builder.ToString();
    }

    private static void RenameComplexColumns(IMutableComplexType complexType)
    {
        foreach (var property in complexType.GetProperties())
        {
            RenameColumn(property);
        }

        foreach (var nested in complexType.GetComplexProperties())
        {
            RenameComplexColumns(nested.ComplexType);
        }
    }

    private static void RenameColumn(IMutableProperty property) =>
        property.SetColumnName(ToSnakeCase(property.GetColumnName()));
}
