using System.Net;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Domain.Audit;

namespace ProtectYou.Api.IntegrationTests.Commands;

/// <summary>
/// Task T6.05, RACE-PARALLEL (SQ-08, SAR-4-01; HLD-6.16 item 1 RATE-HEADROOM: the default limits stay in force, so a 429
/// fails the test). A <see cref="Barrier"/> in the "load" step (a decorator of the reference-data port, called after CP-5)
/// holds both requests until both have passed CP-5 at the same version. Each case runs 20 times: (a) two different payment
/// requests on one claim, (b) the same request with the same key twice. The loser gets 412 <c>STALE_VERSION</c> naming the
/// winner, or (case b) a replay whose body matches the committed state; never 500. Afterwards the claim has exactly one new
/// version, one audit event per version and no orphan payment.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class ParallelPaymentTests(TestDatabase database) : IAsyncLifetime
{
    private const string Approved = "UK-MOT-000123";
    private const int Rounds = 20;
    private static readonly TimeSpan BarrierWait = TimeSpan.FromSeconds(20);

    private readonly CommandWorkbenchFactory factory = new(database);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await factory.ReseedAsync();

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public async Task Two_different_payment_requests_at_the_same_version_give_one_201_and_one_412_each_of_20_times()
    {
        using var client = await factory.ClientForAsync("adjuster.a");
        var repairer = await factory.RepairerIdAsync("Northside Motors");
        await SeedFirstPaymentAsync(client, repairer);
        var path = CommandWorkbenchFactory.PaymentsPath(Approved);

        for (var round = 0; round < Rounds; round++)
        {
            var before = await factory.ClaimAsync(Approved);
            var events = await CommandRows.EventCountAsync(factory, before.Id);
            using var barrier = HoldBothAtTheLoadStep();

            var first = CommandWorkbenchFactory.PostAsync(
                client, path, CommandWorkbenchFactory.PaymentBody("Indemnity", "Repairer", repairer, "10.00"), $"a-{round}-1", before.Version);
            var second = CommandWorkbenchFactory.PostAsync(
                client, path, CommandWorkbenchFactory.PaymentBody("Indemnity", "Repairer", repairer, "11.00"), $"a-{round}-2", before.Version);
            using var responses = new DisposableResponses(await Task.WhenAll(first, second));

            var statuses = responses.All.Select(r => r.StatusCode).Order().ToArray();
            Assert.Equal([HttpStatusCode.Created, HttpStatusCode.PreconditionFailed], statuses);
            var loser = responses.All.Single(r => r.StatusCode == HttpStatusCode.PreconditionFailed);
            var problem = await CommandWorkbenchFactory.JsonAsync(loser);
            Assert.Equal("STALE_VERSION", (string?)problem["code"]);
            Assert.Equal(before.Version + 1, (int)problem["currentVersion"]!);
            Assert.Equal("Adjuster A", (string?)problem["changedBy"]!["displayName"]);

            var after = await factory.ClaimAsync(Approved);
            Assert.Equal(before.Version + 1, after.Version);
            Assert.Equal(before.Payments.Count + 1, after.Payments.Count);
            Assert.Equal(events + 1, await CommandRows.EventCountAsync(factory, before.Id));
            Assert.Equal(before.Payments.Count + 1, (await CommandRows.EventsAsync(factory, before.Id, AuditEventType.PaymentRequested)).Count);
        }
    }

    [Fact]
    public async Task The_same_request_with_the_same_key_twice_gives_one_payment_and_a_replay_or_412_each_of_20_times()
    {
        using var client = await factory.ClientForAsync("adjuster.a");
        var repairer = await factory.RepairerIdAsync("Northside Motors");
        await SeedFirstPaymentAsync(client, repairer);
        var path = CommandWorkbenchFactory.PaymentsPath(Approved);
        var body = CommandWorkbenchFactory.PaymentBody("Indemnity", "Repairer", repairer, "10.00");

        for (var round = 0; round < Rounds; round++)
        {
            var before = await factory.ClaimAsync(Approved);
            var events = await CommandRows.EventCountAsync(factory, before.Id);
            using var barrier = HoldBothAtTheLoadStep();

            var first = CommandWorkbenchFactory.PostAsync(client, path, body, $"b-{round}", before.Version);
            var second = CommandWorkbenchFactory.PostAsync(client, path, body, $"b-{round}", before.Version);
            using var responses = new DisposableResponses(await Task.WhenAll(first, second));

            // A replay is also a 201 with the same Location (CP-8), so there may be two; every 201 is checked against the first below.
            var winner = responses.All.First(r => r.StatusCode == HttpStatusCode.Created && r.Headers.Location is not null);
            var committedNumber = before.Payments.Count + 1;
            Assert.Equal($"/api/claims/{Approved}/payments/{committedNumber}", winner.Headers.Location!.OriginalString);
            foreach (var response in responses.All)
            {
                Assert.True(response.StatusCode is HttpStatusCode.Created or HttpStatusCode.PreconditionFailed, $"unexpected {(int)response.StatusCode}");
                if (response.StatusCode == HttpStatusCode.Created)
                {
                    var replay = await CommandWorkbenchFactory.JsonAsync(response);
                    Assert.Equal($"\"{before.Version + 1}\"", response.Headers.ETag?.Tag);
                    Assert.Equal(before.Version + 1, (int)replay["version"]!);
                    Assert.Equal(committedNumber, (int)replay["payments"]![0]!["paymentNumber"]!);
                    Assert.Equal(winner.Headers.Location, response.Headers.Location);
                }
                else
                {
                    var problem = await CommandWorkbenchFactory.JsonAsync(response);
                    Assert.Equal("STALE_VERSION", (string?)problem["code"]);
                    Assert.Equal(before.Version + 1, (int)problem["currentVersion"]!);
                }
            }

            var after = await factory.ClaimAsync(Approved);
            Assert.Equal(before.Version + 1, after.Version);
            Assert.Equal(before.Payments.Count + 1, after.Payments.Count);
            Assert.Equal(events + 1, await CommandRows.EventCountAsync(factory, before.Id));
            Assert.Equal(1, await CommandRows.RecordCountAsync(factory, before.Id, $"b-{round}"));
        }
    }

    // The first payment takes the whole policy excess (gross 600.00: excess 500.00, net 100.00), so each round's payment of
    // about 10.00 has net = gross and the Indemnity reserve (3,000.00) covers all 40 rounds of both cases.
    private async Task SeedFirstPaymentAsync(HttpClient client, Guid repairer)
    {
        var before = await factory.ClaimAsync(Approved);
        using var response = await CommandWorkbenchFactory.PostAsync(
            client,
            CommandWorkbenchFactory.PaymentsPath(Approved),
            CommandWorkbenchFactory.PaymentBody("Indemnity", "Repairer", repairer, "600.00"),
            "seed-first",
            before.Version);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    // Both requests wait here, after CP-3 and CP-5 (both saw the same version), before either goes on to the act step.
    private Hold HoldBothAtTheLoadStep()
    {
        var barrier = new Barrier(2);
        factory.PartnerLookupHook = () =>
        {
            if (!barrier.SignalAndWait(BarrierWait, Cancellation))
            {
                throw new TimeoutException("The second request did not reach the load step.");
            }

            return Task.CompletedTask;
        };
        return new Hold(factory, barrier);
    }

    private sealed class Hold(CommandWorkbenchFactory factory, Barrier barrier) : IDisposable
    {
        public void Dispose()
        {
            factory.PartnerLookupHook = null;
            barrier.Dispose();
        }
    }

    private sealed class DisposableResponses(HttpResponseMessage[] all) : IDisposable
    {
        public HttpResponseMessage[] All { get; } = all;

        public void Dispose()
        {
            foreach (var response in All)
            {
                response.Dispose();
            }
        }
    }
}
