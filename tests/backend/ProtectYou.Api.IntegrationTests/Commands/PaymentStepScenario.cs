using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Common;
using ProtectYou.Application.Identity;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Identity;
using ProtectYou.Infrastructure.Persistence;
using ProtectYou.Infrastructure.Seeding;

namespace ProtectYou.Api.IntegrationTests.Commands;

/// <summary>
/// Shared set-up of the payment step tests (E34 to E36, T6.06): the reseeded demo data, bearer tokens for the seeded
/// users, the committed claim version and payment, and one POST helper. The claim is <c>UK-MOT-000182</c>: assigned to
/// adjuster A, with payment 1 <c>Requested</c> to a motor repairer.
/// </summary>
internal sealed class PaymentStepScenario(WorkbenchFactory factory)
{
    /// <summary>The claim with the waiting repairer payment.</summary>
    public const string ClaimNumberText = "UK-MOT-000182";

    /// <summary>The seeded waiting payment.</summary>
    public const int WaitingPayment = 1;

    public string Token(SeedUser user) =>
        factory.Services.GetRequiredService<ITokenIssuer>()
            .Issue(User.Create(user.Id, user.Username, user.Username, user.Role, _ => "not-a-hash")).AccessToken;

    /// <summary>The committed claim and its payments, read through the app's own store.</summary>
    public async Task<Claim> LoadClaimAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var loaded = await scope.ServiceProvider.GetRequiredService<IClaimStore>()
            .LoadAsync(ClaimNumber.Normalize(ClaimNumberText), TestContext.Current.CancellationToken);
        return loaded!.Claim;
    }

    /// <summary>The committed letters of the claim, by template.</summary>
    public async Task<IReadOnlyList<ProtectYou.Domain.Communications.Letter>> LettersAsync()
    {
        var claim = await LoadClaimAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>();
        return await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(
            db.Set<ProtectYou.Domain.Communications.Letter>().Where(l => l.ClaimId == claim.Id),
            TestContext.Current.CancellationToken);
    }

    /// <summary>Posts a payment step with the given headers; a null header is left out.</summary>
    public async Task<HttpResponseMessage> PostAsync(
        string step,
        int paymentNumber,
        string? bearer,
        string? key,
        int? version,
        string? json = null)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(
            HttpMethod.Post, new Uri($"/api/claims/{ClaimNumberText}/payments/{paymentNumber}/{step}", UriKind.Relative));
        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        if (version is { } v)
        {
            request.Headers.TryAddWithoutValidation("If-Match", $"\"{v}\"");
        }

        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    public static async Task<JsonObject> ProblemAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        Assert.Equal(expected, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        return JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!.AsObject();
    }

    public static string NewKey() => Guid.NewGuid().ToString("N");
}
