using System.Collections.Frozen;
using System.Text.RegularExpressions;

namespace ProtectYou.Api.IntegrationTests.Auth;

/// <summary>
/// One row of the endpoint table (design.md "Endpoint catalogue" E01 to E40, MVP; Role x endpoint matrix; LLD-H54 H54-4
/// "Policy names" and "Timeouts"). One table drives every AUTH set (AUTH-401, AUTH-403-ROLE, AUTH-403-ASSIGNEE,
/// AUTH-ALLOW, AUTH-COVERAGE) and RATE-COVERAGE, so no endpoint can be missed (Required authorization tests).
/// </summary>
/// <param name="Id">The catalogue id, <c>E01</c> to <c>E40</c>.</param>
/// <param name="Method">The HTTP method.</param>
/// <param name="Pattern">The route as the catalogue writes it, with <c>{claimNumber}</c>, <c>{documentId}</c>, <c>{letterId}</c>, <c>{paymentNumber}</c>.</param>
/// <param name="Authorization">The policy: <c>Anonymous</c>, <c>Authenticated</c> or <c>AdjusterOnly</c>.</param>
/// <param name="RateLimitPolicy">The one named rate-limit policy of the endpoint (H54-4).</param>
/// <param name="TimeoutPolicy">The request-timeout policy name (<c>default</c>, <c>uploads</c> or <c>download</c>).</param>
/// <param name="Body">The shape of the request body.</param>
public sealed record EndpointRow(string Id, string Method, string Pattern, string Authorization, string RateLimitPolicy, string TimeoutPolicy, BodyKind Body)
{
    /// <summary>True for the endpoints that need <c>If-Match</c> and <c>Idempotency-Key</c> (E23 to E36).</summary>
    public bool Versioned => int.Parse(Id.AsSpan(1), System.Globalization.CultureInfo.InvariantCulture) is >= 23 and <= 36;

    /// <inheritdoc />
    public override string ToString() => Id;
}

/// <summary>The body a sample request to an endpoint carries.</summary>
public enum BodyKind
{
    /// <summary>No body (GET, or a command without a request type).</summary>
    None,

    /// <summary>A JSON body.</summary>
    Json,

    /// <summary>A multipart form (E38 to E40).</summary>
    Multipart,
}

/// <summary>The endpoint table and the helpers every AUTH test class shares.</summary>
public static partial class EndpointTable
{
    /// <summary>The claim number used in sample requests.</summary>
    public const string SampleClaimNumber = "UK-MOT-000123";

    private const string Anonymous = "Anonymous";
    private const string Authenticated = "Authenticated";
    private const string AdjusterOnly = "AdjusterOnly";
    private const string ManagerOnly = "ManagerOnly";
    private const string Claims = "/api/claims/{claimNumber}";

    /// <summary>The 40 MVP endpoints, E01 to E40, in catalogue order.</summary>
    public static IReadOnlyList<EndpointRow> Rows { get; } =
    [
        new("E01", "POST", "/api/auth/sign-in", Anonymous, "sign-in", "default", BodyKind.Json),
        new("E02", "GET", "/api/me", Authenticated, "reads", "default", BodyKind.None),
        new("E03", "GET", "/api/reference", Authenticated, "reads", "default", BodyKind.None),
        new("E04", "GET", "/api/reference/repairers", Authenticated, "reads", "default", BodyKind.None),
        new("E05", "GET", "/api/reference/vendors", Authenticated, "reads", "default", BodyKind.None),
        new("E06", "GET", "/api/caseload/mine", AdjusterOnly, "reads", "default", BodyKind.None),
        new("E07", "GET", "/api/caseload/unassigned", AdjusterOnly, "reads", "default", BodyKind.None),
        new("E08", "GET", "/api/caseload/open", Authenticated, "reads", "default", BodyKind.None),
        new("E09", "GET", "/api/caseload/open/summary", Authenticated, "reads", "default", BodyKind.None),
        new("E10", "GET", "/api/caseload/closed", Authenticated, "reads", "default", BodyKind.None),
        new("E11", "GET", Claims, Authenticated, "reads", "default", BodyKind.None),
        new("E12", "GET", Claims + "/history", Authenticated, "reads", "default", BodyKind.None),
        new("E13", "GET", Claims + "/reserve-movements", Authenticated, "reads", "default", BodyKind.None),
        new("E14", "GET", Claims + "/payments", Authenticated, "reads", "default", BodyKind.None),
        new("E15", "GET", Claims + "/documents", Authenticated, "reads", "default", BodyKind.None),
        new("E16", "GET", Claims + "/documents/{documentId}/content", Authenticated, "reads", "download", BodyKind.None),
        new("E17", "GET", Claims + "/messages", Authenticated, "reads", "default", BodyKind.None),
        new("E18", "GET", Claims + "/notes", Authenticated, "reads", "default", BodyKind.None),
        new("E19", "GET", Claims + "/letters", Authenticated, "reads", "default", BodyKind.None),
        new("E20", "GET", Claims + "/letters/{letterId}", Authenticated, "reads", "default", BodyKind.None),
        new("E21", "POST", Claims + "/reserves/preview", AdjusterOnly, "commands", "default", BodyKind.Json),
        new("E22", "POST", Claims + "/payments/preview", AdjusterOnly, "commands", "default", BodyKind.Json),
        new("E23", "POST", Claims + "/pick-up", AdjusterOnly, "commands", "default", BodyKind.None),
        new("E24", "POST", Claims + "/ask-for-information", AdjusterOnly, "commands", "default", BodyKind.Json),
        new("E25", "POST", Claims + "/information-received", AdjusterOnly, "commands", "default", BodyKind.None),
        new("E26", "POST", Claims + "/approve", AdjusterOnly, "commands", "default", BodyKind.Json),
        new("E27", "POST", Claims + "/back-to-assessment", AdjusterOnly, "commands", "default", BodyKind.Json),
        new("E28", "POST", Claims + "/close", AdjusterOnly, "commands", "default", BodyKind.Json),
        new("E29", "POST", Claims + "/reopen", AdjusterOnly, "commands", "default", BodyKind.Json),
        new("E30", "POST", Claims + "/take-over", AdjusterOnly, "commands", "default", BodyKind.Json),
        new("E31", "POST", Claims + "/follow-up-date", AdjusterOnly, "commands", "default", BodyKind.Json),
        new("E32", "POST", Claims + "/reserves", AdjusterOnly, "commands", "default", BodyKind.Json),
        new("E33", "POST", Claims + "/payments", AdjusterOnly, "commands", "default", BodyKind.Json),
        new("E34", "POST", Claims + "/payments/{paymentNumber}/send", AdjusterOnly, "commands", "default", BodyKind.None),
        new("E35", "POST", Claims + "/payments/{paymentNumber}/simulate-rejection", AdjusterOnly, "commands", "default", BodyKind.None),
        new("E36", "POST", Claims + "/payments/{paymentNumber}/cancel", AdjusterOnly, "commands", "default", BodyKind.Json),
        new("E37", "POST", Claims + "/notes", AdjusterOnly, "commands", "default", BodyKind.Json),
        new("E38", "POST", Claims + "/messages/outbound", AdjusterOnly, "uploads", "uploads", BodyKind.Multipart),
        new("E39", "POST", Claims + "/messages/inbound", AdjusterOnly, "uploads", "uploads", BodyKind.Multipart),
        new("E40", "POST", Claims + "/documents", AdjusterOnly, "uploads", "uploads", BodyKind.Multipart),

        // Stretch endpoints (LD-18), each added by its stretch task.
        new("E41", "GET", "/api/dashboard", ManagerOnly, "reads", "default", BodyKind.None), // S1, TS1.01

        // Stretch 2 payment approval (Manager only; E41 and E45 belong to S1 and S3).
        new("E42", "GET", "/api/approvals", ManagerOnly, "reads", "default", BodyKind.None),
        new("E43", "POST", "/api/approvals/{claimNumber}/{paymentNumber}/approve", ManagerOnly, "commands", "default", BodyKind.None),
        new("E44", "POST", "/api/approvals/{claimNumber}/{paymentNumber}/reject", ManagerOnly, "commands", "default", BodyKind.Json),
        new("E45", "POST", Claims + "/claimant-emails", AdjusterOnly, "commands", "default", BodyKind.Json), // S3
    ];

    /// <summary>The endpoint that is anonymous by design (E01); the others need a token.</summary>
    public static EndpointRow SignIn => ById("E01");

    /// <summary>The 39 endpoints that need a token, E02 to E40 (AUTH-401).</summary>
    public static IReadOnlyList<EndpointRow> TokenRows { get; } = [.. Rows.Where(r => r.Authorization != Anonymous)];

    /// <summary>The endpoints a Manager is refused on: E06, E07, E21 to E40 (AUTH-403-ROLE, 22).</summary>
    public static IReadOnlyList<EndpointRow> AdjusterOnlyRows { get; } = [.. Rows.Where(r => r.Authorization == AdjusterOnly)];

    /// <summary>The shared reads both roles may call: E02 to E05 and E08 to E20 (AUTH-ALLOW, 17).</summary>
    public static IReadOnlyList<EndpointRow> SharedReadRows { get; } =
        [.. Rows.Where(r => r.Authorization == Authenticated)];

    /// <summary>Theory data of the 39 token-needing endpoints, by id.</summary>
    public static TheoryData<string> TokenIds => ToData(TokenRows);

    /// <summary>Theory data of the 22 role-restricted endpoints, by id.</summary>
    public static TheoryData<string> AdjusterOnlyIds => ToData(AdjusterOnlyRows);

    /// <summary>Theory data of the 17 shared reads, by id.</summary>
    public static TheoryData<string> SharedReadIds => ToData(SharedReadRows);

    private static readonly FrozenDictionary<string, EndpointRow> ByIdMap = Rows.ToFrozenDictionary(r => r.Id);

    /// <summary>Finds a row by its catalogue id.</summary>
    /// <param name="id">The id, <c>E01</c> to <c>E40</c>.</param>
    /// <returns>The row.</returns>
    public static EndpointRow ById(string id) => ByIdMap[id];

    /// <summary>The route as the framework reports it, with every parameter (and its constraint) reduced to <c>{}</c>.</summary>
    /// <param name="pattern">A route pattern, constraints allowed.</param>
    /// <returns>The normalised pattern, compared case-insensitively.</returns>
    public static string Normalise(string pattern) => RouteParameter().Replace(pattern, "{}").TrimEnd('/');

    /// <summary>The concrete path of a row.</summary>
    /// <param name="row">The row.</param>
    /// <param name="claimNumber">The claim number.</param>
    /// <param name="documentId">The document id.</param>
    /// <param name="letterId">The letter id.</param>
    /// <param name="paymentNumber">The payment number.</param>
    /// <returns>The path, with <c>?market=UK</c> on E04 and E05 (the required query).</returns>
    public static string PathOf(
        EndpointRow row,
        string claimNumber = SampleClaimNumber,
        Guid? documentId = null,
        Guid? letterId = null,
        int paymentNumber = 1)
    {
        ArgumentNullException.ThrowIfNull(row);

        var path = row.Pattern
            .Replace("{claimNumber}", claimNumber, StringComparison.Ordinal)
            .Replace("{documentId}", (documentId ?? Guid.Empty).ToString(), StringComparison.Ordinal)
            .Replace("{letterId}", (letterId ?? Guid.Empty).ToString(), StringComparison.Ordinal)
            .Replace("{paymentNumber}", paymentNumber.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        return row.Id is "E04" or "E05" ? path + "?market=UK" : path;
    }

    /// <summary>A request with a sample body and no credentials: enough to reach authentication and authorization, which run before binding.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The request.</returns>
    public static HttpRequestMessage SampleRequest(EndpointRow row)
    {
        ArgumentNullException.ThrowIfNull(row);

        var request = new HttpRequestMessage(new HttpMethod(row.Method), new Uri(PathOf(row), UriKind.Relative));
        switch (row.Body)
        {
            case BodyKind.Json:
                request.Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json");
                break;
            case BodyKind.Multipart:
                request.Content = new MultipartFormDataContent { { new StringContent(string.Empty), "text" } };
                break;
            default:
                break;
        }

        if (row.Versioned)
        {
            request.Headers.TryAddWithoutValidation("If-Match", "\"1\"");
        }

        if (row.Method == "POST")
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", Guid.NewGuid().ToString());
        }

        return request;
    }

    private static TheoryData<string> ToData(IEnumerable<EndpointRow> rows)
    {
        var data = new TheoryData<string>();
        foreach (var row in rows)
        {
            data.Add(row.Id);
        }

        return data;
    }

    [GeneratedRegex(@"\{[^}]*\}")]
    private static partial Regex RouteParameter();
}
