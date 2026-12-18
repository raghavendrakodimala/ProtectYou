using System.Globalization;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Claims.Flags;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Seeding;
using ProtectYou.Infrastructure.Text;

namespace ProtectYou.Api.IntegrationTests.Seeding;

/// <summary>
/// Task T8.05: the seed integrity test (HLD-6.12; design.md Seed outline; FR-129…FR-132; DOM-20, DOM-21, DOM-54, DOM-59;
/// NFR-19; VN-04, VN-05). One test per DOM-59 bullet, the bullet named in the test name, asserted against the seeded
/// data by its properties (the seed outline fixes the numbers of only some rows; the "further claims" are found by what
/// they show). The excess "fully used" and "untouched" are two separate tests (SME-08). Flags are evaluated with the
/// Domain's <see cref="FlagRules"/> over facts read from the database with plain SQL, so the test is independent of the
/// read side. Reseeds first (design.md "Demo data in integration tests"). Most bullets need the full catalogue of T4.02.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class SeedIntegrityTests(TestDatabase database) : IAsyncLifetime
{
    private readonly WorkbenchFactory factory = new(database);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await factory.ReseedAsync();

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    // ---- DOM-59 bullets ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task DOM59_01_one_claim_in_each_status()
    {
        await using var connection = await database.OpenConnectionAsync();

        Assert.Equal(
            ["Approved", "AwaitingInformation", "Closed", "InAssessment", "Lodged"],
            await ListAsync(connection, "select distinct status from claims.claims order by status"));
    }

    [Fact]
    public async Task DOM59_01_each_flag_is_active_on_at_least_one_claim_and_the_scenario_claims_show_theirs()
    {
        await using var connection = await database.OpenConnectionAsync();
        var active = await ActiveFlagsAsync(connection, factory.Services, DateTimeOffset.UtcNow);

        foreach (var flag in Enum.GetValues<NeedsAttentionFlag>())
        {
            Assert.True(active.Values.Any(flags => flags.Contains(flag)), $"No seeded claim shows {flag}.");
        }

        Assert.Contains(NeedsAttentionFlag.PickUpOverdue, active["UK-MOT-000150"]);
        Assert.Contains(NeedsAttentionFlag.FollowUpOverdue, active["UK-MOT-000131"]);
        Assert.Contains(NeedsAttentionFlag.ReplyOwed, active["UK-PRP-000144"]);
    }

    [Fact]
    public async Task DOM59_01_payment_needs_action_has_a_failed_payment_with_no_retry_and_a_payment_requested_for_more_than_2_days()
    {
        await using var connection = await database.OpenConnectionAsync();
        var active = await ActiveFlagsAsync(connection, factory.Services, DateTimeOffset.UtcNow);

        var failed = await ListAsync(connection,
            "select c.claim_number from claims.payments f join claims.claims c on c.id = f.claim_id where f.status = 'Failed' and c.status <> 'Closed' "
            + "and not exists (select 1 from claims.payments r where r.retry_of_payment_id = f.id) order by 1");
        Assert.NotEmpty(failed);
        Assert.All(failed, number => Assert.Contains(NeedsAttentionFlag.PaymentNeedsAction, active[number]));

        var stale = await ListAsync(connection,
            "select c.claim_number from claims.payments p join claims.claims c on c.id = p.claim_id where p.status = 'Requested' and c.status <> 'Closed' "
            + "and p.requested_at < now() - interval '48 hours' order by 1");
        Assert.NotEmpty(stale);
        Assert.All(stale, number => Assert.Contains(NeedsAttentionFlag.PaymentNeedsAction, active[number]));
    }

    [Fact]
    public async Task DOM59_02_both_lines_every_market_two_currencies_and_IE_and_FR_share_one_currency()
    {
        await using var connection = await database.OpenConnectionAsync();

        Assert.Equal(["Motor", "Property"], await ListAsync(connection, "select distinct line from claims.claims order by 1"));
        Assert.Equal(["AU", "FR", "IE", "IN", "UK", "US"], await ListAsync(connection, "select distinct market from claims.claims order by 1"));
        Assert.True(await CountAsync(connection, "select count(distinct currency) from claims.claims") >= 2);
        Assert.Equal(
            ["FR|EUR", "IE|EUR"],
            await ListAsync(connection, "select distinct market || '|' || currency from claims.claims where market in ('IE', 'FR') order by 1"));
    }

    [Fact]
    public async Task DOM59_03_two_adjusters_and_one_claims_manager()
    {
        await using var connection = await database.OpenConnectionAsync();

        Assert.Equal(2L, await CountAsync(connection, "select count(*) from identity.users where role = 'Adjuster'"));
        Assert.Equal(1L, await CountAsync(connection, "select count(*) from identity.users where role = 'Manager'"));
    }

    [Fact]
    public async Task DOM59_04_one_claim_already_taken_over_with_the_former_assignee_in_its_history()
    {
        await using var connection = await database.OpenConnectionAsync();

        Assert.NotEmpty(await ListAsync(connection,
            "select distinct c.claim_number from audit.audit_events e join claims.claims c on c.id = e.claim_id where e.event_type = 'TakenOver' order by 1"));

        // The event's summary names the former assignee: a seeded adjuster who is not the claim's current assignee.
        Assert.NotEmpty(await ListAsync(connection,
            "select c.claim_number from audit.audit_events e join claims.claims c on c.id = e.claim_id "
            + "join identity.users u on u.role = 'Adjuster' and u.id <> c.assignee_id and position(u.id::text in e.summary::text) > 0 where e.event_type = 'TakenOver'"));
    }

    [Fact]
    public async Task DOM59_05_closed_claims_with_each_outcome_and_the_duplicates_original_shows_the_duplicate_entry()
    {
        await using var connection = await database.OpenConnectionAsync();

        Assert.Equal(
            ["Declined", "Duplicate", "Settled", "Withdrawn"],
            await ListAsync(connection, "select distinct closure_outcome from claims.claims where status = 'Closed' order by 1"));

        Assert.True(await CountAsync(connection, "select count(*) from claims.claims where closure_outcome = 'Duplicate'") >= 1);
        Assert.Equal(0L, await CountAsync(connection,
            "select count(*) from claims.claims d join claims.claims o on o.id = d.duplicate_of_claim_id where d.closure_outcome = 'Duplicate' "
            + "and not exists (select 1 from audit.audit_events e where e.claim_id = o.id and e.event_type = 'DuplicateRecorded')"));
    }

    [Fact]
    public async Task DOM59_06_one_claim_close_to_using_up_its_reserve()
    {
        await using var connection = await database.OpenConnectionAsync();

        // Indemnity available to pay is above zero and at most 10 % of the reserve (FR-129).
        Assert.NotEmpty(await ListAsync(connection,
            "select claim_number from (select c.claim_number, "
            + "coalesce((select sum(delta_amount) from claims.reserve_movements r where r.claim_id = c.id and r.cost_type = 'Indemnity'), 0) as reserve, "
            + "coalesce((select sum(net_amount) from claims.payments p where p.claim_id = c.id and p.cost_type = 'Indemnity' and p.status in ('Requested', 'Confirmed')), 0) as used "
            + "from claims.claims c where c.status <> 'Closed') t where reserve - used > 0 and (reserve - used) <= reserve * 0.10"));
    }

    [Fact]
    public async Task DOM59_07_one_closed_claim_with_a_reply_owed_in_its_last_assignees_open_claims()
    {
        await using var connection = await database.OpenConnectionAsync();
        var active = await ActiveFlagsAsync(connection, factory.Services, DateTimeOffset.UtcNow);

        var closed = await ListAsync(connection, "select claim_number from claims.claims where status = 'Closed' and assignee_id is not null order by 1");
        Assert.Contains(closed, number => active[number].Contains(NeedsAttentionFlag.ReplyOwed));
    }

    [Fact]
    public async Task DOM59_08_one_approved_claim_carries_a_coverage_override_reason_and_an_active_alert()
    {
        await using var connection = await database.OpenConnectionAsync();
        var active = await ActiveFlagsAsync(connection, factory.Services, DateTimeOffset.UtcNow);

        var overridden = await ListAsync(connection,
            "select c.claim_number from claims.claims c where c.status = 'Approved' and exists "
            + "(select 1 from audit.audit_events e where e.claim_id = c.id and e.event_type = 'Approved' and e.reason is not null) order by 1");
        Assert.NotEmpty(overridden);
        Assert.Contains(overridden, number => active[number].Contains(NeedsAttentionFlag.CoverageAlert));
    }

    [Fact]
    public async Task DOM59_09_one_awaiting_information_claim_has_an_overdue_follow_up()
    {
        await using var connection = await database.OpenConnectionAsync();
        var active = await ActiveFlagsAsync(connection, factory.Services, DateTimeOffset.UtcNow);

        var numbers = await ListAsync(connection, "select claim_number from claims.claims where status = 'AwaitingInformation' order by 1");
        Assert.Contains(numbers, number => active[number].Contains(NeedsAttentionFlag.FollowUpOverdue));
    }

    [Fact]
    public async Task DOM59_10_one_declined_claim_suitable_for_reopening_IE_MOT_000170()
    {
        await using var connection = await database.OpenConnectionAsync();

        Assert.Equal(
            "Closed|Declined|Excluded",
            await ScalarAsync(connection, "select status || '|' || closure_outcome || '|' || decline_reason from claims.claims where claim_number = 'IE-MOT-000170'"));
        Assert.Equal(1L, await CountAsync(connection,
            "select count(*) from communications.letters l join claims.claims c on c.id = l.claim_id where c.claim_number = 'IE-MOT-000170' and l.template_key = 'Declined'"));
    }

    [Fact]
    public async Task DOM59_11_payments_that_are_requested_failed_and_cancelled()
    {
        await using var connection = await database.OpenConnectionAsync();

        Assert.Equal(["Cancelled", "Confirmed", "Failed", "Requested"], await ListAsync(connection, "select distinct status from claims.payments order by 1"));
    }

    [Fact]
    public async Task DOM59_12_expense_paid_on_an_open_claim_and_on_a_declined_claim()
    {
        await using var connection = await database.OpenConnectionAsync();

        Assert.True(await CountAsync(connection,
            "select count(*) from claims.payments p join claims.claims c on c.id = p.claim_id where p.cost_type = 'Expense' and p.status = 'Confirmed' and c.status <> 'Closed'") >= 1);
        Assert.True(await CountAsync(connection,
            "select count(*) from claims.payments p join claims.claims c on c.id = p.claim_id where p.cost_type = 'Expense' and p.status = 'Confirmed' and c.closure_outcome = 'Declined'") >= 1);
    }

    [Fact]
    public async Task DOM59_13_excess_fully_used_on_one_claim_remaining_0_00()
    {
        await using var connection = await database.OpenConnectionAsync();

        // The Indemnity payment took the whole policy excess (DOM-88, DOM-89): UK-MOT-000101, GBP 500.00.
        Assert.Equal("500.00|0.00", await ScalarAsync(connection, RemainingExcessSql("UK-MOT-000101")));
    }

    [Fact]
    public async Task DOM59_13_excess_untouched_on_another_claim_full_excess_remaining()
    {
        await using var connection = await database.OpenConnectionAsync();

        // UK-MOT-000150 is Lodged with no payment: the full GBP 500.00 remains (a separate item from "fully used", SME-08).
        Assert.Equal("500.00|500.00", await ScalarAsync(connection, RemainingExcessSql("UK-MOT-000150")));
    }

    [Fact]
    public async Task DOM59_13_one_claim_closed_Declined_with_BelowExcess()
    {
        await using var connection = await database.OpenConnectionAsync();

        Assert.True(await CountAsync(connection, "select count(*) from claims.claims where closure_outcome = 'Declined' and decline_reason = 'BelowExcess'") >= 1);
    }

    [Fact]
    public async Task DOM59_14_each_letter_type_is_already_in_a_claim_history_including_a_repairer_advice_with_a_balance_to_collect()
    {
        await using var connection = await database.OpenConnectionAsync();

        Assert.Equal(
            ["Approved", "Declined", "PaymentAdviceClaimant", "PaymentAdviceRepairer"],
            await ListAsync(connection, "select distinct template_key from communications.letters order by 1"));

        // The repairer payment advice shows the balance to collect from the policyholder: a repairer payment with excess applied.
        Assert.True(await CountAsync(connection,
            "select count(*) from communications.letters l join claims.payments p on p.claim_id = l.claim_id and p.payee_type = 'Repairer' and p.status = 'Confirmed' "
            + "where l.template_key = 'PaymentAdviceRepairer' and p.excess_applied > 0") >= 1);
    }

    [Fact]
    public async Task DOM59_15_repairers_and_vendors_in_every_market_including_IN()
    {
        await using var connection = await database.OpenConnectionAsync();

        foreach (var market in new[] { "UK", "IE", "FR", "AU", "US", "IN" })
        {
            Assert.True(
                await CountAsync(connection, "select count(*) from repairer_network.repairers where market = @m", ("m", market)) >= 2,
                $"{market} lacks a partner repairer of each line.");
            Assert.Equal(
                ["Assessor", "Legal", "Surveyor"],
                await ListAsync(connection, "select vendor_type from repairer_network.vendors where market = @m order by 1", ("m", market)));
        }
    }

    [Fact]
    public async Task DOM59_16_at_least_three_INR_claims_one_motor_above_and_one_not_above_INR_50000_and_one_property()
    {
        await using var connection = await database.OpenConnectionAsync();

        Assert.True(await CountAsync(connection, "select count(*) from claims.claims where currency = 'INR'") >= 3);
        Assert.True(await CountAsync(connection, "select count(*) from claims.claims where currency = 'INR' and line = 'Property'") >= 1);

        // Estimated loss before excess = Indemnity reserve + policy excess (DOM-102).
        var loss = await ListAsync(connection,
            "select (coalesce((select sum(delta_amount) from claims.reserve_movements r where r.claim_id = c.id and r.cost_type = 'Indemnity'), 0) + p.excess_amount)::text "
            + "from claims.claims c join policy.policies p on p.id = c.policy_id where c.currency = 'INR' and c.line = 'Motor' order by c.claim_number");
        var amounts = loss.Select(value => decimal.Parse(value, CultureInfo.InvariantCulture)).ToList();
        Assert.Contains(amounts, amount => amount > 50_000m);
        Assert.Contains(amounts, amount => amount <= 50_000m); // the advisory fires only above 50,000 (AC-69.1/69.2)
    }

    [Fact]
    public async Task DOM59_17_every_claim_past_Lodged_has_an_initial_Indemnity_reserve_except_the_one_showing_no_reserve_set()
    {
        await using var connection = await database.OpenConnectionAsync();
        var active = await ActiveFlagsAsync(connection, factory.Services, DateTimeOffset.UtcNow);

        var without = await ListAsync(connection,
            "select c.claim_number from claims.claims c where c.status <> 'Lodged' and not exists "
            + "(select 1 from claims.reserve_movements r where r.claim_id = c.id and r.cost_type = 'Indemnity' and r.kind = 'Initial') order by 1");

        Assert.Equal(["IE-MOT-000177"], without);
        Assert.Contains(NeedsAttentionFlag.NoReserveSet, active["IE-MOT-000177"]);
    }

    [Fact]
    public async Task DOM59_18_further_claims_open_without_follow_up_loss_on_the_expiry_date_and_the_reopened_late_invoice_claim()
    {
        await using var connection = await database.OpenConnectionAsync();
        var active = await ActiveFlagsAsync(connection, factory.Services, DateTimeOffset.UtcNow);

        Assert.Contains(active, pair => pair.Value.Contains(NeedsAttentionFlag.NoFollowUpDate));

        // A loss on the expiry date is covered: no coverage alert.
        var onExpiry = await ListAsync(connection,
            "select c.claim_number from claims.claims c join policy.policies p on p.id = c.policy_id where c.date_of_loss = p.expiry_date order by 1");
        Assert.NotEmpty(onExpiry);
        Assert.All(onExpiry, number => Assert.DoesNotContain(NeedsAttentionFlag.CoverageAlert, active[number]));

        // H50: UK-MOT-000180 reopened for a late invoice, no "no reserve set" flag.
        Assert.Equal("InAssessment|1", await ScalarAsync(connection, "select status || '|' || reopen_count from claims.claims where claim_number = 'UK-MOT-000180'"));
        Assert.DoesNotContain(NeedsAttentionFlag.NoReserveSet, active["UK-MOT-000180"]);
    }

    // ---- DOM-20, DOM-21, DOM-54, claim numbers ------------------------------------------------------------------------

    [Fact]
    public async Task DOM20_every_date_of_loss_is_on_or_before_the_reported_date_which_is_not_in_the_future()
    {
        await using var connection = await database.OpenConnectionAsync();

        Assert.Equal(0L, await CountAsync(connection,
            "select count(*) from claims.claims where date_of_loss > (reported_at at time zone 'UTC')::date or reported_at > now()"));
    }

    [Fact]
    public async Task DOM21_every_claims_line_matches_its_policys_line()
    {
        await using var connection = await database.OpenConnectionAsync();

        Assert.Equal(0L, await CountAsync(connection,
            "select count(*) from claims.claims c join policy.policies p on p.id = c.policy_id where p.line <> c.line or p.market <> c.market or p.currency <> c.currency"));
    }

    [Fact]
    public async Task DOM54_every_claims_risk_object_matches_its_line()
    {
        await using var connection = await database.OpenConnectionAsync();

        Assert.Equal(0L, await CountAsync(connection,
            "select count(*) from claims.claims c join policy.policies p on p.id = c.policy_id where "
            + "(c.line = 'Motor' and (p.risk_kind <> 'Vehicle' or p.vehicle_registration is null or p.vehicle_make is null or p.vehicle_model is null)) "
            + "or (c.line = 'Property' and (p.risk_kind <> 'Property' or p.property_address is null))"));
    }

    [Fact]
    public async Task FR124_claim_numbers_follow_the_format_are_unique_and_the_demo_has_at_most_500_claims()
    {
        await using var connection = await database.OpenConnectionAsync();

        Assert.Equal(0L, await CountAsync(connection, "select count(*) from claims.claims where claim_number !~ '^[A-Z]{2}-(MOT|PRP)-[0-9]{6}$'"));
        Assert.Equal(await CountAsync(connection, "select count(*) from claims.claims"), await CountAsync(connection, "select count(distinct claim_number) from claims.claims"));
        Assert.InRange(await CountAsync(connection, "select count(*) from claims.claims"), 1L, 500L);
    }

    [Fact]
    public async Task H52_the_last_line_of_IE_MOT_000170s_Declined_letter_is_the_complaints_body_read_from_ReferenceLabels()
    {
        await using var connection = await database.OpenConnectionAsync();

        var body = (string?)await ScalarAsync(connection,
            "select l.body from communications.letters l join claims.claims c on c.id = l.claim_id where c.claim_number = 'IE-MOT-000170' and l.template_key = 'Declined'");
        Assert.False(string.IsNullOrWhiteSpace(body));

        var expected = new ReferenceLabels().Get(ReferenceLabelKind.MarketComplaintsBody, "IE", CultureInfo.GetCultureInfo("en"));
        var lastLine = body.TrimEnd().Split('\n')[^1].Trim();
        Assert.Equal(expected, lastLine);
    }

    // ---- NFR-19, VN-04, VN-05: relative dates ---------------------------------------------------------------------------

    [Theory]
    [InlineData(2026, 3, 11)]
    [InlineData(2027, 8, 18)]
    public async Task VN04_seeded_with_the_clock_on_a_different_date_every_flag_scenario_still_holds(int year, int month, int day)
    {
        var now = new DateTimeOffset(year, month, day, 10, 30, 0, TimeSpan.Zero);
        var fake = new FakeTimeProvider(now);
        await using var derived = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(fake);
        }));

        TestDatabase.EnsureTestTarget(derived.Services.GetRequiredService<IConfiguration>().GetConnectionString("Workbench") ?? string.Empty);
        await using (var scope = derived.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ReseedCommand>().RunAsync(Cancellation);
        }

        await using var connection = await database.OpenConnectionAsync();
        var active = await ActiveFlagsAsync(connection, derived.Services, now);

        foreach (var flag in Enum.GetValues<NeedsAttentionFlag>())
        {
            Assert.True(active.Values.Any(flags => flags.Contains(flag)), $"On {now:yyyy-MM-dd} no seeded claim shows {flag}.");
        }

        Assert.Contains(NeedsAttentionFlag.PickUpOverdue, active["UK-MOT-000150"]);
        Assert.Contains(NeedsAttentionFlag.FollowUpOverdue, active["UK-MOT-000131"]);
        Assert.Contains(NeedsAttentionFlag.ReplyOwed, active["UK-PRP-000144"]);
        Assert.Contains(NeedsAttentionFlag.NoReserveSet, active["IE-MOT-000177"]);
        Assert.DoesNotContain(NeedsAttentionFlag.NoReserveSet, active["UK-MOT-000180"]);

        // The stale Requested payment was requested more than two days before the seeded clock (VN-04).
        Assert.NotEmpty(await ListAsync(connection,
            "select p.id::text from claims.payments p where p.status = 'Requested' and p.requested_at < @t order by 1", ("t", now.AddHours(-48))));

        // DOM-20 against the seeded clock, not the wall clock.
        Assert.Equal(0L, await CountAsync(connection,
            "select count(*) from claims.claims where reported_at > @t or date_of_loss > (reported_at at time zone 'UTC')::date", ("t", now)));
    }

    // ---- helpers --------------------------------------------------------------------------------------------------------

    private static string RemainingExcessSql(string number) =>
        "select to_char(p.excess_amount, 'FM9999999990.00') || '|' || to_char(p.excess_amount - coalesce((select sum(x.excess_applied) from claims.payments x "
        + "where x.claim_id = c.id and x.status in ('Requested', 'Confirmed')), 0), 'FM9999999990.00') "
        + $"from claims.claims c join policy.policies p on p.id = c.policy_id where c.claim_number = '{number}'";

    private static async Task<long> CountAsync(NpgsqlConnection connection, string sql, params (string Name, object? Value)[] parameters) =>
        Convert.ToInt64(await ScalarAsync(connection, sql, parameters), CultureInfo.InvariantCulture);

    private static async Task<object?> ScalarAsync(NpgsqlConnection connection, string sql, params (string Name, object? Value)[] parameters) =>
        await TestDatabase.ScalarAsync(connection, null, sql, parameters);

    private static async Task<List<string>> ListAsync(NpgsqlConnection connection, string sql, params (string Name, object? Value)[] parameters)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        var values = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(Cancellation);
        while (await reader.ReadAsync(Cancellation))
        {
            values.Add(reader.GetString(0));
        }

        return values;
    }

    /// <summary>
    /// The active needs-attention flags of every claim at <paramref name="now"/>: the Domain's <see cref="FlagRules"/>
    /// over facts read with plain SQL (design.md LLD "Flags", the facts projection definitions).
    /// </summary>
    private static async Task<Dictionary<string, HashSet<NeedsAttentionFlag>>> ActiveFlagsAsync(
        NpgsqlConnection connection,
        IServiceProvider services,
        DateTimeOffset now)
    {
        var defaults = services.GetRequiredService<IBusinessDefaults>().Current;
        var rules = new FlagRules(FlagEvaluationContext.Create(now, DateOnly.FromDateTime(now.UtcDateTime), defaults));
        var predicates = Enum.GetValues<NeedsAttentionFlag>().ToDictionary(flag => flag, flag => rules.For(flag).Compile());

        const string sql =
            "select c.claim_number, c.status, c.market, c.follow_up_date, c.reported_at, c.date_of_loss, p.inception_date, p.expiry_date, p.cancellation_date, "
            + "exists (select 1 from communications.messages m where m.claim_id = c.id and m.direction = 'Inbound' and not exists "
            + "(select 1 from communications.messages n where n.claim_id = m.claim_id and n.repairer_id = m.repairer_id and (n.occurred_at, n.sequence) > (m.occurred_at, m.sequence))), "
            + "(select max(a.occurred_at) from audit.audit_events a where a.claim_id = c.id and a.event_type in ('PickedUp', 'Reopened')), "
            + "(select max(r.occurred_at) from claims.reserve_movements r where r.claim_id = c.id and r.cost_type = 'Indemnity' and r.kind <> 'Release'), "
            + "c.reopen_count, "
            + "coalesce((select sum(x.net_amount) from claims.payments x where x.claim_id = c.id and x.cost_type = 'Indemnity' and x.status = 'Confirmed'), 0), "
            + "exists (select 1 from claims.payments f where f.claim_id = c.id and f.status = 'Failed' and not exists (select 1 from claims.payments r where r.retry_of_payment_id = f.id)), "
            + "(select min(x.requested_at) from claims.payments x where x.claim_id = c.id and x.status = 'Requested') "
            + "from claims.claims c join policy.policies p on p.id = c.policy_id";

        var result = new Dictionary<string, HashSet<NeedsAttentionFlag>>(StringComparer.Ordinal);
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(Cancellation);
        while (await reader.ReadAsync(Cancellation))
        {
            var facts = new ClaimFlagFacts(
                Enum.Parse<ClaimStatus>(reader.GetString(1)),
                reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetFieldValue<DateOnly>(3),
                reader.GetFieldValue<DateTimeOffset>(4),
                reader.GetFieldValue<DateOnly>(5),
                reader.GetFieldValue<DateOnly>(6),
                reader.GetFieldValue<DateOnly>(7),
                reader.IsDBNull(8) ? null : reader.GetFieldValue<DateOnly>(8),
                reader.GetBoolean(9),
                reader.IsDBNull(10) ? null : reader.GetFieldValue<DateTimeOffset>(10),
                reader.IsDBNull(11) ? null : reader.GetFieldValue<DateTimeOffset>(11),
                reader.GetInt32(12),
                reader.GetDecimal(13),
                reader.GetBoolean(14),
                reader.IsDBNull(15) ? null : reader.GetFieldValue<DateTimeOffset>(15));
            result[reader.GetString(0)] = [.. predicates.Where(pair => pair.Value(facts)).Select(pair => pair.Key)];
        }

        return result;
    }
}
