namespace ProtectYou.Domain.Policy;

/// <summary>Policyholder (LLD-2.3); reference data, read-only to the application. Persistence shape (T1.01, LD-15).</summary>
public sealed class Policyholder
{
    /// <summary>For EF Core materialization only (LD-15).</summary>
    private Policyholder()
    {
    }

    /// <summary>
    /// Creates a policyholder row (LLD-2.3 "Creating persisted reference and audit rows from code"; T3.04 B-1). A guard
    /// breach is a programming or seed error and throws.
    /// </summary>
    /// <param name="id">Identifier; not <see cref="Guid.Empty"/>.</param>
    /// <param name="name">Policyholder name; not null, empty or white space.</param>
    /// <returns>The new policyholder.</returns>
    public static Policyholder Create(Guid id, string name)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("The id must not be empty.", nameof(id));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        return new Policyholder { Id = id, Name = name };
    }

    /// <summary>Identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>Policyholder name.</summary>
    public string Name { get; private set; } = null!;
}
