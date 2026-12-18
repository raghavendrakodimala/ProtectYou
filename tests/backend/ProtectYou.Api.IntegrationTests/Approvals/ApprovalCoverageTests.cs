using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.IntegrationTests.Caseload;
using ProtectYou.Api.IntegrationTests.Identity;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Common;
using ProtectYou.Application.Identity;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Identity;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Seeding;

namespace ProtectYou.Api.IntegrationTests.Approvals;

/// <summary>
/// Stretch 2 acceptance criteria QA found untested: AC-66.5 (the shipped threshold of every currency, bound from the real
/// <c>appsettings.json</c>, so the tests fail if the shipped numbers drift) and AC-66.8 (the reject reason limits 10 and
/// 1000 characters, over E44). Each test name cites its AC.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class ApprovalCoverageTests(TestDatabase database) : IAsyncLifetime
{
    private const string FirstClaim = "UK-MOT-000193";
    private const string SecondClaim = "UK-MOT-000194";
    private const int FirstPayment = 1;
    private const int SecondPayment = 2;

    private readonly IdentityWorkbenchFactory factory = new(database);

    public async ValueTask InitializeAsync() => await factory.ReseedAsync();

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    /// <summary>The market, the shipped threshold and the minor-unit size of each currency of AC-66.5 and AC-66.1 to AC-66.4.</summary>
    public static TheoryData<string, string, decimal> ShippedThresholds
    {
        get
        {
            var data = new TheoryData<string, string, decimal>();
            foreach (var (market, currency, amount) in Shipped)
            {
                data.Add(market, currency, amount);
            }

            return data;
        }
    }

    private static (string Market, string Currency, decimal Amount)[] Shipped { get; } =
    [
        ("UK", "GBP", 5000.00m),
        ("IE", "EUR", 6000.00m),
        ("IN", "INR", 500000.00m),
        ("AU", "AUD", 10000.00m),
        ("US", "USD", 7500.00m),
    ];

    [Theory]
    [MemberData(nameof(ShippedThresholds))]
    public async Task AC_66_5_a_net_exactly_at_the_shipped_threshold_waits_for_the_manager(string market, string currency, decimal threshold)
    {
        var payment = await RequestWithNetAsync(market, threshold);

        Assert.True(payment.RequiresApproval, $"{currency} {threshold:0.00} should need approval");
        Assert.Equal(ApprovalTrigger.PaymentAmount, payment.ApprovalTrigger);
        Assert.Equal(new Money(threshold, new Currency(currency)), payment.Net);
        Assert.True(payment.IsAwaitingApproval());
    }

    [Theory]
    [MemberData(nameof(ShippedThresholds))]
    public async Task AC_66_5_a_net_one_minor_unit_below_the_shipped_threshold_needs_no_approval(string market, string currency, decimal threshold)
    {
        var payment = await RequestWithNetAsync(market, threshold - 0.01m);

        Assert.False(payment.RequiresApproval, $"{currency} {threshold - 0.01m:0.00} should need no approval");
        Assert.Null(payment.ApprovalTrigger);
        Assert.False(payment.IsAwaitingApproval());
    }

    [Fact]
    public void AC_66_5_the_shipped_configuration_holds_exactly_the_five_thresholds()
    {
        var thresholds = factory.Services.GetRequiredService<IBusinessDefaults>().Current.ApprovalThresholds;

        Assert.Equal(Shipped.Length, thresholds.Count);
        foreach (var (_, code, amount) in Shipped)
        {
            var currency = new Currency(code);
            Assert.Equal(new Money(amount, currency), thresholds[currency]);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("123456789")]
    public async Task AC_66_8_a_reject_reason_of_no_or_nine_characters_is_refused(string reason)
    {
        var version = await VersionAsync(FirstClaim);

        using var response = await RejectAsync(FirstClaim, FirstPayment, version, reason);

        var problem = await ProblemAsync(response, HttpStatusCode.UnprocessableEntity);
        Assert.Equal("REJECT_REASON_REQUIRED", (string?)problem["code"]);
        Assert.Equal(PaymentStatus.Requested, await StatusAsync(FirstClaim, FirstPayment));
    }

    [Fact]
    public async Task AC_66_8_a_reject_reason_of_1001_characters_is_refused()
    {
        var version = await VersionAsync(FirstClaim);

        using var response = await RejectAsync(FirstClaim, FirstPayment, version, new string('r', 1001));

        var problem = await ProblemAsync(response, HttpStatusCode.UnprocessableEntity);
        Assert.Equal("REJECT_REASON_REQUIRED", (string?)problem["code"]);
        Assert.Equal(PaymentStatus.Requested, await StatusAsync(FirstClaim, FirstPayment));
    }

    [Fact]
    public async Task AC_66_8_a_reject_reason_of_exactly_10_characters_is_accepted()
    {
        var version = await VersionAsync(FirstClaim);

        using var response = await RejectAsync(FirstClaim, FirstPayment, version, new string('r', 10));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(PaymentStatus.Rejected, await StatusAsync(FirstClaim, FirstPayment));
    }

    [Fact]
    public async Task AC_66_8_a_reject_reason_of_exactly_1000_characters_is_accepted()
    {
        var version = await VersionAsync(SecondClaim);

        using var response = await RejectAsync(SecondClaim, SecondPayment, version, new string('r', 1000));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(PaymentStatus.Rejected, await StatusAsync(SecondClaim, SecondPayment));
    }

    /// <summary>
    /// Lodges a claim of the market on the real business defaults, sets a reserve above the request and requests one Indemnity
    /// payment of the given net (the policy excess of 500.00 is added to the gross), then reads payment 1 back from the store.
    /// </summary>
    private async Task<Payment> RequestWithNetAsync(string market, decimal net)
    {
        var (user, _) = await factory.CreateUserAsync();
        var actor = CaseloadScenario.ActorOf(user);
        var scenario = new CaseloadScenario(factory.Services, factory.Time);
        var number = await scenario.LodgeAsync(market, "Approval Coverage", 1);
        await scenario.PickUpAsync(number, actor);
        await scenario.SetReserveAsync(number, actor, CostType.Indemnity, (net * 2).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
        var gross = (net + 500.00m).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        await scenario.RequestIndemnityPaymentAsync(number, actor, gross);

        await using var scope = factory.Services.CreateAsyncScope();
        var loaded = await scope.ServiceProvider.GetRequiredService<IClaimStore>().LoadAsync(number, TestContext.Current.CancellationToken);
        return Assert.Single(loaded!.Claim.Payments);
    }

    private async Task<ProtectYou.Domain.Claims.Claim> LoadAsync(string claimNumber)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var loaded = await scope.ServiceProvider.GetRequiredService<IClaimStore>()
            .LoadAsync(ClaimNumber.Normalize(claimNumber), TestContext.Current.CancellationToken);
        return loaded!.Claim;
    }

    private async Task<int> VersionAsync(string claimNumber) => (await LoadAsync(claimNumber)).Version;

    private async Task<PaymentStatus> StatusAsync(string claimNumber, int paymentNumber) =>
        (await LoadAsync(claimNumber)).Payments.Single(p => p.Number == paymentNumber).Status;

    private async Task<HttpResponseMessage> RejectAsync(string claimNumber, int paymentNumber, int version, string reason)
    {
        var token = factory.Services.GetRequiredService<ITokenIssuer>()
            .Issue(User.Create(SeedScenarioCatalogue.Manager.Id, SeedScenarioCatalogue.Manager.Username, SeedScenarioCatalogue.Manager.Username, SeedScenarioCatalogue.Manager.Role, _ => "not-a-hash")).AccessToken;
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"/api/approvals/{claimNumber}/{paymentNumber}/reject", UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add("Idempotency-Key", TestSupport.NewKey());
        request.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
        request.Content = new StringContent(new JsonObject { ["reason"] = reason }.ToJsonString(), Encoding.UTF8, "application/json");
        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static async Task<JsonObject> ProblemAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        Assert.Equal(expected, response.StatusCode);
        return await TestSupport.BodyAsync(response);
    }
}
