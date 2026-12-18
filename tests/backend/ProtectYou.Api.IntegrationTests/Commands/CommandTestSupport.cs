using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Identity;
using ProtectYou.Domain.Identity;
using ProtectYou.Infrastructure.Seeding;

namespace ProtectYou.Api.IntegrationTests.Commands;

/// <summary>
/// Shared plumbing of the reason-command tests (T6.08): tokens for the seeded users, a POST with the command headers,
/// and the few raw reads that prove what was stored. T6.01 (<c>PickUpTests</c>) keeps its own <c>CommandTestHost</c>;
// the two helpers have distinct type names.
/// </summary>
internal static class CommandTestSupport
{
    public static string Token(WorkbenchFactory factory, SeedUser user) =>
        factory.Services.GetRequiredService<ITokenIssuer>()
            .Issue(User.Create(user.Id, user.Username, user.DisplayName, user.Role, _ => "not-a-hash")).AccessToken;

    /// <summary>Posts a command; a null token, version or key leaves that header out.</summary>
    public static async Task<HttpResponseMessage> PostAsync(
        WorkbenchFactory factory, string route, string? token, int? version, string? key, string? rawBody)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(route, UriKind.Relative));
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (version is { } v)
        {
            request.Headers.TryAddWithoutValidation("If-Match", string.Create(CultureInfo.InvariantCulture, $"\"{v}\""));
        }

        if (key is not null)
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        }

        if (rawBody is not null)
        {
            request.Content = new StringContent(rawBody, Encoding.UTF8, "application/json");
        }

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    public static string ReasonBody(string reason) => new JsonObject { ["reason"] = reason }.ToJsonString();

    public static async Task<JsonObject> ReadJsonAsync(HttpResponseMessage response) =>
        JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!.AsObject();

    public static async Task<long> ScalarAsync(NpgsqlConnection connection, string sql, params (string Name, object Value)[] parameters)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return Convert.ToInt64(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), CultureInfo.InvariantCulture);
    }

    public static async Task<string?> TextAsync(NpgsqlConnection connection, string sql, params (string Name, object Value)[] parameters)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return await command.ExecuteScalarAsync(TestContext.Current.CancellationToken) as string;
    }

    public static async Task<int> VersionAsync(NpgsqlConnection connection, string claimNumber) =>
        (int)await ScalarAsync(connection, "select version from claims.claims where claim_number = @n", ("n", claimNumber));

    public static Task<long> EventCountAsync(NpgsqlConnection connection, string claimNumber, string eventType) =>
        ScalarAsync(
            connection,
            "select count(*) from audit.audit_events a join claims.claims c on c.id = a.claim_id where c.claim_number = @n and a.event_type = @t",
            ("n", claimNumber),
            ("t", eventType));
}
