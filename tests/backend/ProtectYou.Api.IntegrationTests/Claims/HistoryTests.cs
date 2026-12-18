using System.Net;
using System.Text.Json.Nodes;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Caseload;
using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.RepairerNetwork;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace ProtectYou.Api.IntegrationTests.Claims;

/// <summary>
/// Task T5.06, E12 claim history (LLD-6 "History", LD-16, SAR-4-02, OQ-UI-06): both orders page through every event with no
/// gap or repeat under equal instants, display names for staff and name tokens, the System actor, the 400 checks that run
/// before any query, 404 and 401.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class HistoryTests(TestDatabase database)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static string Path(ClaimNumber number, string query = "") => $"/api/claims/{number.Value}/history{query}";

    [Fact]
    public async Task Both_roles_get_the_page_newest_first_by_default()
    {
        await using var kit = await HistoryTestKit.CreateAsync(database);
        var number = await kit.Scenario.LodgeAsync(Persistence.ClaimStage.PaymentRequested);

        foreach (var token in new[] { kit.AdjusterToken, kit.ManagerToken })
        {
            using var response = await kit.GetAsync(Path(number), token);
            var body = await HistoryTestKit.BodyAsync(response);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Null(body["nextCursor"]);
            var items = body["items"]!.AsArray();
            Assert.Equal(["PaymentRequested", "Approved", "ReserveSet", "PickedUp"], items.Select(i => (string)i!["eventType"]!).ToArray());
            var times = items.Select(i => (DateTimeOffset)i!["occurredAt"]!.GetValue<DateTimeOffset>()).ToArray();
            Assert.Equal(times.OrderByDescending(t => t), times);
        }
    }

    [Theory]
    [InlineData("newest")]
    [InlineData("oldest")]
    public async Task Paging_in_either_order_has_no_gap_or_repeat_under_equal_instants(string order)
    {
        await using var kit = await HistoryTestKit.CreateAsync(database);
        var number = await kit.Scenario.LodgeAsync(Persistence.ClaimStage.PaymentRequested);
        var claimId = await kit.ClaimIdAsync(number);
        var tie = DateTimeOffset.UtcNow.AddMinutes(-30);
        await kit.AddEventsAsync(claimId, tie, 7);

        using var all = await kit.GetAsync(Path(number, $"?order={order}&limit=50"), kit.AdjusterToken);
        var expected = (await HistoryTestKit.BodyAsync(all))["items"]!.AsArray().Select(i => (Guid)i!["id"]!.GetValue<Guid>()).ToList();
        Assert.Equal(11, expected.Count);

        var seen = new List<Guid>();
        string? cursor = null;
        var pages = 0;
        do
        {
            var query = $"?order={order}&limit=3" + (cursor is null ? string.Empty : $"&cursor={cursor}");
            using var response = await kit.GetAsync(Path(number, query), kit.AdjusterToken);
            var body = await HistoryTestKit.BodyAsync(response);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            seen.AddRange(body["items"]!.AsArray().Select(i => i!["id"]!.GetValue<Guid>()));
            cursor = (string?)body["nextCursor"];
            pages++;
        }
        while (cursor is not null && pages < 10);

        Assert.Equal(4, pages);
        Assert.Equal(expected, seen);
        Assert.Equal(seen.Count, seen.Distinct().Count());
    }

    [Fact]
    public async Task A_payment_link_carries_the_payment_number_and_other_links_the_entity_id()
    {
        await using var kit = await HistoryTestKit.CreateAsync(database);
        var number = await kit.Scenario.LodgeAsync(Persistence.ClaimStage.PaymentRequested);
        await kit.AddEventsAsync(await kit.ClaimIdAsync(number), DateTimeOffset.UtcNow.AddMinutes(-15), 1);

        using var response = await kit.GetAsync(Path(number), kit.AdjusterToken);
        var items = (await HistoryTestKit.BodyAsync(response))["items"]!.AsArray();

        var payment = items.Single(i => (string?)i!["eventType"] == "PaymentRequested")!["link"]!;
        Assert.Equal("Payment", (string?)payment["entityType"]);
        Assert.Equal("1", (string?)payment["entityRef"]);
        var note = items.Single(i => (string?)i!["eventType"] == "FileNoteAdded")!["link"]!;
        Assert.Equal("FileNote", (string?)note["entityType"]);
        Assert.True(Guid.TryParse((string?)note["entityRef"], out _));
    }

    [Fact]
    public async Task The_oldest_order_is_the_newest_order_reversed()
    {
        await using var kit = await HistoryTestKit.CreateAsync(database);
        var number = await kit.Scenario.LodgeAsync(Persistence.ClaimStage.Approved);
        await kit.AddEventsAsync(await kit.ClaimIdAsync(number), DateTimeOffset.UtcNow.AddMinutes(-20), 3);

        using var newest = await kit.GetAsync(Path(number, "?order=newest"), kit.AdjusterToken);
        using var oldest = await kit.GetAsync(Path(number, "?order=oldest"), kit.AdjusterToken);

        var newestIds = (await HistoryTestKit.BodyAsync(newest))["items"]!.AsArray().Select(i => i!["id"]!.GetValue<Guid>()).ToList();
        var oldestIds = (await HistoryTestKit.BodyAsync(oldest))["items"]!.AsArray().Select(i => i!["id"]!.GetValue<Guid>()).ToList();
        newestIds.Reverse();
        Assert.Equal(newestIds, oldestIds);
    }

    [Fact]
    public async Task Staff_and_repairer_ids_are_shown_as_names_and_a_system_event_has_no_actor()
    {
        await using var kit = await HistoryTestKit.CreateAsync(database);
        var number = await kit.Scenario.LodgeAsync(Persistence.ClaimStage.PickedUp);
        var claimId = await kit.ClaimIdAsync(number);
        var repairer = Repairer.Create(Guid.CreateVersion7(), "Hist Test Repairs", RepairerType.MotorRepairer, new MarketCode("IN"));
        var missing = Guid.CreateVersion7();
        Guid primary;
        await using (var scope = kit.Factory.Services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>();
            context.Repairers.Add(repairer);
            var summary = new AuditSummaryBuilder(kit.Scenario.Defaults.Currencies).Code(AuditFields.RepairerId, repairer.Id).Build();
            var message = AuditEvent.Create(Guid.CreateVersion7(), claimId, AuditEventType.RepairerMessageSent, kit.Scenario.Adjuster.UserId,
                DateTimeOffset.UtcNow.AddMinutes(-10), null, summary, null, new LinkedEntity(LinkedEntityType.Message, Guid.CreateVersion7()), null);
            primary = message.Id;
            var unknown = AuditEvent.Create(Guid.CreateVersion7(), claimId, AuditEventType.RepairerMessageSent, kit.Scenario.Adjuster.UserId,
                DateTimeOffset.UtcNow.AddMinutes(-9), null, new AuditSummaryBuilder(kit.Scenario.Defaults.Currencies).Code(AuditFields.RepairerId, missing).Build(),
                null, new LinkedEntity(LinkedEntityType.Message, Guid.CreateVersion7()), null);
            var failed = AuditEvent.Create(Guid.CreateVersion7(), claimId, AuditEventType.NotificationFailed, null,
                DateTimeOffset.UtcNow.AddMinutes(-8), null, new AuditSummaryBuilder(kit.Scenario.Defaults.Currencies).Build(), null, null, primary);
            context.AddRange(message, unknown, failed);
            await context.SaveChangesAsync(Cancellation);
        }

        using var response = await kit.GetAsync(Path(number), kit.AdjusterToken);
        var items = (await HistoryTestKit.BodyAsync(response))["items"]!.AsArray();

        var named = items.Single(i => (string?)i!["facts"]!["repairerId"] == "Hist Test Repairs");
        Assert.Equal("RepairerMessageSent", (string?)named!["eventType"]);
        Assert.Equal(missing.ToString("D"), items.Select(i => (string?)i!["facts"]!["repairerId"]).Single(v => v is not null && v != "Hist Test Repairs"));
        var system = items.Single(i => (string?)i!["eventType"] == "NotificationFailed");
        Assert.Null(system!["actor"]);
        Assert.Equal(primary, system["relatedEventId"]!.GetValue<Guid>());
        Assert.Null(system["link"]);

        var pickedUp = items.Single(i => (string?)i!["eventType"] == "PickedUp");
        var assignee = pickedUp!["changes"]!.AsArray().Single(c => (string?)c!["field"] == AuditFields.Assignee);
        Assert.Equal("Persistence Adjuster", (string?)assignee!["after"]);
        Assert.Equal("Persistence Adjuster", (string?)pickedUp["actor"]!["displayName"]);
    }

    [Theory]
    [InlineData("?order=sideways", "order")]
    [InlineData("?order=1", "order")]
    [InlineData("?order=Newest", "order")]
    [InlineData("?limit=51", "limit")]
    [InlineData("?limit=0", "limit")]
    [InlineData("?limit=abc", "limit")]
    [InlineData("?cursor=not-a-cursor", "cursor")]
    public async Task A_bad_query_is_a_400_VALIDATION_FAILED_naming_the_field(string query, string field)
    {
        await using var kit = await HistoryTestKit.CreateAsync(database);
        var number = await kit.Scenario.LodgeAsync(Persistence.ClaimStage.PickedUp);

        using var response = await kit.GetAsync(Path(number, query), kit.AdjusterToken);
        var body = await HistoryTestKit.BodyAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("VALIDATION_FAILED", (string?)body["code"]);
        Assert.True(body["errors"]!.AsObject().ContainsKey(field));
    }

    [Fact]
    public async Task A_cursor_issued_for_the_other_order_is_a_400_on_cursor()
    {
        await using var kit = await HistoryTestKit.CreateAsync(database);
        var number = await kit.Scenario.LodgeAsync(Persistence.ClaimStage.PaymentRequested);

        using var first = await kit.GetAsync(Path(number, "?order=newest&limit=2"), kit.AdjusterToken);
        var cursor = (string)(await HistoryTestKit.BodyAsync(first))["nextCursor"]!;
        using var response = await kit.GetAsync(Path(number, $"?order=oldest&cursor={cursor}"), kit.AdjusterToken);
        var body = await HistoryTestKit.BodyAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("VALIDATION_FAILED", (string?)body["code"]);
        Assert.True(body["errors"]!.AsObject().ContainsKey("cursor"));
    }

    [Fact]
    public async Task An_unknown_claim_is_404_CLAIM_NOT_FOUND_and_no_token_is_401()
    {
        await using var kit = await HistoryTestKit.CreateAsync(database);
        var number = ClaimNumber.Normalize("IN-MOT-999998");

        using var missing = await kit.GetAsync(Path(number), kit.ManagerToken);
        using var anonymous = await kit.GetAsync(Path(number), bearer: null);

        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal("CLAIM_NOT_FOUND", (string?)(await HistoryTestKit.BodyAsync(missing))["code"]);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal("UNAUTHENTICATED", (string?)(await HistoryTestKit.BodyAsync(anonymous))["code"]);
    }
}
