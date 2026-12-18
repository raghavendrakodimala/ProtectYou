using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using ProtectYou.Api.IntegrationTests.Identity;

namespace ProtectYou.Api.IntegrationTests.Caseload;

/// <summary>Sends the caseload requests of the T5.03 to T5.05 tests.</summary>
internal static class CaseloadHttp
{
    public static async Task<HttpResponseMessage> GetAsync(HttpClient client, string path, string? bearer)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    public static async Task<JsonObject> BodyAsync(HttpResponseMessage response) =>
        JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!.AsObject();

    /// <summary>Every item of a paged list, following the pages (the shared test database holds other tests' claims).</summary>
    public static async Task<List<JsonNode>> AllItemsAsync(HttpClient client, string path, string bearer)
    {
        List<JsonNode> items = [];
        var separator = path.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        for (var page = 1; ; page++)
        {
            using var response = await GetAsync(client, $"{path}{separator}page={page}&pageSize=50", bearer);
            response.EnsureSuccessStatusCode();
            var body = await BodyAsync(response);
            items.AddRange(body["items"]!.AsArray().Select(i => i!));
            if (page * 50 >= (int)body["totalCount"]!)
            {
                return items;
            }
        }
    }

    public static async Task<(string Token, ProtectYou.Domain.Identity.User User)> NewUserAsync(
        IdentityWorkbenchFactory factory,
        HttpClient client,
        ProtectYou.Domain.SharedKernel.Role role = ProtectYou.Domain.SharedKernel.Role.Adjuster)
    {
        var (user, password) = await factory.CreateUserAsync(role);
        var token = await IdentityWorkbenchFactory.TokenAsync(client, user.Username, password);
        return (token, user);
    }
}
