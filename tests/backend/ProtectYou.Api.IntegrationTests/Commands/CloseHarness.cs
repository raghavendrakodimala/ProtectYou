using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Api.IntegrationTests.Persistence;
using ProtectYou.Application.Common;
using ProtectYou.Application.Identity;
using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Identity;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Persistence;
using ProtectYou.Infrastructure.Seeding;

namespace ProtectYou.Api.IntegrationTests.Commands;

/// <summary>
/// The host and committed data of the Close (E28) tests: a <see cref="TestDatabase"/> factory reseeded for its users
/// (the seeded Manager), plus a <see cref="PersistenceScenario"/> adjuster, policy and claims. Every request carries a
/// bearer token issued by the app's own issuer.
/// </summary>
internal sealed class CloseHarness : IAsyncDisposable
{
    private readonly WorkbenchFactory factory;

    private CloseHarness(WorkbenchFactory factory, PersistenceScenario scenario)
    {
        this.factory = factory;
        Scenario = scenario;
    }

    /// <summary>The scenario (the adjuster, the policy and the claim builder).</summary>
    public PersistenceScenario Scenario { get; }

    /// <summary>The application's services.</summary>
    public IServiceProvider Services => factory.Services;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>Starts the host, reseeds the test database and creates the scenario.</summary>
    /// <param name="database">The collection's database.</param>
    /// <returns>The harness.</returns>
    public static async Task<CloseHarness> StartAsync(TestDatabase database)
    {
        var factory = new WorkbenchFactory(database);
        await factory.ReseedAsync();
        return new CloseHarness(factory, await PersistenceScenario.CreateAsync(factory.Services));
    }

    /// <summary>A client.</summary>
    /// <returns>The client.</returns>
    public HttpClient CreateClient() => factory.CreateClient();

    /// <summary>A bearer token for a user.</summary>
    /// <param name="id">The user id.</param>
    /// <param name="role">The role.</param>
    /// <returns>The access token.</returns>
    public string Token(Guid id, Role role) =>
        factory.Services.GetRequiredService<ITokenIssuer>().Issue(User.Create(id, "close-test", "Close Test", role, _ => "not-a-hash")).AccessToken;

    /// <summary>The scenario adjuster's token.</summary>
    /// <returns>The access token.</returns>
    public string AdjusterToken() => Token(Scenario.Adjuster.UserId, Role.Adjuster);

    /// <summary>The seeded Manager's token.</summary>
    /// <returns>The access token.</returns>
    public string ManagerToken() => Token(SeedScenarioCatalogue.Manager.Id, Role.Manager);

    /// <summary>The claim's stored version.</summary>
    /// <param name="number">The claim number.</param>
    /// <returns>The version.</returns>
    public async Task<int> VersionAsync(ClaimNumber number)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<IClaimStore>().LoadAsync(number, Cancellation))!.Claim.Version;
    }

    /// <summary>Runs a read against a fresh context.</summary>
    /// <param name="read">The read.</param>
    /// <typeparam name="T">The result.</typeparam>
    /// <returns>The result.</returns>
    public async Task<T> ReadAsync<T>(Func<WorkbenchDbContext, Task<T>> read)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await read(scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>());
    }

    /// <summary>The audit events of a claim, oldest first, with their database sequence.</summary>
    /// <param name="number">The claim number.</param>
    /// <returns>The events.</returns>
    public Task<List<(AuditEvent Event, long Sequence)>> EventsAsync(ClaimNumber number) =>
        ReadAsync(async db =>
        {
            var id = await db.Set<Claim>().AsNoTracking().Where(c => c.Number == number).Select(c => c.Id).SingleAsync(Cancellation);
            var rows = await db.Set<AuditEvent>().AsNoTracking().Where(a => a.ClaimId == id)
                .Select(a => new { Event = a, Sequence = EF.Property<long>(a, "Sequence") })
                .ToListAsync(Cancellation);
            return rows.OrderBy(r => r.Sequence).Select(r => (r.Event, r.Sequence)).ToList();
        });

    /// <summary>Sends E28.</summary>
    /// <param name="client">The client.</param>
    /// <param name="number">The claim number as routed.</param>
    /// <param name="body">The JSON body.</param>
    /// <param name="token">The bearer token, or null.</param>
    /// <param name="key">The idempotency key, or null for none.</param>
    /// <param name="version">The <c>If-Match</c> version, or null for none.</param>
    /// <returns>The response.</returns>
    public static async Task<HttpResponseMessage> CloseAsync(
        HttpClient client, string number, JsonNode body, string? token, string? key, int? version)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"/api/claims/{number}/close", UriKind.Relative))
        {
            Content = JsonContent.Create(body),
        };
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        if (version is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
        }

        return await client.SendAsync(request, Cancellation);
    }

    /// <summary>A fresh idempotency key.</summary>
    /// <returns>The key.</returns>
    public static string NewKey() => Guid.NewGuid().ToString("N");

    /// <summary>The response body as a JSON object.</summary>
    /// <param name="response">The response.</param>
    /// <returns>The object.</returns>
    public static async Task<JsonObject> BodyAsync(HttpResponseMessage response) =>
        JsonNode.Parse(await response.Content.ReadAsStringAsync(Cancellation))!.AsObject();

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await factory.DisposeAsync();
}
