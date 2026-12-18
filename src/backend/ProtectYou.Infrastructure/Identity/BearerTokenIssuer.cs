using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using ProtectYou.Application.Identity;
using ProtectYou.Domain.Identity;
using ProtectYou.Infrastructure.Configuration;

namespace ProtectYou.Infrastructure.Identity;

/// <summary>
/// <see cref="ITokenIssuer"/> on the built-in bearer-token protector (LD-07, ADR-0002; design.md "T3.05 blocker ruling"
/// 4). Singleton. The principal carries <c>sub</c> (user id, "D" format), <c>name</c> (display name) and <c>role</c>
/// (role name), with <c>name</c> and <c>role</c> as the identity's name and role claim types; the ticket expires
/// <c>Auth:TokenLifetime</c> after the DI <see cref="TimeProvider"/>'s now (to the whole second, the precision of the
/// ticket format), the clock the bearer handler checks it with.
/// </summary>
public sealed class BearerTokenIssuer : ITokenIssuer
{
    /// <summary>The claim type of the user id (<c>RequestLogMiddleware.SubjectClaim</c>).</summary>
    public const string SubjectClaim = "sub";

    /// <summary>The claim type of the display name, and the identity's name claim type.</summary>
    public const string NameClaim = "name";

    /// <summary>The claim type of the role, and the identity's role claim type.</summary>
    public const string RoleClaim = "role";

    private readonly IOptionsMonitor<BearerTokenOptions> options;
    private readonly TimeProvider time;
    private readonly TimeSpan lifetime;

    /// <summary>Reads the token lifetime once (binder, invariant culture; validated at start-up by T3.01).</summary>
    /// <param name="options">The bearer scheme's options (its protector).</param>
    /// <param name="time">The DI clock.</param>
    /// <param name="configuration">The host configuration (<c>Auth:TokenLifetime</c>).</param>
    public BearerTokenIssuer(IOptionsMonitor<BearerTokenOptions> options, TimeProvider time, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(configuration);

        this.options = options;
        this.time = time;
        lifetime = configuration.GetValue<TimeSpan>(BusinessDefaultsValidator.TokenLifetimeKey);
    }

    /// <inheritdoc />
    public IssuedToken Issue(User user)
    {
        ArgumentNullException.ThrowIfNull(user);

        var identity = new ClaimsIdentity(
            [
                new Claim(SubjectClaim, user.Id.ToString("D")),
                new Claim(NameClaim, user.DisplayName),
                new Claim(RoleClaim, user.Role.ToString()),
            ],
            BearerTokenDefaults.AuthenticationScheme,
            nameType: NameClaim,
            roleType: RoleClaim);

        // The ticket format keeps whole seconds only, so both instants are truncated down here (the lifetime may carry a fraction): the ExpiresAt returned is then
        // exactly the ExpiresUtc the bearer handler compares with its clock.
        var now = time.GetUtcNow();
        var issued = now.AddTicks(-(now.UtcTicks % TimeSpan.TicksPerSecond));
        var unrounded = issued + lifetime;
        var expires = unrounded.AddTicks(-(unrounded.UtcTicks % TimeSpan.TicksPerSecond));
        var properties = new AuthenticationProperties { IssuedUtc = issued, ExpiresUtc = expires };
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), properties, BearerTokenDefaults.AuthenticationScheme);

        var protector = options.Get(BearerTokenDefaults.AuthenticationScheme).BearerTokenProtector;
        return new IssuedToken(protector.Protect(ticket), expires);
    }
}
