using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Identity;
using ProtectYou.Domain.Identity;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Seeding;

namespace ProtectYou.Api.IntegrationTests.Commands;

/// <summary>
/// Shared helpers of the versioned-command tests (T6.03): a signed token per seeded user, the claim's stored version, one
/// command request with its headers, and constant read SQL over <c>protectyou_test</c>. Test code only.
/// </summary>
internal sealed class ClaimCommandHost(WebApplicationFactory<Program> factory, TestDatabase database)
{
    public const string ApproveAction = "approve";
    public const string BackAction = "back-to-assessment";

    public string AdjusterA => Token(SeedScenarioCatalogue.AdjusterA.Id, "adjuster.a", Role.Adjuster);

    public string AdjusterB => Token(SeedScenarioCatalogue.AdjusterB.Id, "adjuster.b", Role.Adjuster);

    public string Manager => Token(SeedScenarioCatalogue.Manager.Id, "manager", Role.Manager);

    public string Token(Guid id, string username, Role role) =>
        factory.Services.GetRequiredService<ITokenIssuer>()
            .Issue(User.Create(id, username, username, role, _ => "not-a-hash")).AccessToken;

    public async Task<int> VersionAsync(string claimNumber)
    {
        await using var connection = await database.OpenConnectionAsync();
        return Convert.ToInt32(
            await TestDatabase.ScalarAsync(connection, null, "select version from claims.claims where claim_number = @n", ("n", claimNumber)),
            System.Globalization.CultureInfo.InvariantCulture);
    }

    public async Task<object?> ScalarAsync(string sql, params (string Name, object? Value)[] parameters)
    {
        await using var connection = await database.OpenConnectionAsync();
        return await TestDatabase.ScalarAsync(connection, null, sql, parameters);
    }

    public async Task<long> CountAsync(string sql, params (string Name, object? Value)[] parameters) =>
        Convert.ToInt64(await ScalarAsync(sql, parameters), System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>One command request; a null header or token is left out.</summary>
    public async Task<HttpResponseMessage> PostAsync(
        string claimNumber,
        string action,
        string? json,
        string? bearer,
        string? key,
        int? version)
    {
        using var client = factory is WorkbenchFactory own ? own.CreateClient() : factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"/api/claims/{claimNumber}/{action}", UriKind.Relative));
        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        if (version is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
        }

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    public static async Task<JsonObject> BodyAsync(HttpResponseMessage response) =>
        JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!.AsObject();

    public static string NewKey() => Guid.NewGuid().ToString("N");
}
