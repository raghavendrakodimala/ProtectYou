using ProtectYou.Domain.Identity;

namespace ProtectYou.Application.Identity;

/// <summary>
/// Port to the bearer-token issuer (LD-07, ADR-0002; design.md "T3.05 blocker ruling" 4). Implemented in Infrastructure
/// by <c>BearerTokenIssuer</c> on the built-in bearer-token protector; the token carries <c>sub</c>, <c>name</c> and
/// <c>role</c> and expires after <c>Auth:TokenLifetime</c>.
/// </summary>
public interface ITokenIssuer
{
    /// <summary>Issues a bearer token for a verified user.</summary>
    /// <param name="user">The user whose password was verified.</param>
    /// <returns>The token and its expiry.</returns>
    IssuedToken Issue(User user);
}

/// <summary>An issued bearer token (LD-07: no refresh token).</summary>
/// <param name="AccessToken">The opaque, protected token.</param>
/// <param name="ExpiresAt">The instant the token expires (UTC).</param>
public sealed record IssuedToken(string AccessToken, DateTimeOffset ExpiresAt);
