using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.IntegrationTests.Identity;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Api.IntegrationTests.Persistence;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Persistence;

namespace ProtectYou.Api.IntegrationTests.Claims;

/// <summary>
/// Shared set-up of the T5.06 endpoint tests (E12 to E14): a host, an Adjuster and a Manager with real sign-in, and a claim
/// built through the domain commands (<see cref="PersistenceScenario"/>).
/// </summary>
internal sealed class HistoryTestKit : IAsyncDisposable
{
    private HistoryTestKit(
        IdentityWorkbenchFactory factory,
        PersistenceScenario scenario,
        HttpClient client,
        string adjusterToken,
        string managerToken)
    {
        Factory = factory;
        Scenario = scenario;
        Client = client;
        AdjusterToken = adjusterToken;
        ManagerToken = managerToken;
    }

    public IdentityWorkbenchFactory Factory { get; }

    public PersistenceScenario Scenario { get; }

    public HttpClient Client { get; }

    public string AdjusterToken { get; }

    public string ManagerToken { get; }

    public static async Task<HistoryTestKit> CreateAsync(TestDatabase database)
    {
        var factory = new IdentityWorkbenchFactory(database);
        var scenario = await PersistenceScenario.CreateAsync(factory.Services);
        var client = factory.CreateClient();
        var (adjuster, adjusterPassword) = await factory.CreateUserAsync(Role.Adjuster);
        var (manager, managerPassword) = await factory.CreateUserAsync(Role.Manager);
        return new HistoryTestKit(
            factory,
            scenario,
            client,
            await IdentityWorkbenchFactory.TokenAsync(client, adjuster.Username, adjusterPassword),
            await IdentityWorkbenchFactory.TokenAsync(client, manager.Username, managerPassword));
    }

    public async Task<HttpResponseMessage> GetAsync(string path, string? bearer)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        return await Client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    public static async Task<JsonNode> BodyAsync(HttpResponseMessage response) =>
        JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!;

    public async Task<Guid> ClaimIdAsync(ClaimNumber number)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var loaded = await scope.ServiceProvider.GetRequiredService<IClaimStore>().LoadAsync(number, TestContext.Current.CancellationToken);
        return loaded!.Claim.Id;
    }

    /// <summary>Runs one domain command at a fixed instant, so two commands can share one <c>occurred_at</c>.</summary>
    public async Task StepAtAsync(
        ClaimNumber number,
        DateTimeOffset at,
        Func<Claim, ProtectYou.Domain.Policy.PolicyTerms, CommandContext, Result<ClaimDomainEvent?>> act)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var loaded = await scope.ServiceProvider.GetRequiredService<IClaimStore>().LoadAsync(number, TestContext.Current.CancellationToken)
            ?? throw new InvalidOperationException("The claim was not found.");
        var ctx = new CommandContext(at, DateOnly.FromDateTime(at.UtcDateTime), Scenario.Defaults);
        var domainEvent = PersistenceScenario.Ok(act(loaded.Claim, loaded.Terms, ctx)) ?? throw new InvalidOperationException("The command changed nothing.");

        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.BeginAsync(CancellationToken.None);
        unitOfWork.Add(ProtectYou.Application.Claims.AuditEventFactory.ForClaimEvent(loaded.Claim, domainEvent, Scenario.Adjuster, ctx));
        Assert.Equal(SaveOutcome.Saved, await unitOfWork.CommitAsync(CancellationToken.None));
    }

    /// <summary>Adds audit events straight to the table: a non-bumping event type, so no version is involved.</summary>
    public async Task AddEventsAsync(Guid claimId, DateTimeOffset at, int count, Func<AuditSummaryBuilder, AuditSummaryBuilder>? summary = null)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>();
        for (var i = 0; i < count; i++)
        {
            var builder = new AuditSummaryBuilder(Scenario.Defaults.Currencies);
            context.Add(AuditEvent.Create(
                Guid.CreateVersion7(),
                claimId,
                AuditEventType.FileNoteAdded,
                Scenario.Adjuster.UserId,
                at,
                claimVersion: null,
                (summary?.Invoke(builder) ?? builder).Build(),
                reason: null,
                new LinkedEntity(LinkedEntityType.FileNote, Guid.CreateVersion7()),
                relatedEventId: null));
        }

        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await Factory.DisposeAsync();
    }
}
