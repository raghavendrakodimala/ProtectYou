namespace ProtectYou.Domain.Audit;

/// <summary>
/// The entity an audit event links to (LLD-2.3 r7.3), stored in <c>audit_events.linked_entity_type</c> and
/// <c>linked_entity_id</c>. Persistence shape (T1.01, LD-15).
/// </summary>
public sealed record LinkedEntity
{
    /// <summary>For EF Core materialization only (LD-15).</summary>
    private LinkedEntity()
    {
    }

    /// <summary>Creates a link to an entity (T2.14 audit, decided by lead-engineer, 2026-12-16).</summary>
    /// <param name="type">Kind of the linked entity.</param>
    /// <param name="id">Identifier of the linked entity.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> is not a defined <see cref="LinkedEntityType"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
    public LinkedEntity(LinkedEntityType type, Guid id)
    {
        if (!Enum.IsDefined(type))
        {
            throw new ArgumentOutOfRangeException(nameof(type), type, "Not a defined LinkedEntityType.");
        }

        if (id == Guid.Empty)
        {
            throw new ArgumentException("A linked entity needs an id.", nameof(id));
        }

        EntityType = type;
        EntityId = id;
    }

    /// <summary>Kind of the linked entity.</summary>
    public LinkedEntityType EntityType { get; private set; }

    /// <summary>Identifier of the linked entity.</summary>
    public Guid EntityId { get; private set; }
}
