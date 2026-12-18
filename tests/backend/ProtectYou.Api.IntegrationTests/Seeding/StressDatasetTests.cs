using System.Globalization;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Infrastructure.Seeding;

namespace ProtectYou.Api.IntegrationTests.Seeding;

/// <summary>
/// Task T8.10: the D2 sanity test (design.md "Stress dataset D2"; NFR-12e). After <c>reseed --dataset d2</c> the database
/// holds 5,000 claims, every claim is in a state the domain allows, the stress claims carry about 50 audit events each
/// and about 60 % are open, and a second reseed gives the same data. Not part of the seed integrity test; carries
/// <c>Category=Performance</c> and <c>Dataset=D2</c>, so CI and <c>/verify-sdd-slice</c> never run it.
/// </summary>
[Collection(StressDatabaseFixture.Collection)]
[Trait("Category", "Performance")]
[Trait("Dataset", "D2")]
public sealed class StressDatasetTests(StressDatabaseFixture fixture)
{
    private const string StressClaims = "claim_number ~ '^[A-Z]{2}-(MOT|PRP)-5[0-9]{5}$'";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task D2_holds_5000_claims_and_every_claim_is_in_a_state_the_domain_allows()
    {
        await using var connection = await fixture.Database.OpenConnectionAsync();

        Assert.Equal(StressSeeder.TargetClaims, Count(await TestDatabase.ScalarAsync(connection, null, "select count(*) from claims.claims")));
        Assert.Equal(StressSeeder.TargetClaims, Count(await TestDatabase.ScalarAsync(connection, null, "select count(distinct claim_number) from claims.claims")));
        Assert.Equal(0L, Count(await TestDatabase.ScalarAsync(connection, null,
            "select count(*) from claims.claims where status not in ('Lodged', 'InAssessment', 'AwaitingInformation', 'Approved', 'Closed')")));
        Assert.Equal(0L, Count(await TestDatabase.ScalarAsync(connection, null,
            "select count(*) from claims.claims where (status = 'Closed') <> (closure_outcome is not null)")));
        Assert.Equal(6L, Count(await TestDatabase.ScalarAsync(connection, null, $"select count(distinct substr(claim_number, 1, 2)) from claims.claims where {StressClaims}")));
        Assert.Equal(2L, Count(await TestDatabase.ScalarAsync(connection, null, $"select count(distinct substr(claim_number, 4, 3)) from claims.claims where {StressClaims}")));
    }

    [Fact]
    public async Task D2_stress_claims_have_about_50_events_each_and_about_60_percent_are_open()
    {
        await using var connection = await fixture.Database.OpenConnectionAsync();

        var stress = Count(await TestDatabase.ScalarAsync(connection, null, $"select count(*) from claims.claims where {StressClaims}"));
        var open = Count(await TestDatabase.ScalarAsync(connection, null, $"select count(*) from claims.claims where {StressClaims} and status <> 'Closed'"));
        var events = Count(await TestDatabase.ScalarAsync(connection, null,
            $"select count(*) from audit.audit_events e join claims.claims c on c.id = e.claim_id where c.{StressClaims}"));

        Assert.True(stress > 4_900, $"Only {stress} stress claims.");
        Assert.InRange((double)open / stress, 0.55, 0.65);
        Assert.InRange((double)events / stress, 45, 55);
    }

    [Fact]
    public async Task Reseeding_D2_again_gives_the_same_data()
    {
        var first = await FingerprintAsync();

        await fixture.ReseedD2Async();

        Assert.Equal(first, await FingerprintAsync());
    }

    private async Task<string> FingerprintAsync()
    {
        await using var connection = await fixture.Database.OpenConnectionAsync();
        return (string)(await TestDatabase.ScalarAsync(connection, null,
            "select md5(string_agg(c.claim_number || '|' || c.status || '|' || coalesce(c.closure_outcome, '') || '|' || c.version "
            + "|| '|' || (select count(*) from audit.audit_events a where a.claim_id = c.id) "
            + "|| '|' || (select count(*) from claims.payments p where p.claim_id = c.id), ',' order by c.claim_number)) from claims.claims c"))!;
    }

    private static long Count(object? value) => Convert.ToInt64(value, CultureInfo.InvariantCulture);
}
