using System.Net;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Auth;

/// <summary>
/// AUTH-401 (Task T8.01; design.md "Required authorization tests", SEC-10, AC-01.5): every endpoint except E01 (39) called
/// with no token, with an expired token and with a tampered token (one byte changed) returns 401 <c>UNAUTHENTICATED</c>
/// <c>ProblemDetails</c> with exactly one <c>WWW-Authenticate: Bearer</c> (T3.05 blocker ruling 7 (a)). 39 x 3 = 117 cases,
/// one class per variant because the expired variant moves the host's clock, which would age the other variants' tokens.
/// </summary>
internal static class Auth401
{
    /// <summary>Asserts the 401 contract of every variant.</summary>
    /// <param name="response">The response.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    public static async Task AssertUnauthenticatedAsync(HttpResponseMessage response)
    {
        var body = await AuthSession.AssertProblemAsync(response, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
        Assert.Equal("Your session has ended. Sign in again.", (string?)body["detail"]);
        var challenge = Assert.Single(response.Headers.WwwAuthenticate);
        Assert.Equal("Bearer", challenge.ToString());
    }
}

/// <summary>AUTH-401 variant 1: no token (39 cases).</summary>
[Collection(TestDatabase.Collection)]
public sealed class Auth401NoTokenTests(AuthSession session) : IClassFixture<AuthSession>
{
    [Theory]
    [MemberData(nameof(EndpointTable.TokenIds), MemberType = typeof(EndpointTable))]
    public async Task No_token_gets_401(string id)
    {
        using var response = await session.SendRowAsync(EndpointTable.ById(id), token: null);

        await Auth401.AssertUnauthenticatedAsync(response);
    }
}

/// <summary>AUTH-401 variant 2: a token past its lifetime, the host's <c>FakeTimeProvider</c> advanced (39 cases).</summary>
[Collection(TestDatabase.Collection)]
public sealed class Auth401ExpiredTests(AuthSession session) : IClassFixture<AuthSession>
{
    [Theory]
    [MemberData(nameof(EndpointTable.TokenIds), MemberType = typeof(EndpointTable))]
    public async Task Expired_token_gets_401(string id)
    {
        var user = await session.SignInAsync(AuthSession.AdjusterA);
        var untilExpiry = user.ExpiresAt - session.Clock.GetUtcNow();
        if (untilExpiry > TimeSpan.Zero)
        {
            session.Clock.Advance(untilExpiry + TimeSpan.FromSeconds(1));
        }

        using var response = await session.SendRowAsync(EndpointTable.ById(id), user.Token);

        await Auth401.AssertUnauthenticatedAsync(response);
    }
}

/// <summary>AUTH-401 variant 3: a valid token with one byte changed (39 cases).</summary>
[Collection(TestDatabase.Collection)]
public sealed class Auth401TamperedTests(AuthSession session) : IClassFixture<AuthSession>
{
    [Theory]
    [MemberData(nameof(EndpointTable.TokenIds), MemberType = typeof(EndpointTable))]
    public async Task Tampered_token_gets_401(string id)
    {
        var user = await session.SignInAsync(AuthSession.AdjusterA);

        using var response = await session.SendRowAsync(EndpointTable.ById(id), Tamper(user.Token));

        await Auth401.AssertUnauthenticatedAsync(response);
    }

    /// <summary>Changes one character in the middle of the token, so one byte of the protected ticket differs.</summary>
    private static string Tamper(string token)
    {
        var middle = token.Length / 2;
        var changed = token[middle] == 'A' ? 'B' : 'A';
        return string.Concat(token.AsSpan(0, middle), changed.ToString(), token.AsSpan(middle + 1));
    }
}
