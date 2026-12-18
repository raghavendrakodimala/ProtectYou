using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Common;
using ProtectYou.Application.Identity;
using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Identity;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Persistence;
using ProtectYou.Infrastructure.Seeding;

namespace ProtectYou.Api.IntegrationTests.Commands;

/// <summary>Shared set-up for the command-endpoint tests: tokens, the E23 request and the database reads that prove a write.</summary>
internal static class CommandTestHost
{
    /// <summary>A seeded claim that is Lodged and unassigned (pick-up overdue).</summary>
    public const string LodgedClaim = "UK-MOT-000150";

    /// <summary>The claim's route.</summary>
    public static string PickUpPath(string claimNumber) => $"/api/claims/{claimNumber}/pick-up";

    /// <summary>A bearer token for a seeded user.</summary>
    public static string Token(IServiceProvider services, SeedUser user) =>
        services.GetRequiredService<ITokenIssuer>()
            .Issue(User.Create(user.Id, user.Username, user.DisplayName, user.Role, _ => "not-a-hash")).AccessToken;

    /// <summary>Builds a POST to E23 with the given headers; a null header is left out.</summary>
    public static HttpRequestMessage PickUp(string claimNumber, string? bearer, string? key, string? ifMatch)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, new Uri(PickUpPath(claimNumber), UriKind.Relative));
        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        if (ifMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        return request;
    }

    /// <summary>Quotes a version as an <c>If-Match</c> value.</summary>
    public static string Quote(int version) => $"\"{version}\"";

    /// <summary>The body as a JSON object.</summary>
    public static async Task<JsonObject> BodyAsync(HttpResponseMessage response) =>
        JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!.AsObject();

    /// <summary>Loads the claim's current state.</summary>
    public static async Task<Claim> LoadAsync(IServiceProvider services, string claimNumber)
    {
        await using var scope = services.CreateAsyncScope();
        var loaded = await scope.ServiceProvider.GetRequiredService<IClaimStore>()
            .LoadAsync(ClaimNumber.Normalize(claimNumber), TestContext.Current.CancellationToken);
        return loaded!.Claim;
    }

    /// <summary>The claim's audit events, oldest first.</summary>
    public static async Task<IReadOnlyList<AuditEvent>> AuditEventsAsync(IServiceProvider services, Guid claimId)
    {
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>();
        return await context.Set<AuditEvent>().AsNoTracking()
            .Where(e => e.ClaimId == claimId).OrderBy(e => e.OccurredAt).ToListAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>The number of idempotency records stored for the key.</summary>
    public static async Task<int> RecordCountAsync(IServiceProvider services, string key)
    {
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>();
        return await context.Set<IdempotencyRecord>().AsNoTracking()
            .CountAsync(r => r.IdempotencyKey == key, TestContext.Current.CancellationToken);
    }

    /// <summary>A fresh idempotency key.</summary>
    public static string NewKey() => Guid.NewGuid().ToString("N");
}
