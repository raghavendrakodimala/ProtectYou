using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.Documents;
using ProtectYou.Infrastructure.Persistence;
using ProtectYou.Infrastructure.Seeding;
using static ProtectYou.Api.IntegrationTests.Commands.CommandTestHost;

namespace ProtectYou.Api.IntegrationTests.Commands;

/// <summary>
/// Task T6.01, TIMEOUT-3 command part (HLD-6.16 items 1 and 4; R8-3, R8-6; RT-3, RT-4): (i) the time limit expires in
/// CP-1…CP-6, so 504 with nothing written; (ii) it expires after the commit, so the answer is the normal 200 or a 504 and a
/// re-send with the same key replays the committed outcome with exactly one audit event.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class PipelineTimeoutTests(TestDatabase database)
{
    [Fact]
    public async Task TIMEOUT_3_i_a_limit_that_expires_before_the_domain_decision_is_504_with_nothing_written()
    {
        var armed = new WaitingClaimStore.Switch();
        await using var factory = new DecoratedFactory(
            database,
            services => services.AddScoped<IClaimStore>(sp => new WaitingClaimStore(ActivatorUtilities.CreateInstance<EfClaimStore>(sp), armed)));
        factory.Settings["RequestTimeouts:DefaultSeconds"] = "1";
        await factory.ReseedAsync();
        using var client = factory.CreateClient();
        var claim = await LoadAsync(factory.Services, LodgedClaim);
        var eventsBefore = (await AuditEventsAsync(factory.Services, claim.Id)).Count;
        var key = NewKey();

        // Only the request under test waits; the set-up and assertion reads above and below go straight through.
        armed.On = true;
        using var response = await client.SendAsync(
            PickUp(LodgedClaim, Token(factory.Services, SeedScenarioCatalogue.AdjusterA), key, Quote(claim.Version)),
            TestContext.Current.CancellationToken);
        armed.On = false;

        Assert.Equal(HttpStatusCode.GatewayTimeout, response.StatusCode);
        Assert.Equal("REQUEST_TIMEOUT", (string?)(await BodyAsync(response))["code"]);
        Assert.Equal(eventsBefore, (await AuditEventsAsync(factory.Services, claim.Id)).Count);
        Assert.Equal(0, await RecordCountAsync(factory.Services, key));
    }

    [Fact]
    public async Task TIMEOUT_3_ii_a_limit_that_expires_after_the_commit_is_answered_by_an_idempotent_replay()
    {
        await using var factory = new DecoratedFactory(
            database,
            services => services.AddScoped<IUnitOfWork>(sp => new WaitingAfterCommitUnitOfWork(ActivatorUtilities.CreateInstance<EfUnitOfWork>(sp))));
        factory.Settings["RequestTimeouts:DefaultSeconds"] = "1";
        await factory.ReseedAsync();
        using var client = factory.CreateClient();
        var claim = await LoadAsync(factory.Services, LodgedClaim);
        var eventsBefore = (await AuditEventsAsync(factory.Services, claim.Id)).Count;
        var key = NewKey();
        var token = Token(factory.Services, SeedScenarioCatalogue.AdjusterA);

        using var first = await client.SendAsync(PickUp(LodgedClaim, token, key, Quote(claim.Version)), TestContext.Current.CancellationToken);
        Assert.True(first.StatusCode is HttpStatusCode.OK or HttpStatusCode.GatewayTimeout, $"Unexpected {first.StatusCode}.");
        Assert.Equal(1, await RecordCountAsync(factory.Services, key));

        using var replay = await client.SendAsync(PickUp(LodgedClaim, token, key, Quote(claim.Version)), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(Quote(claim.Version + 1), Assert.Single(replay.Headers.GetValues("ETag")));
        var events = await AuditEventsAsync(factory.Services, claim.Id);
        Assert.Equal(eventsBefore + 1, events.Count);
        Assert.Single(events, e => e.Type == AuditEventType.PickedUp);
    }

    private sealed class DecoratedFactory(TestDatabase database, Action<IServiceCollection> decorate) : WorkbenchFactory(database)
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureTestServices(decorate);
        }
    }

    // A read port that, while armed, waits with the request token until the time limit cancels it (CP-4). The wait is
    // bounded, so a regression (the limit never fires) fails the test fast instead of hanging it.
    private sealed class WaitingClaimStore(IClaimStore inner, WaitingClaimStore.Switch armed) : IClaimStore
    {
        public sealed class Switch
        {
            public volatile bool On;
        }

        public async Task<LoadedClaim?> LoadAsync(ClaimNumber number, CancellationToken ct)
        {
            if (armed.On)
            {
                await Task.Delay(TimeSpan.FromSeconds(20), ct);
                throw new TimeoutException("The request time limit never cancelled the read.");
            }

            return await inner.LoadAsync(number, ct);
        }

        public Task<DuplicateCandidate?> FindDuplicateCandidateAsync(ClaimNumber number, CancellationToken ct) =>
            inner.FindDuplicateCandidateAsync(number, ct);

        public Task<DuplicateCandidate?> LockDuplicateCandidateAsync(Guid claimId, CancellationToken ct) =>
            inner.LockDuplicateCandidateAsync(claimId, ct);
    }

    // After the commit it waits without the token, past the lowered limit (R8-6).
    private sealed class WaitingAfterCommitUnitOfWork(EfUnitOfWork inner) : IUnitOfWork, IAsyncDisposable
    {
        public Task BeginAsync(CancellationToken ct) => inner.BeginAsync(ct);

        public void Add(AuditEvent auditEvent) => inner.Add(auditEvent);

        public void Add(Letter letter) => inner.Add(letter);

        public void Add(FileNote note) => inner.Add(note);

        public void Add(Message message) => inner.Add(message);

        public void Add(DocumentRecord document) => inner.Add(document);

        public Task<SaveOutcome> SaveAsync(CancellationToken ct) => inner.SaveAsync(ct);

        public async Task<SaveOutcome> CommitAsync(CancellationToken ct)
        {
            var outcome = await inner.CommitAsync(ct);
            await Task.Delay(TimeSpan.FromSeconds(3), CancellationToken.None);
            return outcome;
        }

        public Task RollbackAsync(CancellationToken ct) => inner.RollbackAsync(ct);

        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }
}
