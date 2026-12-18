using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using ProtectYou.Application.Identity;
using ProtectYou.Domain.Identity;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Infrastructure.Identity;

/// <summary>
/// <see cref="IPasswordVerifier"/> on the platform's <see cref="PasswordHasher{TUser}"/> with default options
/// (design.md Security "Authentication", <c>IPasswordVerifier</c>; FR-04, DOM-66). Registered as a singleton.
/// </summary>
/// <remarks>
/// The constructor builds, once, a non-persisted dummy user through <see cref="User.Create"/> whose hash is of 32 random
/// bytes (hex), so nobody knows a password that matches it. An unknown user is verified against that hash and always
/// fails, which costs the same hashing work as a known user. <see cref="PasswordVerificationResult.SuccessRehashNeeded"/>
/// counts as success; no rehash is written. Nothing is logged here (sign-in logs the outcome).
/// </remarks>
public sealed class PlatformPasswordVerifier : IPasswordVerifier
{
    /// <summary>The fixed id of the non-persisted dummy user.</summary>
    private static readonly Guid DummyUserId = new("6b0e6f1c-3d0a-4c55-9f3e-0d2a7c4e8b11");

    private readonly PasswordHasher<User> hasher = new();
    private readonly User dummy;

    /// <summary>Builds the dummy user and its hash.</summary>
    public PlatformPasswordVerifier()
    {
        var unguessable = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        dummy = User.Create(DummyUserId, "unknown", "Unknown", Role.Adjuster, u => hasher.HashPassword(u, unguessable));
    }

    /// <inheritdoc />
    public bool Verify(User? user, string password)
    {
        ArgumentNullException.ThrowIfNull(password);

        if (user is null)
        {
            _ = hasher.VerifyHashedPassword(dummy, dummy.PasswordHash, password);
            return false;
        }

        return hasher.VerifyHashedPassword(user, user.PasswordHash, password) is not PasswordVerificationResult.Failed;
    }
}
