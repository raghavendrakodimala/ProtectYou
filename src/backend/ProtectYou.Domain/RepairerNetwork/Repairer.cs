using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.RepairerNetwork;

/// <summary>Repairer (LLD-2.3); reference data, read-only to the application. Persistence shape (T1.01, LD-15).</summary>
public sealed class Repairer
{
    /// <summary>For EF Core materialization only (LD-15).</summary>
    private Repairer()
    {
    }

    /// <summary>
    /// Creates a repairer row (LLD-2.3 "Creating persisted reference and audit rows from code"; T3.04 B-1). A guard
    /// breach is a programming or seed error and throws.
    /// </summary>
    /// <param name="id">Identifier; not <see cref="Guid.Empty"/>.</param>
    /// <param name="name">Repairer name; not null, empty or white space.</param>
    /// <param name="type">Repairer type; a defined value.</param>
    /// <param name="market">Market the repairer serves; not null.</param>
    /// <returns>The new repairer.</returns>
    public static Repairer Create(Guid id, string name, RepairerType type, MarketCode market)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("The id must not be empty.", nameof(id));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (!Enum.IsDefined(type))
        {
            throw new ArgumentOutOfRangeException(nameof(type), type, "The value is not defined.");
        }

        ArgumentNullException.ThrowIfNull(market);

        return new Repairer { Id = id, Name = name, Type = type, Market = market };
    }

    /// <summary>Identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>Repairer name.</summary>
    public string Name { get; private set; } = null!;

    /// <summary>Repairer type.</summary>
    public RepairerType Type { get; private set; }

    /// <summary>Market the repairer serves.</summary>
    public MarketCode Market { get; private set; } = null!;
}
