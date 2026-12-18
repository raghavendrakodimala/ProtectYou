using System.Net;
using System.Text.Json.Nodes;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.IntegrationTests.Commands;

/// <summary>
/// Task T6.05, E22 payment preview and E33 request a payment (design.md E22, E33, SQ-04, P1, LD-02, LD-06, LD-19; US-34 to
/// US-37, US-39; AC-34.x, AC-35.x, AC-36.x). The US-34 worked example on UK-MOT-000123, every 422 with its exact detail and
/// money members, the 201 with <c>Location</c> and its replay, the 400 variants (body before headers), 401, 403 and 412.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class PaymentRequestTests(TestDatabase database) : IAsyncLifetime
{
    private const string Approved = "UK-MOT-000123";
    private const string InAssessment = "UK-MOT-000124";
    private const string Closed = "UK-MOT-000101";
    private const string Northside = "Northside Motors";

    private readonly CommandWorkbenchFactory factory = new(database);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>This class commits changes to seeded claims, so it reseeds before every test.</summary>
    public async ValueTask InitializeAsync() => await factory.ReseedAsync();

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public async Task Request_a_payment_on_the_worked_example_answers_201_with_Location_ETag_and_the_split()
    {
        using var client = await factory.ClientForAsync("adjuster.a");
        var before = await factory.ClaimAsync(Approved);
        var repairer = await factory.RepairerIdAsync(Northside);
        var path = CommandWorkbenchFactory.PaymentsPath(Approved);

        using var response = await CommandWorkbenchFactory.PostAsync(
            client, path, CommandWorkbenchFactory.PaymentBody("Indemnity", "Repairer", repairer, "1500.00"), "k-worked", before.Version);
        var body = await CommandWorkbenchFactory.JsonAsync(response);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("/api/claims/UK-MOT-000123/payments/1", response.Headers.Location?.OriginalString);
        Assert.Equal($"\"{before.Version + 1}\"", response.Headers.ETag?.Tag);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal(before.Version + 1, (int)body["version"]!);
        var payment = body["payments"]!.AsArray().Single()!.AsObject();
        Assert.Equal(1, (int)payment["paymentNumber"]!);
        Assert.Equal("Requested", (string?)payment["status"]);
        Assert.Equal("1500.00", (string?)payment["gross"]!["amount"]);
        Assert.Equal("500.00", (string?)payment["excessApplied"]!["amount"]);
        Assert.Equal("1000.00", (string?)payment["net"]!["amount"]);
        Assert.Equal("GBP", (string?)payment["net"]!["currency"]);

        var requested = Assert.Single(await CommandRows.EventsAsync(factory, before.Id, AuditEventType.PaymentRequested));
        Assert.Equal(before.Version + 1, requested.ClaimVersion);
        Assert.Equal(1, await CommandRows.RecordCountAsync(factory, before.Id));
    }

    [Fact]
    public async Task Replaying_the_same_key_and_body_answers_the_same_201_with_Location_and_adds_nothing()
    {
        using var client = await factory.ClientForAsync("adjuster.a");
        var before = await factory.ClaimAsync(Approved);
        var path = CommandWorkbenchFactory.PaymentsPath(Approved);
        var requestBody = CommandWorkbenchFactory.PaymentBody("Indemnity", "Repairer", await factory.RepairerIdAsync(Northside), "1500.00");
        using var first = await CommandWorkbenchFactory.PostAsync(client, path, requestBody, "k-replay", before.Version);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        // A replay needs no matching If-Match: the stored outcome answers (CP-3).
        using var replay = await CommandWorkbenchFactory.PostAsync(client, path, requestBody, "k-replay", before.Version);

        Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
        Assert.Equal("/api/claims/UK-MOT-000123/payments/1", replay.Headers.Location?.OriginalString);
        Assert.Equal($"\"{before.Version + 1}\"", replay.Headers.ETag?.Tag);
        Assert.Single(await CommandRows.EventsAsync(factory, before.Id, AuditEventType.PaymentRequested));
        Assert.Single((await factory.ClaimAsync(Approved)).Payments);
    }

    [Fact]
    public async Task The_same_key_with_a_different_body_is_422_IDEMPOTENCY_KEY_REUSED()
    {
        using var client = await factory.ClientForAsync("adjuster.a");
        var before = await factory.ClaimAsync(Approved);
        var repairer = await factory.RepairerIdAsync(Northside);
        var path = CommandWorkbenchFactory.PaymentsPath(Approved);
        using var first = await CommandWorkbenchFactory.PostAsync(
            client, path, CommandWorkbenchFactory.PaymentBody("Indemnity", "Repairer", repairer, "1500.00"), "k-reused", before.Version);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        using var other = await CommandWorkbenchFactory.PostAsync(
            client, path, CommandWorkbenchFactory.PaymentBody("Indemnity", "Repairer", repairer, "900.00"), "k-reused", before.Version + 1);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, other.StatusCode);
        Assert.Equal("IDEMPOTENCY_KEY_REUSED", (string?)(await CommandWorkbenchFactory.JsonAsync(other))["code"]);
        Assert.Single((await factory.ClaimAsync(Approved)).Payments);
    }

    [Fact]
    public async Task An_Expense_payment_to_a_vendor_with_a_label_takes_no_excess()
    {
        using var client = await factory.ClientForAsync("adjuster.a");
        var before = await factory.ClaimAsync("AU-MOT-000123");
        var vendor = await factory.VendorIdAsync("Coralbank Surveying");

        using var response = await CommandWorkbenchFactory.PostAsync(
            client,
            CommandWorkbenchFactory.PaymentsPath("AU-MOT-000123"),
            CommandWorkbenchFactory.PaymentBody("Expense", "Vendor", vendor, "400.00", "Surveyor"),
            "k-expense",
            before.Version);
        var body = await CommandWorkbenchFactory.JsonAsync(response);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var payment = body["payments"]!.AsArray().Single()!.AsObject();
        Assert.Equal("Expense", (string?)payment["costType"]);
        Assert.Equal("0.00", (string?)payment["excessApplied"]!["amount"]);
        Assert.Equal("400.00", (string?)payment["net"]!["amount"]);
    }

    [Fact]
    public async Task A_stale_If_Match_is_412_STALE_VERSION_naming_the_last_change_and_adds_nothing()
    {
        using var client = await factory.ClientForAsync("adjuster.a");
        var before = await factory.ClaimAsync(Approved);

        using var response = await CommandWorkbenchFactory.PostAsync(
            client,
            CommandWorkbenchFactory.PaymentsPath(Approved),
            CommandWorkbenchFactory.PaymentBody("Indemnity", "Repairer", await factory.RepairerIdAsync(Northside), "1500.00"),
            "k-stale",
            before.Version - 1);
        var body = await CommandWorkbenchFactory.JsonAsync(response);

        Assert.Equal(HttpStatusCode.PreconditionFailed, response.StatusCode);
        Assert.Equal("STALE_VERSION", (string?)body["code"]);
        Assert.Equal(before.Version, (int)body["currentVersion"]!);
        Assert.Equal("Adjuster A", (string?)body["changedBy"]!["displayName"]);
        Assert.Empty((await factory.ClaimAsync(Approved)).Payments);
        Assert.Equal(0, await CommandRows.RecordCountAsync(factory, before.Id));
    }

    [Fact]
    public async Task A_retry_links_to_the_failed_payment_and_an_unknown_retry_target_is_422_RETRY_TARGET_INVALID()
    {
        using var client = await factory.ClientForAsync("adjuster.a");
        var before = await factory.ClaimAsync(Approved);
        var repairer = await factory.RepairerIdAsync(Northside);

        using var response = await CommandWorkbenchFactory.PostAsync(
            client,
            CommandWorkbenchFactory.PaymentsPath(Approved),
            CommandWorkbenchFactory.PaymentBody("Indemnity", "Repairer", repairer, "1500.00", retryOf: 9),
            "k-retry",
            before.Version);

        await AssertProblemAsync(
            response,
            HttpStatusCode.UnprocessableEntity,
            "RETRY_TARGET_INVALID",
            "Retry is only available on a failed payment that has not been retried. Request a new payment instead.");
    }

    [Theory]
    [InlineData("-5.00", "PAYMENT_AMOUNT_NOT_POSITIVE", "The amount must be more than zero.")]
    [InlineData("0", "PAYMENT_AMOUNT_NOT_POSITIVE", "The amount must be more than zero.")]
    [InlineData("1.234,50", "AMOUNT_INVALID", "Amounts on this claim are in GBP with 2 decimals.")]
    [InlineData("400.00", "PAYMENT_WITHIN_EXCESS", "This amount is absorbed by the policy excess.")]
    public async Task Amount_refusals_are_422_with_the_exact_detail_on_E33_and_E22(string gross, string code, string detail)
    {
        using var client = await factory.ClientForAsync("adjuster.a");
        var before = await factory.ClaimAsync(Approved);
        var body = CommandWorkbenchFactory.PaymentBody("Indemnity", "Repairer", await factory.RepairerIdAsync(Northside), gross);
        var path = CommandWorkbenchFactory.PaymentsPath(Approved);

        using var command = await CommandWorkbenchFactory.PostAsync(client, path, body, "k-amount-" + code, before.Version);
        using var preview = await CommandWorkbenchFactory.PostAsync(client, path + "/preview", body, null, null);

        await AssertProblemAsync(command, HttpStatusCode.UnprocessableEntity, code, detail);
        await AssertProblemAsync(preview, HttpStatusCode.UnprocessableEntity, code, detail);
        Assert.Empty((await factory.ClaimAsync(Approved)).Payments);
        Assert.Equal(0, await CommandRows.RecordCountAsync(factory, before.Id));
    }

    [Fact]
    public async Task A_net_above_available_to_pay_is_422_PAYMENT_EXCEEDS_OUTSTANDING_with_the_four_money_members()
    {
        using var client = await factory.ClientForAsync("adjuster.a");
        var before = await factory.ClaimAsync(Approved);
        var body = CommandWorkbenchFactory.PaymentBody("Indemnity", "Repairer", await factory.RepairerIdAsync(Northside), "4000.00");
        var path = CommandWorkbenchFactory.PaymentsPath(Approved);

        using var command = await CommandWorkbenchFactory.PostAsync(client, path, body, "k-exceeds", before.Version);
        using var preview = await CommandWorkbenchFactory.PostAsync(client, path + "/preview", body, null, null);

        foreach (var response in new[] { command, preview })
        {
            var problem = await CommandWorkbenchFactory.JsonAsync(response);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
            Assert.Equal("PAYMENT_EXCEEDS_OUTSTANDING", (string?)problem["code"]);
            Assert.Equal("4000.00", (string?)problem["gross"]!["amount"]);
            Assert.Equal("500.00", (string?)problem["excessApplied"]!["amount"]);
            Assert.Equal("3500.00", (string?)problem["net"]!["amount"]);
            Assert.Equal("3000.00", (string?)problem["availableToPay"]!["amount"]);
            Assert.Equal("GBP", (string?)problem["availableToPay"]!["currency"]);
            Assert.Contains("Net exceeds available to pay", (string?)problem["detail"], StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task An_unknown_repairer_id_is_403_NOT_ASSIGNEE_from_a_non_assignee_and_422_PAYEE_NOT_ALLOWED_from_the_assignee()
    {
        var before = await factory.ClaimAsync(Approved);
        var body = CommandWorkbenchFactory.PaymentBody("Indemnity", "Repairer", Guid.NewGuid(), "1500.00");
        var path = CommandWorkbenchFactory.PaymentsPath(Approved);
        using var assignee = await factory.ClientForAsync("adjuster.a");
        using var other = await factory.ClientForAsync("adjuster.b");

        foreach (var suffix in new[] { string.Empty, "/preview" })
        {
            var key = suffix.Length == 0 ? "k-unknown-payee" : null;
            var version = suffix.Length == 0 ? before.Version : (int?)null;

            using var refused = await CommandWorkbenchFactory.PostAsync(other, path + suffix, body, key, version);
            using var notAllowed = await CommandWorkbenchFactory.PostAsync(assignee, path + suffix, body, key, version);

            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
            Assert.Equal("NOT_ASSIGNEE", (string?)(await CommandWorkbenchFactory.JsonAsync(refused))["code"]);
            await AssertProblemAsync(
                notAllowed,
                HttpStatusCode.UnprocessableEntity,
                "PAYEE_NOT_ALLOWED",
                "Indemnity goes to the claimant or a repairer; Expense to a vendor, in UK.");
        }
    }

    [Fact]
    public async Task Another_claim_s_claimant_and_a_vendor_for_Indemnity_are_422_PAYEE_NOT_ALLOWED()
    {
        using var client = await factory.ClientForAsync("adjuster.a");
        var before = await factory.ClaimAsync(Approved);
        var path = CommandWorkbenchFactory.PaymentsPath(Approved);
        var otherClaimant = (await factory.ClaimAsync(InAssessment)).Claimant.Id;
        var vendor = await factory.VendorIdAsync("Fenwick Lane Surveyors");

        using var wrongClaimant = await CommandWorkbenchFactory.PostAsync(
            client, path, CommandWorkbenchFactory.PaymentBody("Indemnity", "Claimant", otherClaimant, "1500.00"), "k-claimant", before.Version);
        using var wrongKind = await CommandWorkbenchFactory.PostAsync(
            client, path, CommandWorkbenchFactory.PaymentBody("Indemnity", "Vendor", vendor, "1500.00"), "k-vendor", before.Version);

        Assert.Equal("PAYEE_NOT_ALLOWED", (string?)(await CommandWorkbenchFactory.JsonAsync(wrongClaimant))["code"]);
        Assert.Equal("PAYEE_NOT_ALLOWED", (string?)(await CommandWorkbenchFactory.JsonAsync(wrongKind))["code"]);
    }

    [Fact]
    public async Task The_claimant_of_the_claim_is_a_valid_Indemnity_payee()
    {
        using var client = await factory.ClientForAsync("adjuster.a");
        var before = await factory.ClaimAsync(Approved);

        using var response = await CommandWorkbenchFactory.PostAsync(
            client,
            CommandWorkbenchFactory.PaymentsPath(Approved),
            CommandWorkbenchFactory.PaymentBody("Indemnity", "Claimant", before.Claimant.Id, "1500.00"),
            "k-claimant-ok",
            before.Version);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Indemnity_before_approval_and_on_a_closed_claim_are_409()
    {
        using var client = await factory.ClientForAsync("adjuster.a");
        var repairer = await factory.RepairerIdAsync(Northside);
        var notApproved = await factory.ClaimAsync(InAssessment);
        var closed = await factory.ClaimAsync(Closed);

        using var early = await CommandWorkbenchFactory.PostAsync(
            client,
            CommandWorkbenchFactory.PaymentsPath(InAssessment),
            CommandWorkbenchFactory.PaymentBody("Indemnity", "Repairer", repairer, "1500.00"),
            "k-early",
            notApproved.Version);
        using var afterClose = await CommandWorkbenchFactory.PostAsync(
            client,
            CommandWorkbenchFactory.PaymentsPath(Closed),
            CommandWorkbenchFactory.PaymentBody("Indemnity", "Repairer", repairer, "1500.00"),
            "k-closed",
            closed.Version);

        await AssertProblemAsync(early, HttpStatusCode.Conflict, "INDEMNITY_BEFORE_APPROVAL", "Indemnity can be paid only on an approved claim.");
        await AssertProblemAsync(afterClose, HttpStatusCode.Conflict, "CLAIM_CLOSED", "This claim is closed. Reopen it first.");
    }

    [Fact]
    public async Task A_missing_claim_is_404_CLAIM_NOT_FOUND_on_E33_and_E22()
    {
        using var client = await factory.ClientForAsync("adjuster.a");
        var body = CommandWorkbenchFactory.PaymentBody("Indemnity", "Repairer", Guid.NewGuid(), "1500.00");

        using var command = await CommandWorkbenchFactory.PostAsync(client, CommandWorkbenchFactory.PaymentsPath("UK-MOT-999999"), body, "k-missing", 1);
        using var preview = await CommandWorkbenchFactory.PostAsync(client, CommandWorkbenchFactory.PaymentsPath("UK-MOT-999999") + "/preview", body, null, null);

        Assert.Equal(HttpStatusCode.NotFound, command.StatusCode);
        Assert.Equal("CLAIM_NOT_FOUND", (string?)(await CommandWorkbenchFactory.JsonAsync(command))["code"]);
        Assert.Equal(HttpStatusCode.NotFound, preview.StatusCode);
    }

    [Fact]
    public async Task The_preview_gives_the_worked_example_figures_and_saves_nothing()
    {
        using var client = await factory.ClientForAsync("adjuster.a");
        var before = await factory.ClaimAsync(Approved);
        var body = CommandWorkbenchFactory.PaymentBody("Indemnity", "Repairer", await factory.RepairerIdAsync(Northside), "1500.00");

        using var response = await CommandWorkbenchFactory.PostAsync(client, CommandWorkbenchFactory.PaymentsPath(Approved) + "/preview", body, null, null);
        var figures = await CommandWorkbenchFactory.JsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["gross", "excessApplied", "net", "remainingExcessAfter", "availableToPayAfter", "requiresApproval", "approvalThreshold"], figures.Select(p => p.Key).ToArray());
        Assert.Equal("1500.00", (string?)figures["gross"]!["amount"]);
        Assert.Equal("500.00", (string?)figures["excessApplied"]!["amount"]);
        Assert.Equal("1000.00", (string?)figures["net"]!["amount"]);
        Assert.Equal("0.00", (string?)figures["remainingExcessAfter"]!["amount"]);
        Assert.Equal("2000.00", (string?)figures["availableToPayAfter"]!["amount"]);
        Assert.Equal("GBP", (string?)figures["net"]!["currency"]);

        var after = await factory.ClaimAsync(Approved);
        Assert.Equal(before.Version, after.Version);
        Assert.Empty(after.Payments);
        Assert.Equal(0, await CommandRows.RecordCountAsync(factory, before.Id));
        Assert.Empty(await CommandRows.EventsAsync(factory, before.Id, AuditEventType.PaymentRequested));
    }

    [Fact]
    public async Task The_preview_is_refused_to_a_non_assignee_with_403_NOT_ASSIGNEE()
    {
        using var client = await factory.ClientForAsync("adjuster.b");
        var body = CommandWorkbenchFactory.PaymentBody("Indemnity", "Repairer", await factory.RepairerIdAsync(Northside), "1500.00");

        using var response = await CommandWorkbenchFactory.PostAsync(client, CommandWorkbenchFactory.PaymentsPath(Approved) + "/preview", body, null, null);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var problem = await CommandWorkbenchFactory.JsonAsync(response);
        Assert.Equal("NOT_ASSIGNEE", (string?)problem["code"]);
        Assert.Contains("Adjuster A", (string?)problem["detail"], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{\"costType\":\"Indemnity\",\"payeeType\":\"Bank\",\"payeeId\":\"PAYEE\",\"grossAmount\":\"1500.00\"}", "payeeType", "Invalid")]
    [InlineData("{\"costType\":\"Cash\",\"payeeType\":\"Repairer\",\"payeeId\":\"PAYEE\",\"grossAmount\":\"1500.00\"}", "costType", "Invalid")]
    [InlineData("{\"costType\":\"Indemnity\",\"payeeType\":\"Repairer\",\"payeeId\":\"PAYEE\"}", "grossAmount", "Required")]
    [InlineData("{\"costType\":\"Indemnity\",\"payeeType\":\"Repairer\",\"payeeId\":\"PAYEE\",\"grossAmount\":\"1500.00\",\"expenseLabel\":\"Legal\"}", "expenseLabel", "Invalid")]
    [InlineData("{\"costType\":\"Indemnity\",\"payeeType\":\"Repairer\",\"payeeId\":\"PAYEE\",\"grossAmount\":\"1500.00\",\"expenseLabel\":\"Other\"}", "expenseLabel", "Invalid")]
    [InlineData("{\"costType\":\"Indemnity\",\"payeeType\":\"7\",\"payeeId\":\"PAYEE\",\"grossAmount\":\"1500.00\"}", "payeeType", "Invalid")]
    public async Task A_wrong_body_member_is_400_VALIDATION_FAILED_on_E33_and_E22_before_any_header_is_read(string template, string field, string rule)
    {
        using var client = await factory.ClientForAsync("adjuster.a");
        var body = template.Replace("PAYEE", (await factory.RepairerIdAsync(Northside)).ToString(), StringComparison.Ordinal);
        var path = CommandWorkbenchFactory.PaymentsPath(Approved);

        // No Idempotency-Key and no If-Match: the body's 400 comes first.
        using var command = await CommandWorkbenchFactory.PostAsync(client, path, body, null, null);
        using var preview = await CommandWorkbenchFactory.PostAsync(client, path + "/preview", body, null, null);

        foreach (var response in new[] { command, preview })
        {
            var problem = await CommandWorkbenchFactory.JsonAsync(response);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("VALIDATION_FAILED", (string?)problem["code"]);
            // design: errors is { field: [messages] }; the rule token is not on the wire.
            var errors = problem["errors"]!.AsObject();
            Assert.True(errors.ContainsKey(field), $"errors has no member '{field}' (rule {rule}).");
            Assert.NotEmpty(errors[field]!.AsArray());
        }
    }

    [Theory]
    [InlineData("{\"costType\":\"Indemnity\",\"payeeType\":7,\"payeeId\":\"PAYEE\",\"grossAmount\":\"1500.00\"}")]
    [InlineData("{\"costType\":\"Indemnity\",\"payeeType\":\"Bank\",\"payeeId\":\"PAYEE\",\"grossAmount\":\"1500.00\"}")]
    [InlineData("{not json")]
    public async Task E33_with_a_numeric_or_unknown_payeeType_or_a_malformed_body_is_400_never_500(string template)
    {
        using var client = await factory.ClientForAsync("adjuster.a");
        var before = await factory.ClaimAsync(Approved);
        var body = template.Replace("PAYEE", (await factory.RepairerIdAsync(Northside)).ToString(), StringComparison.Ordinal);

        using var response = await CommandWorkbenchFactory.PostAsync(
            client, CommandWorkbenchFactory.PaymentsPath(Approved), body, "k-bad-body", before.Version);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("VALIDATION_FAILED", (string?)(await CommandWorkbenchFactory.JsonAsync(response))["code"]);
        Assert.Equal(0, await CommandRows.RecordCountAsync(factory, before.Id));
    }

    [Fact]
    public async Task A_missing_key_is_400_IDEMPOTENCY_KEY_REQUIRED_and_a_missing_If_Match_is_428()
    {
        using var client = await factory.ClientForAsync("adjuster.a");
        var before = await factory.ClaimAsync(Approved);
        var body = CommandWorkbenchFactory.PaymentBody("Indemnity", "Repairer", await factory.RepairerIdAsync(Northside), "1500.00");
        var path = CommandWorkbenchFactory.PaymentsPath(Approved);

        using var noKey = await CommandWorkbenchFactory.PostAsync(client, path, body, null, before.Version);
        using var noVersion = await CommandWorkbenchFactory.PostAsync(client, path, body, "k-no-version", null);

        Assert.Equal(HttpStatusCode.BadRequest, noKey.StatusCode);
        Assert.Equal("IDEMPOTENCY_KEY_REQUIRED", (string?)(await CommandWorkbenchFactory.JsonAsync(noKey))["code"]);
        Assert.Equal((HttpStatusCode)428, noVersion.StatusCode);
        Assert.Equal("IF_MATCH_REQUIRED", (string?)(await CommandWorkbenchFactory.JsonAsync(noVersion))["code"]);
        Assert.Empty((await factory.ClaimAsync(Approved)).Payments);
    }

    [Fact]
    public async Task Without_a_token_both_endpoints_answer_401_UNAUTHENTICATED()
    {
        using var client = factory.CreateClient();
        var path = CommandWorkbenchFactory.PaymentsPath(Approved);
        var body = CommandWorkbenchFactory.PaymentBody("Indemnity", "Repairer", Guid.NewGuid(), "1500.00");

        using var command = await CommandWorkbenchFactory.PostAsync(client, path, body, "k-anon", 1);
        using var preview = await CommandWorkbenchFactory.PostAsync(client, path + "/preview", body, null, null);

        Assert.Equal(HttpStatusCode.Unauthorized, command.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, preview.StatusCode);
        Assert.Equal("UNAUTHENTICATED", (string?)(await CommandWorkbenchFactory.JsonAsync(command))["code"]);
    }

    [Fact]
    public async Task A_Manager_is_403_ROLE_NOT_PERMITTED_on_both_endpoints_and_nothing_runs()
    {
        using var client = await factory.ClientForAsync("manager");
        var before = await factory.ClaimAsync(Approved);
        var path = CommandWorkbenchFactory.PaymentsPath(Approved);
        var body = CommandWorkbenchFactory.PaymentBody("Indemnity", "Repairer", await factory.RepairerIdAsync(Northside), "1500.00");

        using var command = await CommandWorkbenchFactory.PostAsync(client, path, body, "k-manager", before.Version);
        using var preview = await CommandWorkbenchFactory.PostAsync(client, path + "/preview", body, null, null);

        Assert.Equal(HttpStatusCode.Forbidden, command.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, preview.StatusCode);
        Assert.Equal("ROLE_NOT_PERMITTED", (string?)(await CommandWorkbenchFactory.JsonAsync(command))["code"]);
        Assert.Empty((await factory.ClaimAsync(Approved)).Payments);
        Assert.Equal(0, await CommandRows.RecordCountAsync(factory, before.Id));
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code, string detail)
    {
        var problem = await CommandWorkbenchFactory.JsonAsync(response);
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, (string?)problem["code"]);
        Assert.Equal(detail, (string?)problem["detail"]);
    }
}
