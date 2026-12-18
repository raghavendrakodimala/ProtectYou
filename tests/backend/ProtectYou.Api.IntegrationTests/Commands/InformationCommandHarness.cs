using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.IntegrationTests.Identity;
using ProtectYou.Api.IntegrationTests.Persistence;
using ProtectYou.Application.Common;
using ProtectYou.Application.Identity;
using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Identity;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Persistence;

namespace ProtectYou.Api.IntegrationTests.Commands;

/// <summary>
/// The shared set-up of the T6.02 endpoint tests (E24, E25, E31): committed claims from <see cref="PersistenceScenario"/>,
/// bearer tokens issued by the app's own <see cref="ITokenIssuer"/> for users that exist in the directory (SEC-10), the
/// request builder with the command headers, and reads of the committed state.
/// </summary>
internal sealed class InformationCommandHarness(IdentityWorkbenchFactory factory, PersistenceScenario scenario)
{
    /// <summary>A reason of the configured length.</summary>
    public const string Reason = "Please send the repair estimate and photos.";

    /// <summary>A date safely before business today in every market.</summary>
    public static DateOnly Past => DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-3);

    /// <summary>A date safely in the future.</summary>
    public static DateOnly Future => DateOnly.FromDateTime(DateTime.UtcNow).AddDays(10);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>Creates the scenario on a factory.</summary>
    /// <param name="factory">The host.</param>
    /// <returns>The harness.</returns>
    public static async Task<InformationCommandHarness> CreateAsync(IdentityWorkbenchFactory factory) =>
        new(factory, await PersistenceScenario.CreateAsync(factory.Services));

    /// <summary>A new idempotency key.</summary>
    /// <returns>The key.</returns>
    public static string NewKey() => Guid.NewGuid().ToString("N");

    /// <summary>Reads a JSON response body.</summary>
    /// <param name="response">The response.</param>
    /// <returns>The body.</returns>
    public static async Task<JsonObject> BodyAsync(HttpResponseMessage response) =>
        JsonNode.Parse(await response.Content.ReadAsStringAsync(Cancellation))!.AsObject();

    /// <summary>A token for the scenario's adjuster, the assignee of every claim it lodges.</summary>
    /// <returns>The token.</returns>
    public string AssigneeToken() => Token(scenario.Adjuster);

    /// <summary>A token for another adjuster who exists in the directory.</summary>
    /// <returns>The token.</returns>
    public async Task<string> OtherAdjusterTokenAsync()
    {
        var other = await PersistenceScenario.CreateAsync(factory.Services);
        return Token(other.Adjuster);
    }

    /// <summary>A token for a manager who exists in the directory.</summary>
    /// <returns>The token.</returns>
    public async Task<string> ManagerTokenAsync()
    {
        var (user, _) = await factory.CreateUserAsync(Role.Manager);
        return Token(new Actor(user.Id, user.DisplayName, Role.Manager));
    }

    /// <summary>A claim picked up by the adjuster (<c>InAssessment</c>).</summary>
    /// <returns>The claim number.</returns>
    public Task<ClaimNumber> InAssessmentAsync() => scenario.LodgeAsync(ClaimStage.PickedUp);

    /// <summary>A claim already asked for information (<c>AwaitingInformation</c>, follow-up date set).</summary>
    /// <returns>The claim number.</returns>
    public async Task<ClaimNumber> AwaitingInformationAsync()
    {
        var number = await scenario.LodgeAsync(ClaimStage.PickedUp);
        await scenario.StepAsync(number, (claim, _, ctx) => claim.AskForInformation(scenario.Adjuster, Reason, Future, ctx));
        return number;
    }

    /// <summary>A closed claim (withdrawn).</summary>
    /// <returns>The claim number.</returns>
    public async Task<ClaimNumber> ClosedAsync()
    {
        var number = await scenario.LodgeAsync(ClaimStage.PickedUp);
        await scenario.StepAsync(
            number,
            (claim, terms, ctx) => claim.Close(
                scenario.Adjuster,
                new CloseRequest(ClosureOutcome.Withdrawn, null, null, "The claimant withdrew the claim.", null),
                terms,
                null,
                ctx));
        return number;
    }

    /// <summary>Posts a command.</summary>
    /// <param name="number">The claim number.</param>
    /// <param name="action">The route action, for example <c>ask-for-information</c>.</param>
    /// <param name="bearer">The token, or null for none.</param>
    /// <param name="body">The JSON body, or null for none.</param>
    /// <param name="key">The <c>Idempotency-Key</c>, or null for none.</param>
    /// <param name="version">The <c>If-Match</c> version, or null for none.</param>
    /// <returns>The response.</returns>
    public async Task<HttpResponseMessage> PostAsync(
        ClaimNumber number, string action, string? bearer, JsonNode? body, string? key, int? version)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"/api/claims/{number.Value}/{action}", UriKind.Relative));
        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        if (version is { } expected)
        {
            request.Headers.TryAddWithoutValidation("If-Match", $"\"{expected}\"");
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await client.SendAsync(request, Cancellation);
    }

    /// <summary>Loads the committed claim.</summary>
    /// <param name="number">The claim number.</param>
    /// <returns>The claim.</returns>
    public async Task<Claim> LoadAsync(ClaimNumber number)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var loaded = await scope.ServiceProvider.GetRequiredService<IClaimStore>().LoadAsync(number, Cancellation);
        return loaded!.Claim;
    }

    /// <summary>The audit events of a claim, oldest first.</summary>
    /// <param name="claimId">The claim id.</param>
    /// <returns>The events.</returns>
    public async Task<IReadOnlyList<AuditEvent>> AuditEventsAsync(Guid claimId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>();
        return await context.Set<AuditEvent>().AsNoTracking()
            .Where(e => e.ClaimId == claimId)
            .OrderBy(e => e.OccurredAt)
            .ToListAsync(Cancellation);
    }

    private string Token(Actor user) =>
        factory.Services.GetRequiredService<ITokenIssuer>()
            .Issue(User.Create(user.UserId, user.UserId.ToString("N"), user.DisplayName, user.Role, _ => "not-a-hash")).AccessToken;
}
