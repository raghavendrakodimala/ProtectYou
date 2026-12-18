using ProtectYou.Domain.Identity;

namespace ProtectYou.Application.Identity;

/// <summary>
/// Verifies a submitted password against a staff user's stored hash (design.md Security "Authentication",
/// <c>IPasswordVerifier</c>; FR-04, DOM-66). Synchronous: hashing is CPU work, no I/O.
/// </summary>
public interface IPasswordVerifier
{
    /// <summary>
    /// Verifies <paramref name="password"/>. For an unknown user (<paramref name="user"/> null) the same hashing work
    /// runs against a fixed dummy hash and the result is always <see langword="false"/>, so timing does not reveal
    /// which part of a sign-in failed.
    /// </summary>
    /// <param name="user">The user found by name, or null when none was found.</param>
    /// <param name="password">The submitted password; not null.</param>
    /// <returns><see langword="true"/> only for a known user whose hash matches.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="password"/> is null.</exception>
    bool Verify(User? user, string password);
}
