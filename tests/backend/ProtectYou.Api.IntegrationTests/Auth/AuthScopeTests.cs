using System.Net;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Auth;

/// <summary>
/// AUTH-SCOPE (Task T8.03; design.md "Required authorization tests", SEC-09; 9 cases): a record of one claim is never
/// reachable through another claim. Claim A is UK-MOT-000123 (assigned to adjuster A, Approved); claim B is UK-MOT-000101
/// (closed, with letters). Adjuster A acts throughout. A fresh seed per test.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class AuthScopeTests(TestDatabase database) : IAsyncLifetime
{
    private const string ClaimA = "UK-MOT-000123";
    private const string ClaimB = "UK-MOT-000101";
    private readonly AuthSession session = new(database);

    public static TheoryData<string> PaymentRoutes { get; } = ["E34", "E35", "E36"];

    public static TheoryData<string> PaymentAndPreviewRoutes { get; } = ["E22", "E33"];

    public static TheoryData<string> MessageRoutes { get; } = ["E38", "E39"];

    public ValueTask InitializeAsync() => session.InitializeAsync();

    public ValueTask DisposeAsync() => session.DisposeAsync();

    [Fact]
    public async Task Case_1_a_document_id_of_claim_B_via_claim_A_gets_404_DOCUMENT_NOT_FOUND()
    {
        var a = await session.SignInAsync(AuthSession.AdjusterA);
        using var upload = await session.UploadDocumentAsync(a, ClaimB);
        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        var documentId = Guid.Parse((string)(await AuthSession.ReadAsync(upload))["item"]!["id"]!);

        using var response = await session.GetAsync($"/api/claims/{ClaimA}/documents/{documentId}/content", a);

        await AuthSession.AssertProblemAsync(response, HttpStatusCode.NotFound, "DOCUMENT_NOT_FOUND");
    }

    [Fact]
    public async Task Case_2_a_letter_id_of_claim_B_via_claim_A_gets_404_LETTER_NOT_FOUND()
    {
        var a = await session.SignInAsync(AuthSession.AdjusterA);
        using var letters = await session.GetAsync($"/api/claims/{ClaimB}/letters", a);
        letters.EnsureSuccessStatusCode();
        var letterId = Guid.Parse((string)(await AuthSession.ReadAsync(letters)).AsArray()[0]!["id"]!);

        using var response = await session.GetAsync($"/api/claims/{ClaimA}/letters/{letterId}", a);

        await AuthSession.AssertProblemAsync(response, HttpStatusCode.NotFound, "LETTER_NOT_FOUND");
    }

    [Theory]
    [MemberData(nameof(PaymentRoutes))]
    public async Task Case_3_a_payment_number_absent_on_claim_A_gets_404_PAYMENT_NOT_FOUND(string id)
    {
        var a = await session.SignInAsync(AuthSession.AdjusterA);
        var row = EndpointTable.ById(id);

        using var response = await session.SendAsync(
            HttpMethod.Post,
            EndpointTable.PathOf(row, ClaimA, paymentNumber: 99),
            a.Token,
            id == "E36" ? System.Net.Http.Json.JsonContent.Create(new { reason = "Auth test: a reason of sufficient length." }, options: System.Text.Json.JsonSerializerOptions.Web) : null,
            await session.ETagAsync(a, ClaimA));

        await AuthSession.AssertProblemAsync(response, HttpStatusCode.NotFound, "PAYMENT_NOT_FOUND");
    }

    [Theory]
    [MemberData(nameof(PaymentAndPreviewRoutes))]
    public async Task Case_4_the_claimant_of_another_claim_as_payee_gets_422_PAYEE_NOT_ALLOWED(string id)
    {
        var a = await session.SignInAsync(AuthSession.AdjusterA);
        using var other = await session.GetAsync("/api/claims/UK-PRP-000144", a);
        other.EnsureSuccessStatusCode();
        var claimantId = Guid.Parse((string)(await AuthSession.ReadAsync(other))["claimant"]!["id"]!);

        using var response = await PostPaymentAsync(id, a, "Indemnity", "Claimant", claimantId);

        await AuthSession.AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "PAYEE_NOT_ALLOWED");
    }

    [Theory]
    [MemberData(nameof(PaymentAndPreviewRoutes))]
    public async Task Case_5_a_repairer_of_another_market_as_payee_gets_422_PAYEE_NOT_ALLOWED(string id)
    {
        var a = await session.SignInAsync(AuthSession.AdjusterA);
        var repairer = await session.RepairerIdAsync(a, "AU");

        using var response = await PostPaymentAsync(id, a, "Indemnity", "Repairer", repairer);

        await AuthSession.AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "PAYEE_NOT_ALLOWED");
    }

    [Theory]
    [MemberData(nameof(PaymentAndPreviewRoutes))]
    public async Task Case_6_a_vendor_of_another_market_as_payee_gets_422_PAYEE_NOT_ALLOWED(string id)
    {
        var a = await session.SignInAsync(AuthSession.AdjusterA);
        var vendor = await session.VendorIdAsync(a, "AU");

        using var response = await PostPaymentAsync(id, a, "Expense", "Vendor", vendor);

        await AuthSession.AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "PAYEE_NOT_ALLOWED");
    }

    [Theory]
    [MemberData(nameof(MessageRoutes))]
    public async Task Case_7_a_repairer_of_another_market_as_recipient_gets_422_RECIPIENT_NOT_ALLOWED(string id)
    {
        var a = await session.SignInAsync(AuthSession.AdjusterA);
        var repairer = await session.RepairerIdAsync(a, "AU");

        using var response = await session.PostMessageAsync(a, ClaimA, id == "E38" ? "outbound" : "inbound", repairer);

        await AuthSession.AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "RECIPIENT_NOT_ALLOWED");
    }

    [Fact]
    public async Task Case_8_an_original_claim_on_another_policy_gets_422_DUPLICATE_ORIGINAL_INVALID()
    {
        const string claim = "UK-MOT-000124";
        var a = await session.SignInAsync(AuthSession.AdjusterA);

        using var response = await session.PostJsonAsync(
            $"/api/claims/{claim}/close",
            a,
            new { outcome = "Duplicate", originalClaimNumber = "UK-PRP-000144", text = "Auth test: duplicate of another policy's claim." },
            await session.ETagAsync(a, claim));

        await AuthSession.AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "DUPLICATE_ORIGINAL_INVALID");
    }

    [Fact]
    public async Task Case_9_another_actors_idempotency_key_is_a_new_key()
    {
        var a = await session.SignInAsync(AuthSession.AdjusterA);
        var b = await session.SignInAsync(AuthSession.AdjusterB);
        var key = Guid.NewGuid().ToString();
        var path = $"/api/claims/{ClaimA}/notes";

        using var first = await session.PostJsonAsync(path, a, new { text = "A note from A under a shared key." }, idempotencyKey: key);
        using var second = await session.PostJsonAsync(path, b, new { text = "A note from B under the same key." }, idempotencyKey: key);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        var firstId = (string?)(await AuthSession.ReadAsync(first))["item"]!["id"];
        var secondItem = (await AuthSession.ReadAsync(second))["item"]!;
        Assert.NotEqual(firstId, (string?)secondItem["id"]);
        Assert.Equal("A note from B under the same key.", (string?)secondItem["text"]);

        using var notes = await session.GetAsync(path, a);
        notes.EnsureSuccessStatusCode();
        var texts = (await AuthSession.ReadAsync(notes)).AsArray().Select(n => (string?)n!["text"]).ToList();
        Assert.Contains("A note from A under a shared key.", texts);
        Assert.Contains("A note from B under the same key.", texts);
    }

    private async Task<HttpResponseMessage> PostPaymentAsync(string id, SignedIn user, string costType, string payeeType, Guid payeeId)
    {
        var path = EndpointTable.PathOf(EndpointTable.ById(id), ClaimA);
        var body = new
        {
            costType,
            payeeType,
            payeeId,
            expenseLabel = costType == "Expense" ? "Other" : null,
            grossAmount = "1000.00",
            retryOfPaymentNumber = (int?)null,
        };
        return await session.PostJsonAsync(path, user, body, id == "E33" ? await session.ETagAsync(user, ClaimA) : null);
    }
}
