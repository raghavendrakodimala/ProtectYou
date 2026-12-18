using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Identity;
using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Identity;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Persistence;
using ProtectYou.Infrastructure.Seeding;

namespace ProtectYou.Api.IntegrationTests.Commands;

/// <summary>
/// Task T6.04, E21 preview a new reserve total (SQ-03, LD-06, LD-19; FR-50, FR-52; AC-32.x; SEC-21): the figures, the
/// no-change answer, 400 for an unknown cost type or a malformed body, 401, Manager 403, <c>NOT_ASSIGNEE</c> 403, closed
/// 409, floor and amount 422, and that a preview saves nothing and needs no headers. Every test only reads (a preview
/// stores nothing), so the demo data is seeded once per class.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class ReserveTests(ReserveTests.Host host) : IClassFixture<ReserveTests.Host>
{
    private const string Route = "/api/claims/{0}/reserves/preview";

    /// <summary>The seeded in-assessment claim of adjuster.a: Indemnity reserve GBP 2,500.00, nothing paid.</summary>
    private const string OpenClaim = "UK-MOT-000124";

    /// <summary>The seeded approved claim of adjuster.a: Indemnity GBP 1,900.00 requested and waiting.</summary>
    private const string ClaimWithWaitingPayment = "UK-MOT-000182";

    private const string ClosedClaim = "UK-MOT-000101";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_higher_total_gives_an_Adjustment_with_delta_new_total_and_floor_and_no_headers_are_needed()
    {
        using var response = await host.PostAsync(OpenClaim, host.AdjusterA, """{"costType":"Indemnity","newTotal":"3000.00"}""");

        var body = await BodyAsync(response, HttpStatusCode.OK);
        Assert.Equal(["kind", "delta", "newTotal", "floor", "noChange"], body.Select(p => p.Key).ToArray());
        Assert.Equal("Adjustment", (string?)body["kind"]);
        Assert.Equal("500.00", (string?)body["delta"]!["amount"]);
        Assert.Equal("GBP", (string?)body["delta"]!["currency"]);
        Assert.Equal("3000.00", (string?)body["newTotal"]!["amount"]);
        Assert.Equal("0.00", (string?)body["floor"]!["amount"]);
        Assert.False((bool)body["noChange"]!);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Null(response.Headers.ETag);
    }

    [Fact]
    public async Task A_lower_total_gives_a_negative_delta()
    {
        using var response = await host.PostAsync(OpenClaim, host.AdjusterA, """{"costType":"Indemnity","newTotal":"2000.00"}""");

        var body = await BodyAsync(response, HttpStatusCode.OK);
        Assert.Equal("Adjustment", (string?)body["kind"]);
        Assert.Equal("-500.00", (string?)body["delta"]!["amount"]);
    }

    [Fact]
    public async Task The_first_total_of_a_cost_type_is_an_Initial_movement()
    {
        using var response = await host.PostAsync(OpenClaim, host.AdjusterA, """{"costType":"Expense","newTotal":"250"}""");

        var body = await BodyAsync(response, HttpStatusCode.OK);
        Assert.Equal("Initial", (string?)body["kind"]);
        Assert.Equal("250.00", (string?)body["delta"]!["amount"]);
        Assert.Equal("250.00", (string?)body["newTotal"]!["amount"]);
    }

    [Fact]
    public async Task The_same_total_is_a_200_no_change_with_no_kind_and_no_delta()
    {
        using var response = await host.PostAsync(OpenClaim, host.AdjusterA, """{"costType":"Indemnity","newTotal":"2500.00"}""");

        var body = await BodyAsync(response, HttpStatusCode.OK);
        Assert.Null(body["kind"]);
        Assert.Null(body["delta"]);
        Assert.Equal("2500.00", (string?)body["newTotal"]!["amount"]);
        Assert.True((bool)body["noChange"]!);
    }

    [Fact]
    public async Task A_preview_saves_nothing()
    {
        var before = await host.CountsAsync();

        using var changed = await host.PostAsync(OpenClaim, host.AdjusterA, """{"costType":"Indemnity","newTotal":"3000.00"}""");
        using var same = await host.PostAsync(OpenClaim, host.AdjusterA, """{"costType":"Indemnity","newTotal":"2500.00"}""");
        using var refused = await host.PostAsync(OpenClaim, host.AdjusterA, """{"costType":"Indemnity","newTotal":"abc"}""");

        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.Equal(HttpStatusCode.OK, same.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        Assert.Equal(before, await host.CountsAsync());
    }

    [Fact]
    public async Task The_claim_number_is_case_insensitive()
    {
        using var response = await host.PostAsync(OpenClaim.ToLowerInvariant(), host.AdjusterA, """{"costType":"Indemnity","newTotal":"3000.00"}""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("""{"costType":"Cheque","newTotal":"100.00"}""", "costType")]
    [InlineData("""{"costType":"0","newTotal":"100.00"}""", "costType")]
    [InlineData("""{"costType":"indemnity","newTotal":"100.00"}""", "costType")]
    [InlineData("""{"newTotal":"100.00"}""", "costType")]
    [InlineData("""{"costType":"Indemnity"}""", "newTotal")]
    public async Task An_unknown_or_missing_field_gets_400_VALIDATION_FAILED_naming_the_field(string json, string field)
    {
        using var response = await host.PostAsync(OpenClaim, host.AdjusterA, json);

        var body = await BodyAsync(response, HttpStatusCode.BadRequest);
        Assert.Equal("VALIDATION_FAILED", (string?)body["code"]);
        Assert.True(body["errors"]!.AsObject().ContainsKey(field));
    }

    [Theory]
    [InlineData("{not json")]
    [InlineData("""{"costType":7,"newTotal":"100.00"}""")]
    public async Task A_malformed_body_gets_400(string json)
    {
        using var response = await host.PostAsync(OpenClaim, host.AdjusterA, json);

        var body = await BodyAsync(response, HttpStatusCode.BadRequest);
        Assert.Equal("VALIDATION_FAILED", (string?)body["code"]);
    }

    [Fact]
    public async Task No_token_gets_401()
    {
        using var response = await host.PostAsync(OpenClaim, null, """{"costType":"Indemnity","newTotal":"3000.00"}""");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("UNAUTHENTICATED", (string?)(await BodyAsync(response, HttpStatusCode.Unauthorized))["code"]);
    }

    [Fact]
    public async Task A_manager_gets_403_ROLE_NOT_PERMITTED()
    {
        using var response = await host.PostAsync(OpenClaim, host.Manager, """{"costType":"Indemnity","newTotal":"3000.00"}""");

        var body = await BodyAsync(response, HttpStatusCode.Forbidden);
        Assert.Equal("ROLE_NOT_PERMITTED", (string?)body["code"]);
    }

    [Fact]
    public async Task An_adjuster_who_is_not_the_assignee_gets_403_NOT_ASSIGNEE()
    {
        using var response = await host.PostAsync(OpenClaim, host.AdjusterB, """{"costType":"Indemnity","newTotal":"3000.00"}""");

        var body = await BodyAsync(response, HttpStatusCode.Forbidden);
        Assert.Equal("NOT_ASSIGNEE", (string?)body["code"]);
    }

    [Fact]
    public async Task A_closed_claim_gets_409_CLAIM_CLOSED()
    {
        using var response = await host.PostAsync(ClosedClaim, host.AdjusterA, """{"costType":"Indemnity","newTotal":"3000.00"}""");

        var body = await BodyAsync(response, HttpStatusCode.Conflict);
        Assert.Equal("CLAIM_CLOSED", (string?)body["code"]);
    }

    [Fact]
    public async Task An_unknown_claim_gets_404_CLAIM_NOT_FOUND()
    {
        using var response = await host.PostAsync("UK-MOT-999999", host.AdjusterA, """{"costType":"Indemnity","newTotal":"3000.00"}""");

        var body = await BodyAsync(response, HttpStatusCode.NotFound);
        Assert.Equal("CLAIM_NOT_FOUND", (string?)body["code"]);
    }

    [Fact]
    public async Task A_total_below_paid_plus_waiting_gets_422_RESERVE_BELOW_FLOOR_with_the_floor()
    {
        using var response = await host.PostAsync(ClaimWithWaitingPayment, host.AdjusterA, """{"costType":"Indemnity","newTotal":"100.00"}""");

        var body = await BodyAsync(response, HttpStatusCode.UnprocessableEntity);
        Assert.Equal("RESERVE_BELOW_FLOOR", (string?)body["code"]);
        Assert.Equal("GBP", (string?)body["floor"]!["currency"]);
        Assert.True(decimal.Parse((string)body["floor"]!["amount"]!, System.Globalization.CultureInfo.InvariantCulture) > 0m);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("-5.00")]
    [InlineData("1.234,50")]
    [InlineData("10.001")]
    public async Task An_invalid_amount_gets_422_AMOUNT_INVALID(string amount)
    {
        using var response = await host.PostAsync(OpenClaim, host.AdjusterA, $$"""{"costType":"Indemnity","newTotal":"{{amount}}"}""");

        var body = await BodyAsync(response, HttpStatusCode.UnprocessableEntity);
        Assert.Equal("AMOUNT_INVALID", (string?)body["code"]);
    }

    private static async Task<JsonObject> BodyAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        var text = await response.Content.ReadAsStringAsync(Cancellation);
        Assert.True(response.StatusCode == expected, $"Expected {(int)expected}, got {(int)response.StatusCode}: {text}");
        return JsonNode.Parse(text)!.AsObject();
    }

    /// <summary>The class's one host over the seeded demo data, shared by every test (all of them only read).</summary>
    public sealed class Host(TestDatabase database) : IAsyncLifetime
    {
        private readonly WorkbenchFactory factory = new(database);

        public string AdjusterA { get; private set; } = string.Empty;

        public string AdjusterB { get; private set; } = string.Empty;

        public string Manager { get; private set; } = string.Empty;

        public async ValueTask InitializeAsync()
        {
            await factory.ReseedAsync();
            AdjusterA = Token(SeedScenarioCatalogue.AdjusterA);
            AdjusterB = Token(SeedScenarioCatalogue.AdjusterB);
            Manager = Token(SeedScenarioCatalogue.Manager);
        }

        public async ValueTask DisposeAsync() => await factory.DisposeAsync();

        /// <summary>E21 with an optional bearer token and optional <c>Accept-Language</c>, and no other header.</summary>
        public async Task<HttpResponseMessage> PostAsync(string claimNumber, string? bearer, string json, string? language = null)
        {
            using var client = factory.CreateClient();
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(string.Format(System.Globalization.CultureInfo.InvariantCulture, Route, claimNumber), UriKind.Relative))
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            };
            if (bearer is not null)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
            }

            if (language is not null)
            {
                request.Headers.AcceptLanguage.ParseAdd(language);
            }

            return await client.SendAsync(request, Cancellation);
        }

        /// <summary>E32 with optional bearer, <c>Idempotency-Key</c> and <c>If-Match</c> (version, quoted).</summary>
        public async Task<HttpResponseMessage> SetAsync(string claimNumber, string? bearer, string json, string? key, int? version)
        {
            using var client = factory.CreateClient();
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"/api/claims/{claimNumber}/reserves", UriKind.Relative))
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            };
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

            return await client.SendAsync(request, Cancellation);
        }

        /// <summary>The claim's stored version and its reserve movements.</summary>
        public async Task<(int Version, int Movements)> StateAsync(string claimNumber)
        {
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>();
            var claim = await db.Set<Claim>().Include(c => c.ReserveMovements).SingleAsync(c => c.Number == ClaimNumber.Normalize(claimNumber), Cancellation);
            return (claim.Version, claim.ReserveMovements.Count);
        }

        /// <summary>The audit events of one claim.</summary>
        public async Task<int> AuditCountAsync(string claimNumber)
        {
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>();
            var id = await db.Set<Claim>().Where(c => c.Number == ClaimNumber.Normalize(claimNumber)).Select(c => c.Id).SingleAsync(Cancellation);
            return await db.Set<AuditEvent>().CountAsync(e => e.ClaimId == id, Cancellation);
        }

        /// <summary>The rows a preview must not change: audit events, reserve movements, idempotency records, versions.</summary>
        public async Task<(int Audit, int Movements, int Records, int VersionSum)> CountsAsync()
        {
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>();
            return (
                await db.Set<AuditEvent>().CountAsync(Cancellation),
                await db.Set<ReserveMovement>().CountAsync(Cancellation),
                await db.Set<IdempotencyRecord>().CountAsync(Cancellation),
                await db.Set<Claim>().SumAsync(c => c.Version, Cancellation));
        }

        private string Token(SeedUser user) =>
            factory.Services.GetRequiredService<ITokenIssuer>()
                .Issue(User.Create(user.Id, user.Username, user.DisplayName, user.Role, _ => "not-a-hash")).AccessToken;
    }
}
