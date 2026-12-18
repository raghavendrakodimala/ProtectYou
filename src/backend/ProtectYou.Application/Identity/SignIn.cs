using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Identity;

/// <summary>
/// Use case E01 sign-in (FR-01, FR-04, DOM-66; design.md Security "Authentication", "T3.05 blocker ruling" 5). Unknown
/// user and wrong password take the same path: the verifier always runs (against the dummy hash for an unknown user)
/// and both give <c>SIGN_IN_FAILED</c>. Logs nothing; the Api logs the outcome from the result (ruling 1).
/// </summary>
/// <param name="users">The staff users.</param>
/// <param name="verifier">The password verifier.</param>
/// <param name="issuer">The bearer-token issuer.</param>
public sealed class SignIn(IUserDirectory users, IPasswordVerifier verifier, ITokenIssuer issuer)
{
    /// <summary>Signs a user in.</summary>
    /// <param name="username">The submitted sign-in name; not null.</param>
    /// <param name="password">The submitted password; not null.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The token and the stored user, or the refusal <c>SIGN_IN_FAILED</c>.</returns>
    public async Task<Result<SignInResult>> ExecuteAsync(string username, string password, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(username);
        ArgumentNullException.ThrowIfNull(password);

        var user = await users.FindByUsernameAsync(username, ct);
        if (!verifier.Verify(user, password) || user is null)
        {
            return Result<SignInResult>.Failure(DomainErrors.SignInFailed());
        }

        var token = issuer.Issue(user);
        return Result<SignInResult>.Success(
            new SignInResult(token, new CurrentUser(user.Id, user.Username, user.DisplayName, user.Role)));
    }
}

/// <summary>The outcome of a successful sign-in: the token and the stored user (never the submitted name).</summary>
/// <param name="Token">The issued token.</param>
/// <param name="User">The stored user.</param>
public sealed record SignInResult(IssuedToken Token, CurrentUser User);
