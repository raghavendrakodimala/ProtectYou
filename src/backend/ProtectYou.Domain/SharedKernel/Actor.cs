namespace ProtectYou.Domain.SharedKernel;

/// <summary>The signed-in staff member acting on a claim (LLD-2.1, HLD-6.1): who, the name shown, and the role.</summary>
public sealed record Actor
{
    /// <summary>Creates an actor.</summary>
    /// <param name="userId">The user's id.</param>
    /// <param name="displayName">The user's display name (data, not resource text).</param>
    /// <param name="role">The user's role.</param>
    public Actor(Guid userId, string displayName, Role role)
    {
        ArgumentNullException.ThrowIfNull(displayName);
        UserId = userId;
        DisplayName = displayName;
        Role = role;
    }

    /// <summary>The user's id.</summary>
    public Guid UserId { get; }

    /// <summary>The user's display name.</summary>
    public string DisplayName { get; }

    /// <summary>The user's role.</summary>
    public Role Role { get; }

    /// <summary>Whether the actor is an adjuster (the only role that acts on claims in the MVP, DOM-63).</summary>
    public bool IsAdjuster() => Role == Role.Adjuster;
}
