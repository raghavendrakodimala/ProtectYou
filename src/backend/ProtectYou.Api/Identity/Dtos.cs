using ProtectYou.Application.Identity;

namespace ProtectYou.Api.Identity;

/// <summary>The E01 request body (API contracts "Identity (E01, E02)").</summary>
/// <param name="Username">The sign-in name (case-insensitive).</param>
/// <param name="Password">The password.</param>
public sealed record SignInRequest(string Username, string Password);

/// <summary>The E01 response: our own record, not the framework's <c>AccessTokenResponse</c> (LD-07).</summary>
/// <param name="AccessToken">The bearer token.</param>
/// <param name="ExpiresAt">The instant the token expires (UTC).</param>
/// <param name="User">The signed-in user.</param>
public sealed record SignInResponse(string AccessToken, DateTimeOffset ExpiresAt, UserDto User)
{
    /// <summary>Maps the sign-in result field for field.</summary>
    /// <param name="result">The successful sign-in.</param>
    /// <returns>The wire record.</returns>
    public static SignInResponse From(SignInResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return new SignInResponse(result.Token.AccessToken, result.Token.ExpiresAt, UserDto.From(result.User));
    }
}

/// <summary>The signed-in user on the wire (E01, E02).</summary>
/// <param name="Id">The user id.</param>
/// <param name="Username">The stored sign-in name.</param>
/// <param name="DisplayName">The display name.</param>
/// <param name="Role">The role name (<c>Adjuster</c> or <c>Manager</c>).</param>
public sealed record UserDto(Guid Id, string Username, string DisplayName, string Role)
{
    /// <summary>Maps the Application read record field for field; the role becomes its member name.</summary>
    /// <param name="user">The read record.</param>
    /// <returns>The wire record.</returns>
    public static UserDto From(CurrentUser user)
    {
        ArgumentNullException.ThrowIfNull(user);

        return new UserDto(user.Id, user.Username, user.DisplayName, user.Role.ToString());
    }
}
