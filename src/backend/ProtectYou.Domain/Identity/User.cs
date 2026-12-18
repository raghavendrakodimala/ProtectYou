using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Identity;

/// <summary>A staff user (LLD-2.3, HLD-6.1). Persistence shape (T1.01, LD-15).</summary>
public sealed class User
{
    /// <summary>For EF Core materialization only (LD-15).</summary>
    private User()
    {
    }

    /// <summary>
    /// Creates a staff user row (LLD-2.3 "Creating persisted reference and audit rows from code"; T3.04 B-1). Every
    /// other property is set first; then <paramref name="hashPassword"/> is called once with the new instance (as
    /// <c>PasswordHasher&lt;User&gt;.HashPassword(user, password)</c> expects) and its result stored. A guard breach is
    /// a programming or seed error and throws.
    /// </summary>
    /// <param name="id">Identifier; not <see cref="Guid.Empty"/>.</param>
    /// <param name="username">Sign-in name; not empty and without white space.</param>
    /// <param name="displayName">Name shown to other staff; not null, empty or white space.</param>
    /// <param name="role">Role; a defined value.</param>
    /// <param name="hashPassword">Returns the password hash for the new user; called once.</param>
    /// <returns>The new user.</returns>
    /// <exception cref="InvalidOperationException"><paramref name="hashPassword"/> returned a null, empty or white-space hash.</exception>
    public static User Create(Guid id, string username, string displayName, Role role, Func<User, string> hashPassword)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("The id must not be empty.", nameof(id));
        }

        ArgumentException.ThrowIfNullOrEmpty(username);
        if (username.Any(char.IsWhiteSpace))
        {
            throw new ArgumentException("A user name must not contain white space.", nameof(username));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        if (!Enum.IsDefined(role))
        {
            throw new ArgumentOutOfRangeException(nameof(role), role, "The value is not defined.");
        }

        ArgumentNullException.ThrowIfNull(hashPassword);

        var user = new User { Id = id, Username = username, DisplayName = displayName, Role = role };
        var hash = hashPassword(user);
        if (string.IsNullOrWhiteSpace(hash))
        {
            throw new InvalidOperationException("The password hash function returned no hash.");
        }

        user.PasswordHash = hash;
        return user;
    }

    /// <summary>Identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>Sign-in name (unique, case-insensitive).</summary>
    public string Username { get; private set; } = null!;

    /// <summary>Name shown to other staff.</summary>
    public string DisplayName { get; private set; } = null!;

    /// <summary>Role.</summary>
    public Role Role { get; private set; }

    /// <summary>Password hash.</summary>
    public string PasswordHash { get; private set; } = null!;
}
