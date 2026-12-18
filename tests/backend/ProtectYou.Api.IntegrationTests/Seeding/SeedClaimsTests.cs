using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Infrastructure.Seeding;

namespace ProtectYou.Api.IntegrationTests.Seeding;

/// <summary>
/// Tasks T4.01 and T4.02: the seeded claims (design.md Seed outline). Part 1: UK-MOT-000123, UK-MOT-000124,
/// UK-MOT-000101, UK-MOT-000150, UK-MOT-000131, UK-PRP-000144, AU-PRP-000140, US-PRP-000160, FR-PRP-000210,
/// IN-PRP-000301, IN-MOT-000201, IN-MOT-000202, AU-MOT-000123 (AC-22.x, AC-24.x, AC-34.x, AC-35.1, AC-36.x, AC-69.1,
/// AC-69.2). Part 2: IE-MOT-000170, IE-MOT-000177, UK-MOT-000180 (H50), UK-MOT-000190, UK-MOT-000191/000192,
/// UK-PRP-000195, IE-PRP-000196 and the "further claims" (code audit T4.01 follow-ups (a)–(c)). FR-129…FR-132, DOM-59.
/// Every row is present with its status, figures and relative dates; every seeded record has its audit event; seeded
/// letters, IE-MOT-000170's Declined letter included, are rendered in the default language; closures store the decline
/// reason code only; Confirmed payments take the generated reference. The full DOM-59 integrity assertions follow in
/// T8.05. This class reads demo data, so it reseeds first (design.md "Demo data in integration tests").
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class SeedClaimsTests(TestDatabase database) : IAsyncLifetime
{
    private static readonly string[] Numbers =
    [
        "AU-MOT-000123", "AU-PRP-000140", "FR-PRP-000210", "IE-MOT-000170", "IE-MOT-000177", "IE-PRP-000196", "IN-MOT-000201",
        "IN-MOT-000202", "IN-PRP-000301", "UK-MOT-000101", "UK-MOT-000123", "UK-MOT-000124", "UK-MOT-000131", "UK-MOT-000150",
        "UK-MOT-000180", "UK-MOT-000182", "UK-MOT-000183", "UK-MOT-000184", "UK-MOT-000185", "UK-MOT-000187", "UK-MOT-000188",
        "UK-MOT-000189", "UK-MOT-000190", "UK-MOT-000191", "UK-MOT-000192", "UK-MOT-000193", "UK-MOT-000194", "UK-PRP-000144", "UK-PRP-000186", "UK-PRP-000195",
        "US-PRP-000160",
    ];

    private readonly WorkbenchFactory factory = new(database);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await factory.ReseedAsync();

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public async Task Every_row_is_seeded_with_its_status_outcome_assignee_and_currency()
    {
        await using var connection = await database.OpenConnectionAsync();

        Assert.Equal(
            [
                "AU-MOT-000123|InAssessment||adjuster.a|AUD|Motor",
                "AU-PRP-000140|InAssessment||adjuster.b|AUD|Property",
                "FR-PRP-000210|InAssessment||adjuster.a|EUR|Property",
                "IE-MOT-000170|Closed|Declined|adjuster.b|EUR|Motor",
                "IE-MOT-000177|InAssessment||adjuster.b|EUR|Motor",
                "IE-PRP-000196|Closed|Declined|adjuster.b|EUR|Property",
                "IN-MOT-000201|InAssessment||adjuster.a|INR|Motor",
                "IN-MOT-000202|InAssessment||adjuster.b|INR|Motor",
                "IN-PRP-000301|InAssessment||adjuster.b|INR|Property",
                "UK-MOT-000101|Closed|Settled|adjuster.a|GBP|Motor",
                "UK-MOT-000123|Approved||adjuster.a|GBP|Motor",
                "UK-MOT-000124|InAssessment||adjuster.a|GBP|Motor",
                "UK-MOT-000131|AwaitingInformation||adjuster.a|GBP|Motor",
                "UK-MOT-000150|Lodged|||GBP|Motor",
                "UK-MOT-000180|InAssessment||adjuster.a|GBP|Motor",
                "UK-MOT-000182|Approved||adjuster.a|GBP|Motor",
                "UK-MOT-000183|Approved||adjuster.b|GBP|Motor",
                "UK-MOT-000184|InAssessment||adjuster.a|GBP|Motor",
                "UK-MOT-000185|InAssessment||adjuster.b|GBP|Motor",
                "UK-MOT-000187|Closed|Declined|adjuster.a|GBP|Motor",
                "UK-MOT-000188|Approved||adjuster.a|GBP|Motor",
                "UK-MOT-000189|Approved||adjuster.b|GBP|Motor",
                "UK-MOT-000190|Closed|Withdrawn|adjuster.a|GBP|Motor",
                "UK-MOT-000191|Closed|Duplicate|adjuster.b|GBP|Motor",
                "UK-MOT-000192|InAssessment||adjuster.b|GBP|Motor",
                "UK-MOT-000193|Approved||adjuster.a|GBP|Motor",
                "UK-MOT-000194|Approved||adjuster.b|GBP|Motor",
                "UK-PRP-000144|Closed|Settled|adjuster.a|GBP|Property",
                "UK-PRP-000186|Approved||adjuster.a|GBP|Property",
                "UK-PRP-000195|InAssessment||adjuster.a|GBP|Property",
                "US-PRP-000160|InAssessment||adjuster.b|USD|Property",
            ],
            await ListAsync(connection,
                "select c.claim_number || '|' || c.status || '|' || coalesce(c.closure_outcome, '') || '|' || coalesce(u.username, '') || '|' || c.currency || '|' || c.line "
                + "from claims.claims c left join identity.users u on u.id = c.assignee_id order by c.claim_number"));

        // Each claim is on a policy of its market and line: its market's base policy, except UK-MOT-000189 on the
        // expired UK motor scenario policy; UK-MOT-000123 and UK-MOT-000124 share one (AC-22.2), and so do the
        // Duplicate UK-MOT-000191 and its original UK-MOT-000192.
        Assert.Equal(0L, await ScalarAsync(connection,
            "select count(*) from claims.claims c join policy.policies p on p.id = c.policy_id where p.market <> c.market or p.line <> c.line or p.currency <> c.currency"));
        Assert.Equal(1L, await ScalarAsync(connection,
            "select count(distinct policy_id) from claims.claims where claim_number in ('UK-MOT-000123', 'UK-MOT-000124')"));
        Assert.Equal(1L, await ScalarAsync(connection,
            "select count(distinct policy_id) from claims.claims where claim_number in ('UK-MOT-000191', 'UK-MOT-000192')"));
        Assert.Equal(
            ["UK-MOT-000189|UK-POL-MOT-000002"],
            await ListAsync(connection,
                "select c.claim_number || '|' || p.policy_number from claims.claims c join policy.policies p on p.id = c.policy_id where p.policy_number not like '%-000001'"));
    }

    [Fact]
    public async Task Reserves_payments_and_excess_carry_the_figures_the_rows_name()
    {
        await using var connection = await database.OpenConnectionAsync();

        // claim | Indemnity reserve | Indemnity paid | Expense reserve | Expense paid (net of Confirmed payments).
        Assert.Equal(
            [
                "AU-MOT-000123|4200.00|0.00|1250.00|0.00",
                "AU-PRP-000140|18750.50|0.00|1320.00|0.00",
                "FR-PRP-000210|7480.00|0.00|0.00|0.00",
                "IE-MOT-000170|0.00|0.00|0.00|0.00",
                "IE-MOT-000177|0.00|0.00|0.00|0.00",
                "IE-PRP-000196|0.00|0.00|450.00|450.00",
                "IN-MOT-000201|46000.00|0.00|0.00|0.00",
                "IN-MOT-000202|45000.00|0.00|0.00|0.00",
                "IN-PRP-000301|125000.00|0.00|12500.00|0.00",
                "UK-MOT-000101|1800.00|1800.00|250.00|250.00",
                "UK-MOT-000123|3000.00|0.00|0.00|0.00",
                "UK-MOT-000124|2500.00|0.00|0.00|0.00",
                "UK-MOT-000131|1200.00|0.00|0.00|0.00",
                "UK-MOT-000150|0.00|0.00|0.00|0.00",
                "UK-MOT-000180|1800.00|1800.00|180.00|0.00",
                "UK-MOT-000182|2200.00|0.00|0.00|0.00",
                "UK-MOT-000183|1600.00|0.00|0.00|0.00",
                "UK-MOT-000184|1100.00|0.00|300.00|0.00",
                "UK-MOT-000185|1300.00|0.00|0.00|0.00",
                "UK-MOT-000187|0.00|0.00|0.00|0.00",
                "UK-MOT-000188|750.00|0.00|0.00|0.00",
                "UK-MOT-000189|350.00|0.00|0.00|0.00",
                "UK-MOT-000190|0.00|0.00|0.00|0.00",
                "UK-MOT-000191|0.00|0.00|0.00|0.00",
                "UK-MOT-000192|650.00|0.00|0.00|0.00",
                "UK-MOT-000193|8000.00|0.00|0.00|0.00",
                "UK-MOT-000194|7000.00|3000.00|0.00|0.00",
                "UK-PRP-000144|1750.00|1750.00|0.00|0.00",
                "UK-PRP-000186|2000.00|1850.00|0.00|0.00",
                "UK-PRP-000195|4000.00|0.00|600.00|600.00",
                "US-PRP-000160|24600.75|0.00|2150.00|0.00",
            ],
            await ListAsync(connection,
                "select c.claim_number"
                + " || '|' || to_char(coalesce((select sum(delta_amount) from claims.reserve_movements r where r.claim_id = c.id and r.cost_type = 'Indemnity'), 0), 'FM9999999990.00')"
                + " || '|' || to_char(coalesce((select sum(net_amount) from claims.payments p where p.claim_id = c.id and p.cost_type = 'Indemnity' and p.status = 'Confirmed'), 0), 'FM9999999990.00')"
                + " || '|' || to_char(coalesce((select sum(delta_amount) from claims.reserve_movements r where r.claim_id = c.id and r.cost_type = 'Expense'), 0), 'FM9999999990.00')"
                + " || '|' || to_char(coalesce((select sum(net_amount) from claims.payments p where p.claim_id = c.id and p.cost_type = 'Expense' and p.status = 'Confirmed'), 0), 'FM9999999990.00')"
                + " from claims.claims c order by c.claim_number"));

        // FR-132: every claim past Lodged has an Initial Indemnity reserve, except IE-MOT-000177 ("no reserve set"),
        // which has no movement at all; the Lodged claim has no movement.
        Assert.Equal(
            ["IE-MOT-000177"],
            await ListAsync(connection,
                "select c.claim_number from claims.claims c where c.status <> 'Lodged' and not exists (select 1 from claims.reserve_movements r where r.claim_id = c.id and r.cost_type = 'Indemnity' and r.kind = 'Initial')"));
        Assert.Equal(0L, await ScalarAsync(connection,
            "select count(*) from claims.reserve_movements r join claims.claims c on c.id = r.claim_id where c.claim_number = 'IE-MOT-000177'"));
        Assert.Equal(0L, await ScalarAsync(connection,
            "select count(*) from claims.reserve_movements r join claims.claims c on c.id = r.claim_id where c.status = 'Lodged'"));

        // AC-24.1, AC-24.5: UK-MOT-000101's Indemnity payment took the whole GBP 500.00 excess (gross 2,300.00).
        Assert.Equal(
            ["1|Indemnity|Claimant|Confirmed|2300.00|500.00|1800.00", "2|Expense|Vendor|Confirmed|250.00|0.00|250.00"],
            await ListAsync(connection,
                "select p.payment_number || '|' || p.cost_type || '|' || p.payee_type || '|' || p.status || '|' || to_char(p.gross_amount, 'FM9999999990.00') || '|' "
                + "|| to_char(p.excess_applied, 'FM9999999990.00') || '|' || to_char(p.net_amount, 'FM9999999990.00') "
                + "from claims.payments p join claims.claims c on c.id = p.claim_id where c.claim_number = 'UK-MOT-000101' order by p.payment_number"));

        // AC-34.x, AC-36.x: UK-MOT-000123 is Approved with nothing requested, so its GBP 500.00 excess is untouched.
        Assert.Equal(0L, await ScalarAsync(connection,
            "select count(*) from claims.payments p join claims.claims c on c.id = p.claim_id where c.claim_number in ('UK-MOT-000123', 'UK-MOT-000150', 'UK-MOT-000124')"));
        Assert.Equal("500.00", await ScalarAsync(connection,
            "select to_char(p.excess_amount, 'FM9999999990.00') from claims.claims c join policy.policies p on p.id = c.policy_id where c.claim_number = 'UK-MOT-000123'"));

        // AC-35.1, AC-69.1/69.2: the AU and IN motor excesses are the base-policy figures.
        Assert.Equal(
            ["AU-MOT-000123|600.00", "IN-MOT-000201|5000.00", "IN-MOT-000202|5000.00"],
            await ListAsync(connection,
                "select c.claim_number || '|' || to_char(p.excess_amount, 'FM9999999990.00') from claims.claims c join policy.policies p on p.id = c.policy_id "
                + "where c.claim_number in ('AU-MOT-000123', 'IN-MOT-000201', 'IN-MOT-000202') order by 1"));
    }

    [Fact]
    public async Task Dates_are_relative_to_the_seed_run()
    {
        await using var connection = await database.OpenConnectionAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // UK-MOT-000150 was reported more than 48 hours ago (pick-up overdue) and is still Lodged.
        var hours = Convert.ToDouble(await ScalarAsync(connection,
            "select extract(epoch from (now() - reported_at)) / 3600 from claims.claims where claim_number = 'UK-MOT-000150'"), CultureInfo.InvariantCulture);
        Assert.InRange(hours, 48.5, 100);

        // UK-MOT-000131's follow-up date is yesterday (follow-up overdue); every other claim has none (open claims with
        // no follow-up date, DOM-59; closing clears it).
        var followUp = (DateOnly)(await ScalarAsync(connection, "select follow_up_date from claims.claims where claim_number = 'UK-MOT-000131'"))!;
        Assert.InRange(today.DayNumber - followUp.DayNumber, 1, 2);
        Assert.Equal(1L, await ScalarAsync(connection, "select count(*) from claims.claims where follow_up_date is not null"));

        // Every claim: date of loss <= reported date <= today, reported in the past.
        Assert.Equal(0L, await ScalarAsync(connection,
            "select count(*) from claims.claims c where c.date_of_loss > (c.reported_at at time zone 'UTC')::date or c.reported_at >= now()"));

        // Every loss lies within its policy's cover, except UK-MOT-000188's, which is before inception (coverage alert).
        Assert.Equal(
            ["UK-MOT-000188"],
            await ListAsync(connection,
                "select c.claim_number from claims.claims c join policy.policies p on p.id = c.policy_id "
                + "where c.date_of_loss < p.inception_date or c.date_of_loss > p.expiry_date or c.date_of_loss >= p.cancellation_date"));

        // UK-MOT-000189's loss is on the expiry date of a policy whose cover ended in the past (covered, no alert).
        Assert.Equal(true, await ScalarAsync(connection,
            "select c.date_of_loss = p.expiry_date and p.expiry_date < current_date and p.cancellation_date is null "
            + "from claims.claims c join policy.policies p on p.id = c.policy_id where c.claim_number = 'UK-MOT-000189'"));
    }

    [Fact]
    public async Task Every_seeded_record_has_its_audit_event()
    {
        await using var connection = await database.OpenConnectionAsync();

        // Each version after 1 has exactly one versioned audit event (LD-03): versions 2..version, no gap, none extra.
        Assert.Equal(0L, await ScalarAsync(connection,
            "select count(*) from claims.claims c where (select count(*) from audit.audit_events a where a.claim_id = c.id and a.claim_version is not null) <> c.version - 1 "
            + "or exists (select 1 from audit.audit_events a where a.claim_id = c.id and a.claim_version is not null and (a.claim_version < 2 or a.claim_version > c.version))"));

        // Every reserve movement and payment state change carries the id of an audit event of its claim.
        Assert.Equal(0L, await ScalarAsync(connection,
            "select count(*) from claims.reserve_movements r where not exists (select 1 from audit.audit_events a where a.id = r.audit_event_id and a.claim_id = r.claim_id)"));
        Assert.Equal(0L, await ScalarAsync(connection,
            "select count(*) from claims.payment_state_changes s join claims.payments p on p.id = s.payment_id "
            + "where not exists (select 1 from audit.audit_events a where a.id = s.audit_event_id and a.claim_id = p.claim_id)"));

        // Every message has its RepairerMessageSent or RepairerReplyLogged event linked to it.
        Assert.Equal(0L, await ScalarAsync(connection,
            "select count(*) from communications.messages m where not exists (select 1 from audit.audit_events a where a.linked_entity_id = m.id and a.claim_id = m.claim_id "
            + "and a.event_type = case m.direction when 'Outbound' then 'RepairerMessageSent' else 'RepairerReplyLogged' end)"));

        // Every event has an actor of the seeded users; no letter failed.
        Assert.Equal(0L, await ScalarAsync(connection,
            "select count(*) from audit.audit_events a where a.actor_id is null or not exists (select 1 from identity.users u where u.id = a.actor_id)"));
        Assert.Equal(0L, await ScalarAsync(connection, "select count(*) from audit.audit_events where event_type = 'NotificationFailed'"));
    }

    [Fact]
    public async Task UK_PRP_000144_is_closed_with_the_repairers_reply_as_its_latest_message()
    {
        await using var connection = await database.OpenConnectionAsync();

        Assert.Equal(
            ["Outbound|Hollybrook Property Repairs", "Inbound|Hollybrook Property Repairs"],
            await ListAsync(connection,
                "select m.direction || '|' || r.name from communications.messages m join claims.claims c on c.id = m.claim_id "
                + "join repairer_network.repairers r on r.id = m.repairer_id where c.claim_number = 'UK-PRP-000144' order by m.occurred_at, m.sequence"));

        // The reply came in after the close (reply owed on a closed claim).
        Assert.Equal(true, await ScalarAsync(connection,
            "select max(m.occurred_at) > (select max(a.occurred_at) from audit.audit_events a where a.claim_id = c.id and a.event_type = 'Closed') "
            + "from communications.messages m join claims.claims c on c.id = m.claim_id where c.claim_number = 'UK-PRP-000144' and m.direction = 'Inbound' group by c.id"));
    }

    [Fact]
    public async Task Seeded_letters_are_rendered_in_the_default_language()
    {
        await using var connection = await database.OpenConnectionAsync();

        // One letter of each template (DOM-59), IE-MOT-000170's Declined letter included.
        Assert.Equal(
            [
                "IE-MOT-000170|Declined|Claimant|Siobhan Carrowmore|Decision on your claim IE-MOT-000170",
                "IE-PRP-000196|Declined|Claimant|Ciaran Dunmore|Decision on your claim IE-PRP-000196",
                "UK-MOT-000101|Approved|Claimant|Thomas Ashdown-Pryce|Your claim UK-MOT-000101 has been approved",
                "UK-MOT-000101|PaymentAdviceClaimant|Claimant|Thomas Ashdown-Pryce|Payment on your claim UK-MOT-000101",
                "UK-MOT-000123|Approved|Claimant|Eleanor Whitcombe|Your claim UK-MOT-000123 has been approved",
                "UK-MOT-000180|Approved|Claimant|Rebecca Thornbury|Your claim UK-MOT-000180 has been approved",
                "UK-MOT-000180|PaymentAdviceRepairer|Repairer|Northside Motors|Payment for claim UK-MOT-000180",
                "UK-MOT-000182|Approved|Claimant|Samuel Okonkwo-Hart|Your claim UK-MOT-000182 has been approved",
                "UK-MOT-000183|Approved|Claimant|Lucy Penhallow|Your claim UK-MOT-000183 has been approved",
                "UK-MOT-000187|Declined|Claimant|Chloe Barrowfield|Decision on your claim UK-MOT-000187",
                "UK-MOT-000188|Approved|Claimant|Edward Kingsmere|Your claim UK-MOT-000188 has been approved",
                "UK-MOT-000189|Approved|Claimant|Fiona Gatesby|Your claim UK-MOT-000189 has been approved",
                "UK-MOT-000193|Approved|Claimant|Harriet Lowdham|Your claim UK-MOT-000193 has been approved",
                "UK-MOT-000194|Approved|Claimant|Rupert Ashdown|Your claim UK-MOT-000194 has been approved",
                "UK-MOT-000194|PaymentAdviceRepairer|Repairer|Northside Motors|Payment for claim UK-MOT-000194",
                "UK-PRP-000144|Approved|Claimant|Oliver Brackenridge|Your claim UK-PRP-000144 has been approved",
                "UK-PRP-000144|PaymentAdviceRepairer|Repairer|Hollybrook Property Repairs|Payment for claim UK-PRP-000144",
                "UK-PRP-000186|Approved|Claimant|Nathan Wrexley|Your claim UK-PRP-000186 has been approved",
                "UK-PRP-000186|PaymentAdviceRepairer|Repairer|Hollybrook Property Repairs|Payment for claim UK-PRP-000186",
            ],
            await ListAsync(connection,
                "select c.claim_number || '|' || l.template_key || '|' || l.recipient_type || '|' || l.recipient_name || '|' || l.subject "
                + "from communications.letters l join claims.claims c on c.id = l.claim_id order by 1"));

        // Each letter belongs to its trigger's claim; the body is rendered (placeholders filled, the claim number in it).
        Assert.Equal(0L, await ScalarAsync(connection,
            "select count(*) from communications.letters l where not exists (select 1 from audit.audit_events a where a.id = l.trigger_audit_event_id and a.claim_id = l.claim_id)"));
        Assert.Equal(0L, await ScalarAsync(connection,
            "select count(*) from communications.letters l join claims.claims c on c.id = l.claim_id where position('{' in l.body) > 0 or position(c.claim_number in l.body) = 0"));
        Assert.Equal(1L, await ScalarAsync(connection,
            "select count(*) from communications.letters l join claims.claims c on c.id = l.claim_id "
            + "where c.claim_number = 'UK-MOT-000101' and l.template_key = 'PaymentAdviceClaimant' and position('SIM-UK-MOT-000101-1' in l.body) > 0"));
    }

    [Fact]
    public async Task Confirmed_payments_take_their_reference_from_the_generator()
    {
        var generator = factory.Services.GetRequiredService<IPaymentReferenceGenerator>();
        await using var connection = await database.OpenConnectionAsync();

        var rows = await ListAsync(connection,
            "select c.claim_number || '|' || p.payment_number || '|' || p.reference from claims.payments p join claims.claims c on c.id = p.claim_id "
            + "where p.status = 'Confirmed' order by 1");

        Assert.Equal(8, rows.Count);
        Assert.All(rows, row =>
        {
            var parts = row.Split('|');
            Assert.Equal(generator.NextReference(ClaimNumber.Normalize(parts[0]), int.Parse(parts[1], CultureInfo.InvariantCulture)), parts[2]);
        });
    }

    [Fact]
    public async Task The_catalogue_holds_exactly_the_rows_of_the_full_catalogue()
    {
        Assert.Equal(Numbers, SeedScenarioCatalogue.Claims.Select(c => c.Number).Order(StringComparer.Ordinal));

        await using var connection = await database.OpenConnectionAsync();
        Assert.Equal(Numbers, await ListAsync(connection, "select claim_number from claims.claims order by claim_number"));
    }

    [Fact]
    public async Task Closed_claims_show_each_outcome_and_store_decline_reason_codes_only()
    {
        await using var connection = await database.OpenConnectionAsync();

        // DOM-59 "each outcome"; the decline reason is the configured code, never a label (H52).
        Assert.Equal(
            ["Declined", "Duplicate", "Settled", "Withdrawn"],
            await ListAsync(connection, "select distinct closure_outcome from claims.claims where status = 'Closed' order by 1"));
        Assert.Equal(
            ["IE-MOT-000170|Excluded", "IE-PRP-000196|NotCovered", "UK-MOT-000187|BelowExcess"],
            await ListAsync(connection,
                "select claim_number || '|' || decline_reason from claims.claims where closure_outcome = 'Declined' and customer_explanation is not null order by 1"));
        Assert.Equal(0L, await ScalarAsync(connection,
            "select count(*) from claims.claims where (closure_outcome = 'Declined') <> (decline_reason is not null)"));

        // UK-MOT-000190 keeps its Withdrawn text.
        Assert.Equal(
            "The claimant decided to pay for the repair privately and withdrew the claim.",
            await ScalarAsync(connection, "select closure_text from claims.claims where claim_number = 'UK-MOT-000190'"));

        // Closing released the remaining reserve of both cost types (DOM-83): nothing outstanding on a closed claim.
        Assert.Equal(0L, await ScalarAsync(connection,
            "select count(*) from claims.claims c where c.status = 'Closed' and ("
            + "coalesce((select sum(delta_amount) from claims.reserve_movements r where r.claim_id = c.id), 0) "
            + "<> coalesce((select sum(net_amount) from claims.payments p where p.claim_id = c.id and p.status = 'Confirmed'), 0))"));
    }

    [Fact]
    public async Task IE_MOT_000170s_Declined_letter_is_rendered_in_the_default_language()
    {
        await using var connection = await database.OpenConnectionAsync();

        var body = (string)(await ScalarAsync(connection,
            "select l.body from communications.letters l join claims.claims c on c.id = l.claim_id "
            + "where c.claim_number = 'IE-MOT-000170' and l.template_key = 'Declined'"))!;

        // The default-language label of the stored code, the claimant, the number and the explanation, all filled.
        Assert.StartsWith("Dear Siobhan Carrowmore,", body, StringComparison.Ordinal);
        Assert.Contains("IE-MOT-000170", body, StringComparison.Ordinal);
        Assert.Contains("Reason: Excluded under your policy", body, StringComparison.Ordinal);
        Assert.Contains("Your policy excludes damage that happens while the car is used for paid deliveries", body, StringComparison.Ordinal);
        Assert.DoesNotContain("{", body, StringComparison.Ordinal);

        // The letter's trigger is the claim's Closed event.
        Assert.Equal("Closed", await ScalarAsync(connection,
            "select a.event_type from communications.letters l join audit.audit_events a on a.id = l.trigger_audit_event_id "
            + "join claims.claims c on c.id = l.claim_id where c.claim_number = 'IE-MOT-000170' and l.template_key = 'Declined'"));
    }

    [Fact]
    public async Task UK_MOT_000191_is_a_Duplicate_of_UK_MOT_000192_whose_history_shows_the_DuplicateRecorded_entry()
    {
        await using var connection = await database.OpenConnectionAsync();

        Assert.Equal(true, await ScalarAsync(connection,
            "select d.duplicate_of_claim_id = o.id from claims.claims d, claims.claims o where d.claim_number = 'UK-MOT-000191' and o.claim_number = 'UK-MOT-000192'"));

        // Exactly one DuplicateRecorded event, on the original: unversioned, linked to the duplicate, related to the
        // duplicate's Closed event, at the same instant, naming the duplicate's number.
        Assert.Equal(
            ["UK-MOT-000192"],
            await ListAsync(connection,
                "select c.claim_number from audit.audit_events a join claims.claims c on c.id = a.claim_id where a.event_type = 'DuplicateRecorded'"));
        Assert.Equal(1L, await ScalarAsync(connection,
            "select count(*) from audit.audit_events r join claims.claims o on o.id = r.claim_id and o.claim_number = 'UK-MOT-000192' "
            + "join claims.claims d on d.claim_number = 'UK-MOT-000191' "
            + "join audit.audit_events closed on closed.id = r.related_event_id and closed.claim_id = d.id and closed.event_type = 'Closed' "
            + "where r.event_type = 'DuplicateRecorded' and r.claim_version is null and r.linked_entity_type = 'Claim' and r.linked_entity_id = d.id "
            + "and r.occurred_at = closed.occurred_at and r.summary::text like '%UK-MOT-000191%' and closed.summary::text like '%UK-MOT-000192%'"));

        // The original is still open and untouched by the duplicate's close (version unchanged by the append).
        Assert.Equal("InAssessment", await ScalarAsync(connection, "select status from claims.claims where claim_number = 'UK-MOT-000192'"));
    }

    [Fact]
    public async Task UK_MOT_000188_is_Approved_with_a_coverage_override_reason_and_an_active_alert()
    {
        await using var connection = await database.OpenConnectionAsync();

        Assert.Equal(
            ["UK-MOT-000188|The broker confirmed the policy start date was keyed late; cover was in force on the date of loss."],
            await ListAsync(connection,
                "select c.claim_number || '|' || a.reason from audit.audit_events a join claims.claims c on c.id = a.claim_id "
                + "where a.event_type = 'Approved' and a.reason is not null"));

        // Its date of loss is before its policy's inception, so the alert is still active (DOM-22).
        Assert.Equal(true, await ScalarAsync(connection,
            "select c.date_of_loss < p.inception_date and c.status = 'Approved' from claims.claims c join policy.policies p on p.id = c.policy_id where c.claim_number = 'UK-MOT-000188'"));
    }

    [Fact]
    public async Task Payments_are_Requested_Failed_and_Cancelled_as_the_further_claims_need()
    {
        await using var connection = await database.OpenConnectionAsync();

        // claim | number | cost type | status | failure or cancel reason, for every payment that is not Confirmed.
        Assert.Equal(
            [
                "UK-MOT-000182|1|Indemnity|Requested|",
                "UK-MOT-000183|1|Indemnity|Failed|SimulatedRejection",
                "UK-MOT-000184|1|Expense|Cancelled|The assessor's visit is no longer needed; the repairer's photos are enough.",
                "UK-MOT-000193|1|Indemnity|Requested|",
                "UK-MOT-000194|2|Indemnity|Requested|",
            ],
            await ListAsync(connection,
                "select c.claim_number || '|' || p.payment_number || '|' || p.cost_type || '|' || p.status || '|' || coalesce(p.failure_reason, p.cancel_reason, '') "
                + "from claims.payments p join claims.claims c on c.id = p.claim_id where p.status <> 'Confirmed' order by 1"));

        // The Requested payment is older than 48 hours; the Failed payment has no retry.
        var hours = Convert.ToDouble(await ScalarAsync(connection,
            "select extract(epoch from (now() - p.requested_at)) / 3600 from claims.payments p join claims.claims c on c.id = p.claim_id "
            + "where c.claim_number = 'UK-MOT-000182'"), CultureInfo.InvariantCulture);
        Assert.InRange(hours, 48.5, 100);
        Assert.Equal(0L, await ScalarAsync(connection, "select count(*) from claims.payments where retry_of_payment_id is not null"));

        // Expense paid on an open claim (UK-PRP-000195) and on a declined claim (IE-PRP-000196), to the surveyor.
        Assert.Equal(
            ["IE-PRP-000196|Declined|Vendor|Surveyor", "UK-PRP-000195||Vendor|Surveyor"],
            await ListAsync(connection,
                "select c.claim_number || '|' || coalesce(c.closure_outcome, '') || '|' || p.payee_type || '|' || p.expense_label "
                + "from claims.payments p join claims.claims c on c.id = p.claim_id where p.cost_type = 'Expense' and p.status = 'Confirmed' "
                + "and c.claim_number in ('UK-PRP-000195', 'IE-PRP-000196') order by 1"));
    }

    [Fact]
    public async Task Further_claims_show_take_over_reserve_close_to_used_up_and_the_H50_reopen()
    {
        await using var connection = await database.OpenConnectionAsync();

        // UK-MOT-000185 was taken over from adjuster.a by adjuster.b, with the former assignee in its history.
        Assert.Equal(
            ["UK-MOT-000185|adjuster.b"],
            await ListAsync(connection,
                "select c.claim_number || '|' || u.username from audit.audit_events a join claims.claims c on c.id = a.claim_id "
                + "join identity.users u on u.id = a.actor_id where a.event_type = 'TakenOver'"));
        Assert.Equal(true, await ScalarAsync(connection,
            "select a.summary->'changes'->0->>'field' = 'assignee' and a.summary->'changes'->0->>'before' = @former from audit.audit_events a where a.event_type = 'TakenOver'",
            ("former", SeedScenarioCatalogue.AdjusterA.Id.ToString())));

        // UK-PRP-000186: Indemnity available to pay above zero and at most 10 % of the reserve (FR-129).
        Assert.Equal("2000.00|1850.00|150.00", await ScalarAsync(connection,
            "select to_char(r, 'FM9999999990.00') || '|' || to_char(p, 'FM9999999990.00') || '|' || to_char(r - p, 'FM9999999990.00') from ("
            + "select (select sum(delta_amount) from claims.reserve_movements m where m.claim_id = c.id and m.cost_type = 'Indemnity') r, "
            + "(select sum(net_amount) from claims.payments x where x.claim_id = c.id and x.cost_type = 'Indemnity' and x.status in ('Confirmed', 'Requested')) p "
            + "from claims.claims c where c.claim_number = 'UK-PRP-000186') t"));

        // UK-MOT-000180 (H50): reopened once after Settled, an Expense reserve set since, no Indemnity movement since.
        Assert.Equal("1|Settled", await ScalarAsync(connection,
            "select c.reopen_count || '|' || (select a.summary->'facts'->>'previousOutcome' from audit.audit_events a where a.claim_id = c.id and a.event_type = 'Reopened') "
            + "from claims.claims c where c.claim_number = 'UK-MOT-000180'"));
        Assert.Equal(
            ["Expense|Initial"],
            await ListAsync(connection,
                "select r.cost_type || '|' || r.kind from claims.reserve_movements r join claims.claims c on c.id = r.claim_id where c.claim_number = 'UK-MOT-000180' "
                + "and r.occurred_at > (select a.occurred_at from audit.audit_events a where a.claim_id = c.id and a.event_type = 'Reopened')"));
    }

    private static async Task<object?> ScalarAsync(NpgsqlConnection connection, string sql, params (string Name, object? Value)[] parameters) =>
        await TestDatabase.ScalarAsync(connection, null, sql, parameters);

    private static async Task<List<string>> ListAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        var values = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(Cancellation);
        while (await reader.ReadAsync(Cancellation))
        {
            values.Add(reader.GetString(0));
        }

        return values;
    }
}
