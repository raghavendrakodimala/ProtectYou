using System.Net;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Infrastructure.Seeding;
using static ProtectYou.Api.IntegrationTests.Commands.CommandTestHost;

namespace ProtectYou.Api.IntegrationTests.Commands;

/// <summary>
/// Task T6.01, RATE-1 written part (HLD-6.16 item 1; LLD-H54 H54-4, H54-7; RT-1): E23 is on the <c>commands</c> policy, so a
/// burst over the lowered limit gets 429 <c>RATE_LIMITED</c>, and a refused request ran nothing: no audit event, no
/// idempotency record.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class PickUpRateLimitTests(TestDatabase database) : IAsyncLifetime
{
    private readonly WorkbenchFactory factory = new(database) { LowersRateLimits = true };

    public async ValueTask InitializeAsync()
    {
        factory.Settings["RateLimiting:Commands:TokenLimit"] = "1";
        factory.Settings["RateLimiting:Commands:TokensPerPeriod"] = "1";
        factory.Settings["RateLimiting:Commands:ReplenishmentPeriodSeconds"] = "3600";
        await factory.ReseedAsync();
    }

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public async Task An_E23_burst_gets_429_RATE_LIMITED_and_the_refused_request_writes_nothing()
    {
        using var client = factory.CreateClient();
        var claim = await LoadAsync(factory.Services, LodgedClaim);
        var token = Token(factory.Services, SeedScenarioCatalogue.AdjusterA);
        using var allowed = await client.SendAsync(PickUp(LodgedClaim, token, NewKey(), Quote(claim.Version)), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        var eventsBefore = (await AuditEventsAsync(factory.Services, claim.Id)).Count;
        var refusedKey = NewKey();

        using var refused = await client.SendAsync(
            PickUp(LodgedClaim, token, refusedKey, Quote(claim.Version + 1)), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.Equal("RATE_LIMITED", (string?)(await BodyAsync(refused))["code"]);
        Assert.Equal(eventsBefore, (await AuditEventsAsync(factory.Services, claim.Id)).Count);
        Assert.Equal(0, await RecordCountAsync(factory.Services, refusedKey));
    }
}
