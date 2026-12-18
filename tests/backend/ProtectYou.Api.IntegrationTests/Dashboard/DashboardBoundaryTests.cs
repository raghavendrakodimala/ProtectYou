using System.Net;
using ProtectYou.Api.IntegrationTests.Caseload;
using ProtectYou.Api.IntegrationTests.Identity;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Identity;
using ProtectYou.Domain.SharedKernel;
using static ProtectYou.Api.IntegrationTests.Caseload.CaseloadHttp;

namespace ProtectYou.Api.IntegrationTests.Dashboard;

/// <summary>
/// Boundary cases of the E41 manager dashboard that QA found untested (AC-65.6 to AC-65.9), through the real queries on
/// the test database. Every case filters on the <c>adjusterId</c> of a user the test created, except the pick-up deadline
/// count, which belongs to unassigned claims and so is read as a difference before and after.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class DashboardBoundaryTests(TestDatabase database) : IAsyncLifetime
{
    private const string DashboardPath = "/api/dashboard";
    private readonly IdentityWorkbenchFactory factory = new(database);

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    private DateOnly Today => DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);

    [Fact]
    public async Task AC_65_6_ageing_puts_7_in_the_first_bucket_8_and_30_in_the_second_31_and_90_in_the_third_and_91_in_the_last()
    {
        using var client = factory.CreateClient();
        var (_, adjuster) = await NewUserAsync(factory, client);
        var (managerToken, _) = await NewUserAsync(factory, client, Role.Manager);
        var me = CaseloadScenario.ActorOf(adjuster);
        var scenario = new CaseloadScenario(factory.Services, factory.Time);
        ClaimNumber? oldest = null;
        foreach (var age in new[] { 7, 8, 30, 31, 90, 91 })
        {
            var number = await scenario.LodgeAsync("UK", $"Ageing {age}", age);
            await scenario.PickUpAsync(number, me);
            if (age == 91)
            {
                oldest = number;
            }
        }

        using var response = await GetAsync(client, Query(adjuster.Id, daysBack: 120), managerToken);
        var ageing = (await BodyAsync(response))["ageing"]!;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            ["0-7:1", "8-30:2", "31-90:2", "91-:1"],
            ageing["buckets"]!.AsArray().Select(k => $"{(int)k!["fromDays"]!}-{(int?)k["toDays"]}:{(int)k["count"]!}").ToArray());
        Assert.Equal(oldest!.Value, (string?)ageing["oldest"]!["claimNumber"]);
        Assert.Equal(91, (int)ageing["oldest"]!["ageDays"]!);
    }

    [Fact]
    public async Task AC_65_7_three_of_four_pick_ups_within_48_hours_reads_75_percent()
    {
        using var client = factory.CreateClient();
        var (_, adjuster) = await NewUserAsync(factory, client);
        var (managerToken, _) = await NewUserAsync(factory, client, Role.Manager);
        var me = CaseloadScenario.ActorOf(adjuster);
        var scenario = new CaseloadScenario(factory.Services, factory.Time);
        foreach (var (name, daysAgo) in new[] { ("Quick 1", 1), ("Quick 2", 1), ("Quick 3", 2), ("Slow", 3) })
        {
            var number = await scenario.LodgeAsync("UK", name, daysAgo);
            await scenario.PickUpAsync(number, me);
        }

        using var response = await GetAsync(client, Query(adjuster.Id, daysBack: 10), managerToken);
        var rate = (await BodyAsync(response))["serviceLevels"]!["pickUpWithin48h"]!;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(3, (int)rate["numerator"]!);
        Assert.Equal(4, (int)rate["denominator"]!);
        Assert.Equal(75, (int)rate["ratePercent"]!);
    }

    [Fact]
    public async Task AC_65_8_two_lodged_claims_past_the_pick_up_deadline_and_three_overdue_follow_ups_are_counted()
    {
        using var client = factory.CreateClient();
        var (adjuster, _) = await factory.CreateUserAsync();
        var (manager, managerPassword) = await factory.CreateUserAsync(Role.Manager);
        var me = CaseloadScenario.ActorOf(adjuster);
        var scenario = new CaseloadScenario(factory.Services, factory.Time);
        var firstToken = await IdentityWorkbenchFactory.TokenAsync(client, manager.Username, managerPassword);
        using var beforeResponse = await GetAsync(client, DashboardPath, firstToken);
        var before = (int)(await BodyAsync(beforeResponse))["serviceLevels"]!["pastPickUpDeadline"]!;

        // Two unassigned Lodged claims reported 3 days ago (past 48 hours); three claims with a follow-up date of tomorrow.
        await scenario.LodgeAsync("UK", "Past deadline 1", 3);
        await scenario.LodgeAsync("UK", "Past deadline 2", 3);
        for (var i = 1; i <= 3; i++)
        {
            var number = await scenario.LodgeAsync("UK", $"Follow-up {i}", 1);
            await scenario.PickUpAsync(number, me);
            await scenario.SetFollowUpAsync(number, me, Today.AddDays(1));
        }

        // Two days later the follow-ups are overdue; sign in again so the token is valid at the new time.
        factory.Time.Advance(TimeSpan.FromDays(2));
        var token = await IdentityWorkbenchFactory.TokenAsync(client, manager.Username, managerPassword);
        using var response = await GetAsync(client, Query(adjuster.Id, daysBack: 10), token);
        var levels = (await BodyAsync(response))["serviceLevels"]!;
        using var afterResponse = await GetAsync(client, DashboardPath, token);
        var after = (int)(await BodyAsync(afterResponse))["serviceLevels"]!["pastPickUpDeadline"]!;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(3, (int)levels["followUpsOverdue"]!);
        Assert.Equal(2, after - before);
    }

    [Fact]
    public async Task AC_65_9_the_India_settlement_tile_counts_the_31_day_claim_and_not_the_30_day_claim_and_states_the_30_days()
    {
        using var client = factory.CreateClient();
        var (_, adjuster) = await NewUserAsync(factory, client);
        var (managerToken, _) = await NewUserAsync(factory, client, Role.Manager);
        var me = CaseloadScenario.ActorOf(adjuster);
        var scenario = new CaseloadScenario(factory.Services, factory.Time);
        foreach (var age in new[] { 30, 31 })
        {
            var number = await scenario.LodgeAsync("IN", $"Settlement {age}", age);
            await scenario.PickUpAsync(number, me);
        }

        using var response = await GetAsync(client, Query(adjuster.Id, daysBack: 60), managerToken);
        var tile = (await BodyAsync(response))["serviceLevels"]!["inOpenBeyondSettlementDays"]!;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, (int)tile["count"]!);
        Assert.Equal(30, (int)tile["settlementDays"]!);
    }

    private string Query(Guid adjusterId, int daysBack) =>
        $"{DashboardPath}?adjusterId={adjusterId}&periodFrom={Today.AddDays(-daysBack):yyyy-MM-dd}&periodTo={Today:yyyy-MM-dd}";
}
