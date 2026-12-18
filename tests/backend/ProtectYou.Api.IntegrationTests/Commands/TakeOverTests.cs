using System.Net;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Infrastructure.Seeding;
using static ProtectYou.Api.IntegrationTests.Commands.CommandTestSupport;

namespace ProtectYou.Api.IntegrationTests.Commands;

/// <summary>
/// Task T6.08, E30 (design.md SQ-07; FR-42, FR-43, AC-29.x; CP-1…CP-9): adjuster B takes over an open claim assigned to A
/// that holds payments, A's next command gets 412 naming B, and the refusals, header and body checks, 401 and the Manager
/// 403. Reads demo data, so it reseeds first.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class TakeOverTests(TestDatabase database) : IAsyncLifetime
{
    private const string Reason = "Adjuster A is on leave until next week.";

    private const string OpenWithPaymentsOfA =
        "select c.claim_number from claims.claims c join identity.users u on u.id = c.assignee_id "
        + "where u.username = 'adjuster.a' and c.status <> 'Closed' and exists (select 1 from claims.payments p where p.claim_id = c.id) "
        + "order by c.claim_number limit 1";

    private readonly WorkbenchFactory factory = new(database);

    private static string TakeOverRoute(string number) => $"/api/claims/{number}/take-over";

    public async ValueTask InitializeAsync() => await factory.ReseedAsync();

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public async Task B_takes_over_keeping_the_payments_and_A_s_next_command_gets_412_naming_B()
    {
        await using var connection = await database.OpenConnectionAsync();
        var number = await TextAsync(connection, OpenWithPaymentsOfA);
        Assert.NotNull(number);
        var before = await VersionAsync(connection, number);
        var paymentsBefore = await ScalarAsync(
            connection, "select count(*) from claims.payments p join claims.claims c on c.id = p.claim_id where c.claim_number = @n", ("n", number));

        using var response = await PostAsync(
            factory, TakeOverRoute(number), Token(factory, SeedScenarioCatalogue.AdjusterB), before, "take-1", ReasonBody(Reason));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal($"\"{before + 1}\"", response.Headers.ETag?.Tag);
        Assert.Equal("adjuster.b", await TextAsync(
            connection, "select u.username from claims.claims c join identity.users u on u.id = c.assignee_id where c.claim_number = @n", ("n", number)));
        Assert.Equal(paymentsBefore, await ScalarAsync(
            connection, "select count(*) from claims.payments p join claims.claims c on c.id = p.claim_id where c.claim_number = @n", ("n", number)));
        Assert.Equal(1L, await EventCountAsync(connection, number, "TakenOver"));

        // A, still on the old view, acts next and is told B changed the claim.
        using var stale = await PostAsync(
            factory, TakeOverRoute(number), Token(factory, SeedScenarioCatalogue.AdjusterA), before, "take-1-a", ReasonBody(Reason));

        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        var problem = await ReadJsonAsync(stale);
        Assert.Equal("STALE_VERSION", (string?)problem["code"]);
        Assert.Contains(SeedScenarioCatalogue.AdjusterB.DisplayName, (string?)problem["detail"], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Replay_with_the_same_key_returns_200_and_stores_one_event()
    {
        await using var connection = await database.OpenConnectionAsync();
        var number = (await TextAsync(connection, OpenWithPaymentsOfA))!;
        var version = await VersionAsync(connection, number);
        var token = Token(factory, SeedScenarioCatalogue.AdjusterB);

        using var first = await PostAsync(factory, TakeOverRoute(number), token, version, "take-2", ReasonBody(Reason));
        using var second = await PostAsync(factory, TakeOverRoute(number), token, version, "take-2", ReasonBody(Reason));

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(1L, await EventCountAsync(connection, number, "TakenOver"));
    }

    [Fact]
    public async Task Taking_over_a_closed_claim_gets_409_TAKE_OVER_NOT_ALLOWED()
    {
        await using var connection = await database.OpenConnectionAsync();
        var version = await VersionAsync(connection, "UK-MOT-000101");

        using var response = await PostAsync(
            factory, TakeOverRoute("UK-MOT-000101"), Token(factory, SeedScenarioCatalogue.AdjusterB), version, "take-3", ReasonBody(Reason));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("TAKE_OVER_NOT_ALLOWED", (string?)(await ReadJsonAsync(response))["code"]);
    }

    [Fact]
    public async Task Taking_over_your_own_claim_gets_409_TAKE_OVER_NOT_ALLOWED()
    {
        await using var connection = await database.OpenConnectionAsync();
        var number = (await TextAsync(connection, OpenWithPaymentsOfA))!;
        var version = await VersionAsync(connection, number);

        using var response = await PostAsync(
            factory, TakeOverRoute(number), Token(factory, SeedScenarioCatalogue.AdjusterA), version, "take-4", ReasonBody(Reason));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("TAKE_OVER_NOT_ALLOWED", (string?)(await ReadJsonAsync(response))["code"]);
    }

    [Fact]
    public async Task A_reason_that_is_too_short_gets_422_REASON_LENGTH_INVALID()
    {
        await using var connection = await database.OpenConnectionAsync();
        var number = (await TextAsync(connection, OpenWithPaymentsOfA))!;
        var version = await VersionAsync(connection, number);

        using var response = await PostAsync(
            factory, TakeOverRoute(number), Token(factory, SeedScenarioCatalogue.AdjusterB), version, "take-5", ReasonBody("short"));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("REASON_LENGTH_INVALID", (string?)(await ReadJsonAsync(response))["code"]);
    }

    [Fact]
    public async Task A_body_that_does_not_parse_gets_400_VALIDATION_FAILED_even_without_a_key()
    {
        using var response = await PostAsync(
            factory, TakeOverRoute("UK-MOT-000124"), Token(factory, SeedScenarioCatalogue.AdjusterB), 1, null, "{ not json");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("VALIDATION_FAILED", (string?)(await ReadJsonAsync(response))["code"]);
    }

    [Fact]
    public async Task A_missing_Idempotency_Key_gets_400_IDEMPOTENCY_KEY_REQUIRED()
    {
        using var response = await PostAsync(
            factory, TakeOverRoute("UK-MOT-000124"), Token(factory, SeedScenarioCatalogue.AdjusterB), 1, null, ReasonBody(Reason));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("IDEMPOTENCY_KEY_REQUIRED", (string?)(await ReadJsonAsync(response))["code"]);
    }

    [Fact]
    public async Task A_missing_If_Match_gets_428_IF_MATCH_REQUIRED()
    {
        using var response = await PostAsync(
            factory, TakeOverRoute("UK-MOT-000124"), Token(factory, SeedScenarioCatalogue.AdjusterB), null, "take-6", ReasonBody(Reason));

        Assert.Equal(HttpStatusCode.PreconditionRequired, response.StatusCode);
        Assert.Equal("IF_MATCH_REQUIRED", (string?)(await ReadJsonAsync(response))["code"]);
    }

    [Fact]
    public async Task No_token_gets_401_UNAUTHENTICATED()
    {
        using var response = await PostAsync(factory, TakeOverRoute("UK-MOT-000124"), null, 1, "take-7", ReasonBody(Reason));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("UNAUTHENTICATED", (string?)(await ReadJsonAsync(response))["code"]);
    }

    [Fact]
    public async Task The_Manager_gets_403_ROLE_NOT_PERMITTED_and_nothing_is_stored()
    {
        await using var connection = await database.OpenConnectionAsync();
        var number = (await TextAsync(connection, OpenWithPaymentsOfA))!;
        var version = await VersionAsync(connection, number);

        using var response = await PostAsync(
            factory, TakeOverRoute(number), Token(factory, SeedScenarioCatalogue.Manager), version, "take-8", ReasonBody(Reason));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("ROLE_NOT_PERMITTED", (string?)(await ReadJsonAsync(response))["code"]);
        Assert.Equal(0L, await EventCountAsync(connection, number, "TakenOver"));
    }
}
