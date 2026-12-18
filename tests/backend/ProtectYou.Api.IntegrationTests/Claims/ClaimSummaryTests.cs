using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.Claims;
using ProtectYou.Api.IntegrationTests.Identity;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Api.IntegrationTests.Persistence;
using ProtectYou.Application.Caseload;
using ProtectYou.Application.Claims;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Claims.Flags;
using ProtectYou.Domain.RepairerNetwork;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Persistence;
using ProtectYou.Infrastructure.Seeding;

namespace ProtectYou.Api.IntegrationTests.Claims;

/// <summary>
/// Task T5.02, E11 claim summary (design.md "Read-port signatures (G-2)", E11 contract, LLD-6 E11 row; US-12; AC-12.x,
/// AC-13.x, AC-30.x). Reads the seeded claims over HTTP: the contract fields, both roles, 401, 404 with the number, the
/// masked label and retry texts, positive release amounts, section counts, the claimant id, the newest-first payments and
/// a fixed statement count.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class ClaimSummaryTests(TestDatabase database) : IAsyncLifetime
{
    private const string Approved = "UK-MOT-000123";
    private const string ClosedWithPayments = "UK-MOT-000101";
    private const string Lodged = "UK-MOT-000150";

    private readonly SummaryTestHost host = SummaryTestHost.Create(database);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await host.Factory.ReseedAsync();

    public async ValueTask DisposeAsync() => await host.Factory.DisposeAsync();

    [Fact]
    public async Task The_assignee_reads_an_approved_claim_with_every_contract_field_and_the_version_as_ETag()
    {
        using var client = host.Factory.CreateClient();
        var token = await IdentityWorkbenchFactory.TokenAsync(client, "adjuster.a", host.Factory.DemoPassword);

        using var response = await GetAsync(client, token, "uk-mot-000123");
        var body = await BodyAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var version = (int)body["version"]!;
        Assert.Equal($"\"{version}\"", response.Headers.ETag?.Tag);
        Assert.Equal(Approved, (string?)body["claimNumber"]);
        Assert.Equal("Approved", (string?)body["status"]);
        Assert.Null(body["outcome"]);
        Assert.Null(body["closure"]);
        Assert.Equal("Adjuster A", (string?)body["assignee"]!["displayName"]);
        Assert.Equal(SeedScenarioCatalogue.AdjusterA.Id, (Guid)body["assignee"]!["id"]!);
        Assert.All(body["flags"]!.AsArray(), n => Assert.True(Enum.IsDefined(Enum.Parse<NeedsAttentionFlag>((string)n!))));
        Assert.False((bool)body["coverageAlert"]!);
        Assert.False((bool)body["coverageOverridden"]!);
        Assert.Equal("3000.00", (string?)body["financials"]!["indemnity"]!["reserve"]!["amount"]);
        Assert.Equal("GBP", (string?)body["financials"]!["indemnity"]!["reserve"]!["currency"]);
        Assert.Equal("500.00", (string?)body["policy"]!["excess"]!["amount"]);
        Assert.Equal("500.00", (string?)body["policy"]!["remainingExcess"]!["amount"]);
        Assert.Equal("UK", (string?)body["policy"]!["market"]);
        Assert.Equal("Eleanor Whitcombe", (string?)body["claimant"]!["name"]);
        Assert.Equal("Vehicle", (string?)body["riskObject"]!["kind"]);
        Assert.Contains("RequestIndemnityPayment", body["allowedActions"]!.AsArray().Select(n => (string?)n));
        Assert.Equal("Approved", (string?)body["lastChange"]!["eventType"]);
        Assert.Equal(0, (int)body["sectionCounts"]!["payments"]!);
        Assert.Empty(body["payments"]!.AsArray());
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task A_lodged_claim_unassigned_for_three_days_carries_the_pick_up_overdue_flag_from_the_flag_query()
    {
        using var client = host.Factory.CreateClient();
        var token = await IdentityWorkbenchFactory.TokenAsync(client, "adjuster.a", host.Factory.DemoPassword);

        var body = await BodyAsync(await GetAsync(client, token, Lodged));

        Assert.Contains("PickUpOverdue", body["flags"]!.AsArray().Select(n => (string?)n));
    }

    [Fact]
    public async Task The_claimant_id_is_the_aggregate_claimant_id()
    {
        using var client = host.Factory.CreateClient();
        var token = await IdentityWorkbenchFactory.TokenAsync(client, "adjuster.a", host.Factory.DemoPassword);

        using var response = await GetAsync(client, token, Approved);
        var body = await BodyAsync(response);

        await using var scope = host.Factory.Services.CreateAsyncScope();
        var loaded = await scope.ServiceProvider.GetRequiredService<IClaimStore>().LoadAsync(ClaimNumber.Normalize(Approved), Cancellation);
        Assert.Equal(loaded!.Claim.Claimant.Id, (Guid)body["claimant"]!["id"]!);
    }

    [Fact]
    public async Task A_manager_reads_the_same_claim_with_no_allowed_actions()
    {
        using var client = host.Factory.CreateClient();
        var token = await IdentityWorkbenchFactory.TokenAsync(client, "manager", host.Factory.DemoPassword);

        using var response = await GetAsync(client, token, Approved);
        var body = await BodyAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(body["allowedActions"]!.AsArray());
    }

    [Fact]
    public async Task No_token_gets_401()
    {
        using var client = host.Factory.CreateClient();

        using var response = await GetAsync(client, token: null, Approved);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task An_unknown_number_gets_404_CLAIM_NOT_FOUND_naming_the_normalized_number()
    {
        using var client = host.Factory.CreateClient();
        var token = await IdentityWorkbenchFactory.TokenAsync(client, "adjuster.a", host.Factory.DemoPassword);

        using var response = await GetAsync(client, token, "uk-mot-999999");
        var body = await BodyAsync(response);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("CLAIM_NOT_FOUND", (string?)body["code"]);
        Assert.Equal("No claim has the number UK-MOT-999999.", (string?)body["detail"]);
    }

    [Fact]
    public async Task A_closed_claim_shows_its_closure_and_its_payments_newest_first_with_the_payee_names()
    {
        using var client = host.Factory.CreateClient();
        var token = await IdentityWorkbenchFactory.TokenAsync(client, "adjuster.a", host.Factory.DemoPassword);

        using var response = await GetAsync(client, token, ClosedWithPayments);
        var body = await BodyAsync(response);

        Assert.Equal("Closed", (string?)body["status"]);
        Assert.Equal("Settled", (string?)body["outcome"]);
        Assert.Equal("Settled", (string?)body["closure"]!["outcome"]);
        Assert.NotNull(body["closure"]!["closedAt"]);
        Assert.Empty(body["releaseOnClose"]!.AsArray());
        Assert.Equal(2, (int)body["sectionCounts"]!["payments"]!);

        var payments = body["payments"]!.AsArray();
        Assert.Equal([2, 1], payments.Select(p => (int)p!["paymentNumber"]!));
        Assert.Equal("Thomas Ashdown-Pryce", (string?)payments[1]!["payeeName"]);
        Assert.Equal("Surveyor", (string?)payments[0]!["expenseLabel"]);
        await using var scope = host.Factory.Services.CreateAsyncScope();
        var vendorId = (Guid)payments[0]!["payeeId"]!;
        var vendorName = await scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>().Set<Vendor>()
            .Where(v => v.Id == vendorId).Select(v => v.Name).SingleAsync(Cancellation);
        Assert.Equal(vendorName, (string?)payments[0]!["payeeName"]);
        Assert.Null(payments[0]!["payeeMaskedLabel"]);
        Assert.Empty(payments[0]!["allowedActions"]!.AsArray());
    }

    [Fact]
    public async Task A_waiting_payment_has_a_stable_masked_label_and_a_close_would_release_positive_amounts()
    {
        var scenario = await PersistenceScenario.CreateAsync(host.Factory.Services);
        var number = await scenario.LodgeAsync(ClaimStage.PaymentRequested);
        using var client = host.Factory.CreateClient();
        var token = await IdentityWorkbenchFactory.TokenAsync(client, "adjuster.a", host.Factory.DemoPassword);

        var first = await BodyAsync(await GetAsync(client, token, number.Value));
        var second = await BodyAsync(await GetAsync(client, token, number.Value));

        var payment = first["payments"]!.AsArray().Single()!;
        var digits = PayeeMask.Digits((Guid)payment["payeeId"]!);
        Assert.Equal($"Account ****{digits:D4}, synthetic", (string?)payment["payeeMaskedLabel"]);
        Assert.Equal((string?)payment["payeeMaskedLabel"], (string?)second["payments"]![0]!["payeeMaskedLabel"]);
        Assert.Equal("Persistence Claimant", (string?)payment["payeeName"]);
        Assert.Equal("Requested", (string?)payment["status"]);

        var release = first["releaseOnClose"]!.AsArray().Single()!;
        Assert.Equal("Indemnity", (string?)release["costType"]);
        Assert.Equal("50000.00", (string?)release["amount"]!["amount"]);
        Assert.Equal("INR", (string?)release["amount"]!["currency"]);
        Assert.Equal("15000.00", (string?)first["financials"]!["indemnity"]!["waiting"]!["amount"]); // gross 20,000.00 less the 5,000.00 excess
        Assert.Equal(1, (int)first["sectionCounts"]!["payments"]!);
        Assert.Null(first["excessNotYetDeducted"]); // the whole excess came off this payment
    }

    [Fact]
    public async Task A_failed_indemnity_payment_on_a_claim_not_approved_shows_the_retry_unavailable_text()
    {
        var scenario = await PersistenceScenario.CreateAsync(host.Factory.Services);
        var number = await scenario.LodgeAsync(ClaimStage.PaymentRequested);
        await scenario.StepAsync(number, (c, _, x) => c.SimulateBankRejection(scenario.Adjuster, 1, x));
        await scenario.StepAsync(number, (c, _, x) => c.BackToAssessment(scenario.Adjuster, "Reassessing the repair cost after the bank rejection.", x));
        using var client = host.Factory.CreateClient();
        var token = await IdentityWorkbenchFactory.TokenAsync(client, "adjuster.a", host.Factory.DemoPassword);

        var body = await BodyAsync(await GetAsync(client, token, number.Value));

        var payment = body["payments"]!.AsArray().Single()!;
        Assert.Equal("Failed", (string?)payment["status"]);
        Assert.Equal(
            "Indemnity can be paid only on an approved claim. Approve the claim again to retry.",
            (string?)payment["retryUnavailableReason"]);
        Assert.Null(payment["payeeMaskedLabel"]);
    }

    /// <summary>
    /// The E11 statement count over HTTP (NFR-12h): the sign-in user lookup, the read-only snapshot, the aggregate load, the
    /// policy, the read model's two statements and the flag query add up to <see cref="StatementsWithoutPayments"/>; the load's
    /// split query adds <see cref="PaymentsExtraStatement"/> once a claim has payments, and nothing else varies.
    /// </summary>
    internal const int StatementsWithoutPayments = 9;

    internal const int PaymentsExtraStatement = 1;

    [Fact]
    public async Task The_statement_count_is_exact_and_does_not_depend_on_the_rows_or_the_payee_types_of_a_claim()
    {
        var scenario = await PersistenceScenario.CreateAsync(host.Factory.Services);
        var mixed = await MixedPayeesAsync(scenario);
        using var client = host.Factory.CreateClient();
        var token = await IdentityWorkbenchFactory.TokenAsync(client, "adjuster.a", host.Factory.DemoPassword);

        Assert.Equal(StatementsWithoutPayments, await CountAsync(Lodged));
        Assert.Equal(StatementsWithoutPayments, await CountAsync(Approved));
        Assert.Equal(StatementsWithoutPayments + PaymentsExtraStatement, await CountAsync(ClosedWithPayments));
        Assert.Equal(StatementsWithoutPayments + PaymentsExtraStatement, await CountAsync("UK-PRP-000144"));
        Assert.Equal(StatementsWithoutPayments + PaymentsExtraStatement, await CountAsync(mixed.Value));

        var body = await BodyAsync(await GetAsync(client, token, mixed.Value));
        Assert.Equal(
            ["Claimant", "Repairer", "Vendor"],
            body["payments"]!.AsArray().Select(p => (string?)p!["payeeType"]).Order().ToArray());

        async Task<int> CountAsync(string number)
        {
            host.Counter.Reset();
            using var response = await GetAsync(client, token, number);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return host.Counter.Commands.Count;
        }
    }

    [Fact]
    public async Task A_repairer_payee_whose_id_exists_only_as_a_vendor_is_a_data_fault_not_a_name()
    {
        var scenario = await PersistenceScenario.CreateAsync(host.Factory.Services);
        var number = await scenario.LodgeAsync(ClaimStage.Approved);
        var india = new MarketCode("IN");
        Guid vendorId;
        await using (var scope = host.Factory.Services.CreateAsyncScope())
        {
            vendorId = await scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>().Set<Vendor>()
                .Where(v => v.Market == india).Select(v => v.Id).FirstAsync(Cancellation);
        }

        // The Domain takes the payee facts as given; the id is a vendor's, typed as a repairer.
        await scenario.StepAsync(number, (c, t, x) => c.RequestPayment(
            scenario.Adjuster,
            new PaymentInstruction(CostType.Indemnity, PayeeType.Repairer, vendorId, null, "20000.00", null),
            new PayeeInfo(PayeeType.Repairer, vendorId, india, null),
            t,
            x));

        await using var read = host.Factory.Services.CreateAsyncScope();
        var store = read.ServiceProvider.GetRequiredService<IClaimStore>();
        var assembler = read.ServiceProvider.GetRequiredService<ClaimSummaryAssembler>();
        var loaded = (await store.LoadAsync(number, Cancellation))!;

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await assembler.AssembleAsync(loaded, scenario.Adjuster, DateTimeOffset.UtcNow, Cancellation));
    }

    /// <summary>An approved claim with an Indemnity payment to the claimant and to a repairer, and an Expense payment to a vendor.</summary>
    private async Task<ClaimNumber> MixedPayeesAsync(PersistenceScenario scenario)
    {
        var number = await scenario.LodgeAsync(ClaimStage.Approved);
        var india = new MarketCode("IN");
        Guid repairerId;
        Guid vendorId;
        await using (var scope = host.Factory.Services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>();
            repairerId = await context.Set<Repairer>().Where(r => r.Market == india).Select(r => r.Id).FirstAsync(Cancellation);
            vendorId = await context.Set<Vendor>().Where(v => v.Market == india).Select(v => v.Id).FirstAsync(Cancellation);
        }

        await scenario.StepAsync(number, (c, _, x) => c.SetReserve(scenario.Adjuster, CostType.Expense, "10000.00", "Surveyor fee estimate.", x));
        await scenario.StepAsync(number, (c, t, x) => scenario.RequestIndemnityPayment(c, t, x));
        await scenario.StepAsync(number, (c, t, x) => c.RequestPayment(
            scenario.Adjuster,
            new PaymentInstruction(CostType.Indemnity, PayeeType.Repairer, repairerId, null, "3000.00", null),
            new PayeeInfo(PayeeType.Repairer, repairerId, india, null),
            t,
            x));
        await scenario.StepAsync(number, (c, t, x) => c.RequestPayment(
            scenario.Adjuster,
            new PaymentInstruction(CostType.Expense, PayeeType.Vendor, vendorId, ExpenseLabel.Surveyor, "500.00", null),
            new PayeeInfo(PayeeType.Vendor, vendorId, india, "Surveyor"),
            t,
            x));
        return number;
    }

    [Fact]
    public async Task The_assembler_gives_a_command_response_the_claimant_id_and_runs_in_the_open_transaction_without_one_of_its_own()
    {
        var scenario = await PersistenceScenario.CreateAsync(host.Factory.Services);
        var number = await scenario.LodgeAsync(ClaimStage.Approved);

        await using var scope = host.Factory.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IClaimStore>();
        var assembler = scope.ServiceProvider.GetRequiredService<ClaimSummaryAssembler>();
        var context = scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>();
        var loaded = (await store.LoadAsync(number, Cancellation))!;

        await using var transaction = await context.Database.BeginTransactionAsync(Cancellation);
        var summary = await assembler.AssembleAsync(loaded, scenario.Adjuster, DateTimeOffset.UtcNow, Cancellation);

        Assert.Same(transaction, context.Database.CurrentTransaction);
        Assert.Equal(loaded.Claim.Claimant.Id, summary.Claimant.Id);
        Assert.Equal(ClaimStatus.Approved, summary.Status);
    }

    [Fact]
    public async Task The_read_snapshot_refuses_to_start_inside_an_open_transaction_and_rolls_back_on_an_exception()
    {
        await using var scope = host.Factory.Services.CreateAsyncScope();
        var snapshot = scope.ServiceProvider.GetRequiredService<IReadSnapshot>();
        var context = scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>();

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await snapshot.RunAsync<int>(_ => throw new InvalidOperationException("body"), Cancellation));
        Assert.Null(context.Database.CurrentTransaction);

        var inside = await snapshot.RunAsync(_ => Task.FromResult(context.Database.CurrentTransaction is not null), Cancellation);
        Assert.True(inside);
        Assert.Null(context.Database.CurrentTransaction);

        await using var open = await context.Database.BeginTransactionAsync(Cancellation);
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await snapshot.RunAsync(_ => Task.FromResult(1), Cancellation));
    }

    [Fact]
    public async Task The_read_model_finds_a_claim_id_by_number()
    {
        await using var scope = host.Factory.Services.CreateAsyncScope();
        var model = scope.ServiceProvider.GetRequiredService<IClaimReadModel>();
        var store = scope.ServiceProvider.GetRequiredService<IClaimStore>();

        var id = await model.FindClaimIdAsync(ClaimNumber.Normalize(Approved), Cancellation);
        var missing = await model.FindClaimIdAsync(ClaimNumber.Normalize("UK-MOT-999999"), Cancellation);

        Assert.Equal((await store.LoadAsync(ClaimNumber.Normalize(Approved), Cancellation))!.Claim.Id, id);
        Assert.Null(missing);
    }

    [Fact]
    public void Each_wire_record_has_the_members_of_its_read_record_in_the_same_order()
    {
        (Type Read, Type Wire)[] pairs =
        [
            (typeof(ClaimSummary), typeof(ClaimSummaryDto)),
            (typeof(ClosureRecord), typeof(ClosureDto)),
            (typeof(LossRecord), typeof(LossDto)),
            (typeof(PolicyRecord), typeof(PolicyDto)),
            (typeof(ClaimantRecord), typeof(ClaimantDto)),
            (typeof(RiskObjectRecord), typeof(RiskObjectDto)),
            (typeof(FinancialsRecord), typeof(FinancialsDto)),
            (typeof(CostTypeFiguresRecord), typeof(CostTypeFiguresDto)),
            (typeof(MoneyRelease), typeof(MoneyReleaseDto)),
            (typeof(SectionCounts), typeof(SectionCountsDto)),
            (typeof(LastChange), typeof(LastChangeDto)),
            (typeof(UserRef), typeof(UserRefDto)),
        ];

        foreach (var (read, wire) in pairs)
        {
            Assert.Equal(Members(read), Members(wire));
        }

        // PaymentSummaryRecord carries the digits and the reason code in place of the two texts (LD-28).
        var payment = Members(typeof(PaymentSummaryRecord)).Select(n => n switch
        {
            "PayeeMaskDigits" => "PayeeMaskedLabel",
            "RetryUnavailableReasonCode" => "RetryUnavailableReason",
            _ => n,
        });
        Assert.Equal(payment, Members(typeof(PaymentSummaryDto)));
    }

    private static string[] Members(Type record) =>
        [.. record.GetConstructors().Single(c => c.GetParameters().Length > 1 || record == typeof(UserRef))
            .GetParameters().Select(p => p.Name!)
            .Select(n => n.Length == 0 ? n : char.ToUpperInvariant(n[0]) + n[1..])];

    private static async Task<HttpResponseMessage> GetAsync(HttpClient client, string? token, string number)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/api/claims/" + number, UriKind.Relative));
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await client.SendAsync(request, Cancellation);
    }

    private static async Task<JsonNode> BodyAsync(HttpResponseMessage response) =>
        JsonNode.Parse(await response.Content.ReadAsStringAsync(Cancellation))!;
}
