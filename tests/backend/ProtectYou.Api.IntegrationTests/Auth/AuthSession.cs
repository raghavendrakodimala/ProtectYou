using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Auth;

/// <summary>A signed-in user: the token and the identity E01 returned.</summary>
/// <param name="Username">The user name.</param>
/// <param name="Token">The bearer token.</param>
/// <param name="ExpiresAt">When the token expires, on the host's clock.</param>
/// <param name="Id">The user id.</param>
/// <param name="DisplayName">The display name.</param>
public sealed record SignedIn(string Username, string Token, DateTimeOffset ExpiresAt, Guid Id, string DisplayName);

/// <summary>
/// A reseeded host, a client and the request helpers the AUTH test classes share. Used as an xUnit class fixture by the
/// read-only classes (one reseed per class) and created per test, from <c>IAsyncLifetime</c>, by the classes whose tests
/// change data (design.md "Demo data in integration tests", rule per test class).
/// </summary>
public class AuthSession(TestDatabase database) : IAsyncLifetime
{
    /// <summary>The seeded Adjuster who is assignee of UK-MOT-000123 and UK-MOT-000124.</summary>
    public const string AdjusterA = "adjuster.a";

    /// <summary>The second seeded Adjuster.</summary>
    public const string AdjusterB = "adjuster.b";

    /// <summary>The seeded Manager.</summary>
    public const string Manager = "manager";

    private readonly Dictionary<string, SignedIn> signedIn = [];
    private HttpClient? client;

    /// <summary>The host.</summary>
    public AuthWorkbenchFactory Factory { get; } = new(database);

    /// <summary>The host's clock.</summary>
    public Microsoft.Extensions.Time.Testing.FakeTimeProvider Clock => Factory.Clock;

    /// <summary>The client; no redirects.</summary>
    public HttpClient Client => client ?? throw new InvalidOperationException("The session is not initialised.");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public virtual async ValueTask InitializeAsync()
    {
        await Factory.ReseedAsync();
        client = Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
    }

    /// <inheritdoc />
    public virtual async ValueTask DisposeAsync()
    {
        client?.Dispose();
        await Factory.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    /// <summary>Signs a seeded user in through E01 (cached per user for the life of the session).</summary>
    /// <param name="username">The user name.</param>
    /// <returns>The signed-in user.</returns>
    public async Task<SignedIn> SignInAsync(string username)
    {
        if (signedIn.TryGetValue(username, out var cached))
        {
            return cached;
        }

        using var response = await Client.PostAsJsonAsync(
            new Uri("/api/auth/sign-in", UriKind.Relative),
            new { username, password = AuthWorkbenchFactory.DemoPassword },
            JsonSerializerOptions.Web,
            Cancellation);
        response.EnsureSuccessStatusCode();
        var body = await ReadAsync(response);
        var user = body["user"]!;
        var result = new SignedIn(
            username,
            (string)body["accessToken"]!,
            DateTimeOffset.Parse((string)body["expiresAt"]!, System.Globalization.CultureInfo.InvariantCulture),
            Guid.Parse((string)user["id"]!),
            (string)user["displayName"]!);
        signedIn[username] = result;
        return result;
    }

    /// <summary>Sends a request. A POST gets a fresh <c>Idempotency-Key</c> unless one is given.</summary>
    /// <param name="method">The method.</param>
    /// <param name="path">The path and query.</param>
    /// <param name="token">The bearer token, or null for none.</param>
    /// <param name="content">The body, or null.</param>
    /// <param name="ifMatch">The <c>If-Match</c> value, or null.</param>
    /// <param name="idempotencyKey">The <c>Idempotency-Key</c>, or null for a new one on a POST.</param>
    /// <returns>The response.</returns>
    public async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string path,
        string? token,
        HttpContent? content = null,
        string? ifMatch = null,
        string? idempotencyKey = null)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative)) { Content = content };
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (ifMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        if (method == HttpMethod.Post)
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey ?? Guid.NewGuid().ToString());
        }

        return await Client.SendAsync(request, Cancellation);
    }

    /// <summary>Sends a sample request of a table row with the given token.</summary>
    /// <param name="row">The row.</param>
    /// <param name="token">The bearer token, or null.</param>
    /// <returns>The response.</returns>
    public async Task<HttpResponseMessage> SendRowAsync(EndpointRow row, string? token)
    {
        using var request = EndpointTable.SampleRequest(row);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await Client.SendAsync(request, Cancellation);
    }

    /// <summary>A GET with a token.</summary>
    /// <param name="path">The path.</param>
    /// <param name="user">The user.</param>
    /// <returns>The response.</returns>
    public Task<HttpResponseMessage> GetAsync(string path, SignedIn user) =>
        SendAsync(HttpMethod.Get, path, user.Token);

    /// <summary>A POST of a JSON body with a token and, for a versioned command, the claim's current <c>If-Match</c>.</summary>
    /// <param name="path">The path.</param>
    /// <param name="user">The user.</param>
    /// <param name="body">The body, serialised with the web defaults, or null.</param>
    /// <param name="ifMatch">The <c>If-Match</c> value, or null.</param>
    /// <param name="idempotencyKey">The key, or null for a new one.</param>
    /// <returns>The response.</returns>
    public Task<HttpResponseMessage> PostJsonAsync(string path, SignedIn user, object? body, string? ifMatch = null, string? idempotencyKey = null) =>
        SendAsync(
            HttpMethod.Post,
            path,
            user.Token,
            body is null ? null : JsonContent.Create(body, options: JsonSerializerOptions.Web),
            ifMatch,
            idempotencyKey);

    /// <summary>The claim's current <c>ETag</c> through E11.</summary>
    /// <param name="user">The user.</param>
    /// <param name="claimNumber">The claim number.</param>
    /// <returns>The <c>ETag</c> value, quotes included.</returns>
    public async Task<string> ETagAsync(SignedIn user, string claimNumber)
    {
        using var response = await GetAsync($"/api/claims/{claimNumber}", user);
        response.EnsureSuccessStatusCode();
        return response.Headers.ETag!.ToString();
    }

    /// <summary>Reads a JSON response body.</summary>
    /// <param name="response">The response.</param>
    /// <returns>The body.</returns>
    public static async Task<JsonNode> ReadAsync(HttpResponseMessage response)
    {
        ArgumentNullException.ThrowIfNull(response);

        var raw = await response.Content.ReadAsStringAsync(Cancellation);
        return JsonNode.Parse(raw) ?? throw new InvalidOperationException("The response has no JSON body.");
    }

    /// <summary>Asserts a <c>ProblemDetails</c> refusal: status, media type and <c>code</c>.</summary>
    /// <param name="response">The response.</param>
    /// <param name="status">The expected status.</param>
    /// <param name="code">The expected <c>code</c>.</param>
    /// <returns>The body.</returns>
    public static async Task<JsonNode> AssertProblemAsync(HttpResponseMessage response, System.Net.HttpStatusCode status, string code)
    {
        ArgumentNullException.ThrowIfNull(response);

        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await ReadAsync(response);
        Assert.Equal(code, (string?)body["code"]);
        return body;
    }

    /// <summary>The first repairer of a market (E04), by name when given.</summary>
    /// <param name="user">The user.</param>
    /// <param name="market">The market code.</param>
    /// <param name="name">The name to find, or null for the first.</param>
    /// <returns>The repairer's id.</returns>
    public async Task<Guid> RepairerIdAsync(SignedIn user, string market, string? name = null)
    {
        using var response = await GetAsync($"/api/reference/repairers?market={market}", user);
        response.EnsureSuccessStatusCode();
        var items = (await ReadAsync(response)).AsArray();
        var item = name is null ? items[0]! : items.First(i => (string?)i!["name"] == name)!;
        return Guid.Parse((string)item["id"]!);
    }

    /// <summary>A follow-up date a week after the business date (E03), as the wire date.</summary>
    /// <param name="user">The user.</param>
    /// <returns>The date, <c>yyyy-MM-dd</c>.</returns>
    public async Task<string> FollowUpDateAsync(SignedIn user)
    {
        using var response = await GetAsync("/api/reference", user);
        response.EnsureSuccessStatusCode();
        var today = DateOnly.Parse((string)(await ReadAsync(response))["businessToday"]!, System.Globalization.CultureInfo.InvariantCulture);
        return today.AddDays(7).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>The first vendor of a market (E05).</summary>
    /// <param name="user">The user.</param>
    /// <param name="market">The market code.</param>
    /// <returns>The vendor's id.</returns>
    public async Task<Guid> VendorIdAsync(SignedIn user, string market)
    {
        using var response = await GetAsync($"/api/reference/vendors?market={market}", user);
        response.EnsureSuccessStatusCode();
        return Guid.Parse((string)(await ReadAsync(response)).AsArray()[0]!["id"]!);
    }

    /// <summary>A small allowed file and a document type from the reference data (E03), for the upload endpoints.</summary>
    /// <param name="user">The user.</param>
    /// <returns>The document type code, the content type, the bytes and a file name.</returns>
    public async Task<(string DocumentType, string ContentType, byte[] Bytes, string FileName)> SampleFileAsync(SignedIn user)
    {
        using var response = await GetAsync("/api/reference", user);
        response.EnsureSuccessStatusCode();
        var reference = await ReadAsync(response);
        var documentType = (string)reference["documentTypes"]!.AsArray()[0]!["code"]!;
        var allowed = reference["allowedContentTypes"]!.AsArray().Select(n => (string)n!).ToList();
        var contentType = allowed.Contains("application/pdf") ? "application/pdf" : allowed[0];
        byte[] bytes = contentType switch
        {
            "application/pdf" => "%PDF-1.4\n1 0 obj\n<<>>\nendobj\ntrailer\n<<>>\n%%EOF\n"u8.ToArray(),
            "image/png" => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0],
            "image/jpeg" => [0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10, 0x4A, 0x46, 0x49, 0x46, 0, 0xFF, 0xD9],
            _ => "sample"u8.ToArray(),
        };
        return (documentType, contentType, bytes, "sample" + (contentType == "application/pdf" ? ".pdf" : ".bin"));
    }

    /// <summary>Uploads a document through E40.</summary>
    /// <param name="user">The user.</param>
    /// <param name="claimNumber">The claim number.</param>
    /// <returns>The response.</returns>
    public async Task<HttpResponseMessage> UploadDocumentAsync(SignedIn user, string claimNumber)
    {
        var (documentType, contentType, bytes, fileName) = await SampleFileAsync(user);
        var form = new MultipartFormDataContent
        {
            { new StringContent(documentType), "documentType" },
            { new StringContent(claimNumber), "confirmedClaimNumber" },
        };
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(file, "file", fileName);
        return await SendAsync(HttpMethod.Post, $"/api/claims/{claimNumber}/documents", user.Token, form);
    }

    /// <summary>Sends a message through E38 (outbound) or E39 (inbound), no files.</summary>
    /// <param name="user">The user.</param>
    /// <param name="claimNumber">The claim number.</param>
    /// <param name="direction"><c>outbound</c> or <c>inbound</c>.</param>
    /// <param name="repairerId">The repairer id.</param>
    /// <returns>The response.</returns>
    public Task<HttpResponseMessage> PostMessageAsync(SignedIn user, string claimNumber, string direction, Guid repairerId)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(repairerId.ToString()), "repairerId" },
            { new StringContent("Message for the auth tests."), "text" },
            { new StringContent(string.Empty), "confirmedClaimNumber" },
        };
        return SendAsync(HttpMethod.Post, $"/api/claims/{claimNumber}/messages/{direction}", user.Token, form);
    }
}
