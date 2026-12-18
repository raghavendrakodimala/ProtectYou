namespace ProtectYou.Domain.Claims;

/// <summary>
/// The claimant of a claim (LLD-2.2); one per claim. Persistence shape (T1.02, LD-15).
/// </summary>
public sealed class Claimant
{
    /// <summary>For EF Core materialization only (LD-15).</summary>
    private Claimant()
    {
    }

    /// <summary>
    /// Creates the claimant of a new claim (LLD-2.2, INV-42; used only by the seeder, which creates the claims). A
    /// violation is a seed programming error, so it throws.
    /// </summary>
    /// <param name="id">Identifier (the seeder passes <c>Guid.CreateVersion7(now)</c>).</param>
    /// <param name="name">Claimant name.</param>
    /// <param name="phone">Claimant phone number.</param>
    /// <param name="email">Claimant email address.</param>
    /// <param name="address">Claimant postal address.</param>
    /// <exception cref="ArgumentException"><paramref name="id"/> is <see cref="Guid.Empty"/>, or a text is empty or
    /// white space.</exception>
    /// <exception cref="ArgumentNullException">A text is null.</exception>
    public Claimant(Guid id, string name, string phone, string email, string address)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("The claimant id must not be empty.", nameof(id));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(phone);
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        ArgumentException.ThrowIfNullOrWhiteSpace(address);

        Id = id;
        Name = name;
        Phone = phone;
        Email = email;
        Address = address;
    }

    /// <summary>Identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>Claimant name.</summary>
    public string Name { get; private set; } = null!;

    /// <summary>Claimant phone number.</summary>
    public string Phone { get; private set; } = null!;

    /// <summary>Claimant email address.</summary>
    public string Email { get; private set; } = null!;

    /// <summary>Claimant postal address.</summary>
    public string Address { get; private set; } = null!;
}
