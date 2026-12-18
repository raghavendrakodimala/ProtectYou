using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ProtectYou.Domain.Identity;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Configuration;
using ProtectYou.Infrastructure.Identity;

namespace ProtectYou.Api.IntegrationTests.Identity;

/// <summary>
/// Task T3.05a (R4-2, design.md "T3.05 blocker ruling" 4): the ticket instants are whole seconds, whatever the clock's
/// fraction and the lifetime's fraction, so <c>ExpiresAt</c> equals the ticket's <c>ExpiresUtc</c> and never exceeds now
/// plus the lifetime.
/// </summary>
public sealed class BearerTokenIssuerTests
{
    [Fact]
    public void A_fractional_now_and_a_fractional_lifetime_give_whole_second_instants_that_agree()
    {
        var now = new DateTimeOffset(2026, 12, 17, 9, 30, 15, TimeSpan.Zero).AddTicks(7_654_321);
        var lifetime = new TimeSpan(8, 0, 0) + TimeSpan.FromMilliseconds(500);
        var time = new FakeTimeProvider(now);
        var protector = new TicketDataFormat(new EphemeralDataProtectionProvider().CreateProtector("T3.05a"));
        var options = new TestOptions(new BearerTokenOptions { BearerTokenProtector = protector });
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([new(BusinessDefaultsValidator.TokenLifetimeKey, lifetime.ToString("c"))])
            .Build();
        var user = User.Create(Guid.NewGuid(), "adjuster.a", "Adjuster A", Role.Adjuster, _ => "hash");

        var issued = new BearerTokenIssuer(options, time, configuration).Issue(user);

        var ticket = protector.Unprotect(issued.AccessToken);
        Assert.NotNull(ticket);
        var expiresUtc = ticket.Properties.ExpiresUtc!.Value;
        Assert.Equal(expiresUtc, issued.ExpiresAt);
        Assert.Equal(0, issued.ExpiresAt.Ticks % TimeSpan.TicksPerSecond);
        Assert.Equal(0, expiresUtc.Ticks % TimeSpan.TicksPerSecond);
        Assert.Equal(0, ticket.Properties.IssuedUtc!.Value.Ticks % TimeSpan.TicksPerSecond);
        Assert.True(issued.ExpiresAt <= now + lifetime);
    }

    private sealed class TestOptions(BearerTokenOptions value) : IOptionsMonitor<BearerTokenOptions>
    {
        public BearerTokenOptions CurrentValue => value;

        public BearerTokenOptions Get(string? name) => value;

        public IDisposable? OnChange(Action<BearerTokenOptions, string?> listener) => null;
    }
}
