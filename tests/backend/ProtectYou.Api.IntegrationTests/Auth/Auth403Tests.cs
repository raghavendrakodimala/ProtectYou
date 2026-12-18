using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Auth;

/// <summary>
/// AUTH-403-ROLE (Task T8.02; design.md "Required authorization tests", Role x endpoint matrix, AC-04.2, DOM-63): a
/// Manager token on E06, E07 and E21 to E40 (22 endpoints) gets 403 <c>ROLE_NOT_PERMITTED</c> with the exact text. The
/// 403 is written by the app's authorization pipeline before binding, so the sample bodies need not be valid. Read-only:
/// one reseed per class.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class Auth403RoleTests(AuthSession session) : IClassFixture<AuthSession>
{
    [Theory]
    [MemberData(nameof(EndpointTable.AdjusterOnlyIds), MemberType = typeof(EndpointTable))]
    public async Task Manager_on_an_adjuster_only_endpoint_gets_403_ROLE_NOT_PERMITTED(string id)
    {
        var manager = await session.SignInAsync(AuthSession.Manager);

        using var response = await session.SendRowAsync(EndpointTable.ById(id), manager.Token);

        var body = await AuthSession.AssertProblemAsync(response, HttpStatusCode.Forbidden, "ROLE_NOT_PERMITTED");
        Assert.Equal("Claims Managers have view-only access.", (string?)body["detail"]);
    }
}

/// <summary>
/// AUTH-403-ASSIGNEE (Task T8.02; AC-28.1, AC-28.2, SEC-09, SEC-21, INV-03): adjuster B on UK-MOT-000123, assigned to
/// adjuster A, is refused 403 <c>NOT_ASSIGNEE</c> naming A on each assignee-only command and preview (E21, E22, E24 to
/// E28, E31 to E36: 13); the guard order (role, closed, assignment, status, input) lets the assignee guard win whatever
/// the status or the body. The sample bodies are well formed so binding never answers first. A fresh seed per test.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class Auth403AssigneeTests(TestDatabase database) : IAsyncLifetime
{
    private const string ClaimNumber = "UK-MOT-000123";
    private const string NorthsideMotors = "Northside Motors";
    private readonly AuthSession session = new(database);

    public static TheoryData<string> AssigneeOnlyIds { get; } =
        ["E21", "E22", "E24", "E25", "E26", "E27", "E28", "E31", "E32", "E33", "E34", "E35", "E36"];

    public ValueTask InitializeAsync() => session.InitializeAsync();

    public ValueTask DisposeAsync() => session.DisposeAsync();

    [Theory]
    [MemberData(nameof(AssigneeOnlyIds))]
    public async Task Non_assignee_gets_403_NOT_ASSIGNEE_naming_the_assignee(string id)
    {
        var a = await session.SignInAsync(AuthSession.AdjusterA);
        var b = await session.SignInAsync(AuthSession.AdjusterB);
        var row = EndpointTable.ById(id);
        var repairer = await session.RepairerIdAsync(a, "UK", NorthsideMotors);

        if (id is "E34" or "E35" or "E36")
        {
            // A real payment #1, created by the assignee, so the refusal is the assignment guard, not a missing payment.
            using var created = await session.PostJsonAsync(
                $"/api/claims/{ClaimNumber}/payments",
                a,
                Payment(repairer),
                await session.ETagAsync(a, ClaimNumber));
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        }

        var followUp = await session.FollowUpDateAsync(a);
        using var response = await session.SendAsync(
            new HttpMethod(row.Method),
            EndpointTable.PathOf(row, ClaimNumber),
            b.Token,
            BodyOf(id, repairer, followUp),
            row.Versioned ? await session.ETagAsync(b, ClaimNumber) : null);

        var body = await AuthSession.AssertProblemAsync(response, HttpStatusCode.Forbidden, "NOT_ASSIGNEE");
        Assert.Equal(
            $"Only {a.DisplayName} can do this. You can take over the claim with a reason, or add notes, messages and documents.",
            (string?)body["detail"]);
        Assert.Equal(a.Id.ToString(), (string?)body["assignee"]?["id"]);
        Assert.Equal(a.DisplayName, (string?)body["assignee"]?["displayName"]);
    }

    private static object Payment(Guid repairer) => new
    {
        costType = "Indemnity",
        payeeType = "Repairer",
        payeeId = repairer,
        expenseLabel = (string?)null,
        grossAmount = "1000.00",
        retryOfPaymentNumber = (int?)null,
    };

    private static JsonContent? BodyOf(string id, Guid repairer, string followUp) => id switch
    {
        "E21" => Json(new { costType = "Indemnity", newTotal = "3500" }),
        "E22" or "E33" => Json(Payment(repairer)),
        "E24" => Json(new { reason = "Auth test: asking for more information.", followUpDate = followUp }),
        "E26" => Json(new { coverageOverrideReason = (string?)null }),
        "E27" or "E36" => Json(new { reason = "Auth test: a reason of sufficient length." }),
        "E28" => Json(new { outcome = "Withdrawn", text = "Auth test: withdrawn by the claimant." }),
        "E31" => Json(new { followUpDate = followUp }),
        "E32" => Json(new { costType = "Indemnity", newTotal = "3500", reason = "Auth test: a reserve change reason." }),
        _ => null,
    };

    private static JsonContent Json(object body) => JsonContent.Create(body, options: JsonSerializerOptions.Web);
}

/// <summary>
/// AUTH-403-ASSIGNEE, the open side (Task T8.02; AC-28.2, AC-29.2, FR-44, FR-85, DOM-52): adjuster B on A's claim may
/// still append a note, a message or a document (E37 to E40: 201) and may take the claim over (E30: 200, B becomes the
/// assignee). A fresh seed per test.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class Auth403OpenToAnyAdjusterTests(TestDatabase database) : IAsyncLifetime
{
    private const string ClaimNumber = "UK-MOT-000123";
    private readonly AuthSession session = new(database);

    public static TheoryData<string> AppendIds { get; } = ["E37", "E38", "E39", "E40", "E45"];

    public ValueTask InitializeAsync() => session.InitializeAsync();

    public ValueTask DisposeAsync() => session.DisposeAsync();

    [Theory]
    [MemberData(nameof(AppendIds))]
    public async Task Non_assignee_may_append_to_the_claim(string id)
    {
        var b = await session.SignInAsync(AuthSession.AdjusterB);
        using var response = id switch
        {
            "E37" => await session.PostJsonAsync($"/api/claims/{ClaimNumber}/notes", b, new { text = "A note from adjuster B." }),
            "E38" => await session.PostMessageAsync(b, ClaimNumber, "outbound", await session.RepairerIdAsync(b, "UK", "Northside Motors")),
            "E39" => await session.PostMessageAsync(b, ClaimNumber, "inbound", await session.RepairerIdAsync(b, "UK", "Northside Motors")),
            "E45" => await session.PostJsonAsync($"/api/claims/{ClaimNumber}/claimant-emails", b, new { subject = "A subject.", text = "An email from adjuster B." }),
            _ => await session.UploadDocumentAsync(b, ClaimNumber),
        };

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Non_assignee_may_take_the_claim_over()
    {
        var b = await session.SignInAsync(AuthSession.AdjusterB);

        using var response = await session.PostJsonAsync(
            $"/api/claims/{ClaimNumber}/take-over",
            b,
            new { reason = "Auth test: taking over while A is away." },
            await session.ETagAsync(b, ClaimNumber));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await AuthSession.ReadAsync(response);
        Assert.Equal(b.Id.ToString(), (string?)body["assignee"]?["id"]);
    }
}
