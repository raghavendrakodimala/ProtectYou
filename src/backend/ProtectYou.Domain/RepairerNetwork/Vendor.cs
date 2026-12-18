using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.RepairerNetwork;

/// <summary>Vendor (LLD-2.3); reference data, read-only to the application. Persistence shape (T1.01, LD-15).</summary>
public sealed class Vendor
{
    /// <summary>For EF Core materialization only (LD-15).</summary>
    private Vendor()
    {
    }

    /// <summary>
    /// Creates a vendor row (LLD-2.3 "Creating persisted reference and audit rows from code"; T3.04 B-1). A guard
    /// breach is a programming or seed error and throws.
    /// </summary>
    /// <param name="id">Identifier; not <see cref="Guid.Empty"/>.</param>
    /// <param name="name">Vendor name; not null, empty or white space.</param>
    /// <param name="type">Vendor type; a defined value.</param>
    /// <param name="market">Market the vendor serves; not null.</param>
    /// <returns>The new vendor.</returns>
    public static Vendor Create(Guid id, string name, VendorType type, MarketCode market)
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

        return new Vendor { Id = id, Name = name, Type = type, Market = market };
    }

    /// <summary>Identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>Vendor name.</summary>
    public string Name { get; private set; } = null!;

    /// <summary>Vendor type.</summary>
    public VendorType Type { get; private set; }

    /// <summary>Market the vendor serves.</summary>
    public MarketCode Market { get; private set; } = null!;
}
