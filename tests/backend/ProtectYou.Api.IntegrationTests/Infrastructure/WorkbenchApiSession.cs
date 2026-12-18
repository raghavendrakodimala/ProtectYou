using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace ProtectYou.Api.IntegrationTests.Infrastructure;

/// <summary>
/// A signed-in caller of the API under test (design.md "Endpoint catalogue": E01 sign-in, bearer token, <c>If-Match</c>
/// and <c>Idempotency-Key</c> on versioned commands). Tests read the JSON the API returns as <see cref="JsonElement"/>
/// (camelCase names of the wire contract), so they depend on the contract and not on server types. One session per
/// signed-in user and per <see cref="HttpClient"/> (rate limits are partitioned by user). Used by the T8.04, T8.05 and
/// T8.09 tests.
/// </summary>
internal sealed class WorkbenchApiSession
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly HttpClient client;

    private WorkbenchApiSession(HttpClient client) => this.client = client;

    /// <summary>Signs in through E01 and sets the bearer token on <paramref name="client"/>.</summary>
    /// <param name="client">A client dedicated to this session.</param>
    /// <param name="username">A seeded user name.</param>
    /// <param name="password">The demo password from the host's configuration.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The session.</returns>
    public static async Task<WorkbenchApiSession> SignInAsync(HttpClient client, string username, string password, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(client);

        using var response = await client.PostAsJsonAsync("/api/auth/sign-in", new { username, password }, Json, ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var token = body.RootElement.GetProperty("accessToken").GetString();
        Assert.False(string.IsNullOrEmpty(token));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return new WorkbenchApiSession(client);
    }

    /// <summary>A GET.</summary>
    /// <param name="path">The path and query.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The response.</returns>
    public async Task<ApiResponse> GetAsync(string path, CancellationToken ct)
    {
        using var response = await client.GetAsync(path, ct);
        return await ApiResponse.ReadAsync(response, ct);
    }

    /// <summary>
    /// A POST with a JSON body. A versioned command passes <paramref name="version"/> (sent as <c>If-Match</c>); every
    /// call carries a fresh <c>Idempotency-Key</c> unless one is given. Previews pass <paramref name="withKey"/> false.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <param name="body">The request body, or null.</param>
    /// <param name="version">The claim version for <c>If-Match</c>, or null for none.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <param name="idempotencyKey">A key to reuse, or null for a fresh one.</param>
    /// <param name="withKey">Whether to send an <c>Idempotency-Key</c>.</param>
    /// <returns>The response.</returns>
    public async Task<ApiResponse> PostAsync(string path, object? body, int? version, CancellationToken ct, string? idempotencyKey = null, bool withKey = true)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: Json);
        }

        if (version is { } v)
        {
            request.Headers.TryAddWithoutValidation("If-Match", "\"" + v.ToString(CultureInfo.InvariantCulture) + "\"");
        }

        if (withKey)
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey ?? Guid.NewGuid().ToString("N"));
        }

        using var response = await client.SendAsync(request, ct);
        return await ApiResponse.ReadAsync(response, ct);
    }
}

/// <summary>An API answer: status, parsed JSON body (when there is one) and the headers the tests read.</summary>
/// <param name="Status">The status code.</param>
/// <param name="Body">The JSON body, or an undefined element when there is none.</param>
/// <param name="ETag">The raw <c>ETag</c> header, or null.</param>
/// <param name="Location">The <c>Location</c> header, or null.</param>
internal sealed record ApiResponse(HttpStatusCode Status, JsonElement Body, string? ETag, string? Location)
{
    /// <summary>The claim version in the <c>ETag</c> (quotes removed).</summary>
    public int Version => int.Parse(ETag!.Trim('"'), CultureInfo.InvariantCulture);

    /// <summary>Reads a response.</summary>
    /// <param name="response">The response.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The read answer.</returns>
    public static async Task<ApiResponse> ReadAsync(HttpResponseMessage response, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(response);

        var text = await response.Content.ReadAsStringAsync(ct);
        var body = default(JsonElement);
        if (!string.IsNullOrWhiteSpace(text) && response.Content.Headers.ContentType?.MediaType is { } type && type.Contains("json", StringComparison.OrdinalIgnoreCase))
        {
            using var document = JsonDocument.Parse(text);
            body = document.RootElement.Clone();
        }

        return new ApiResponse(response.StatusCode, body, response.Headers.ETag?.Tag, response.Headers.Location?.OriginalString);
    }
}
