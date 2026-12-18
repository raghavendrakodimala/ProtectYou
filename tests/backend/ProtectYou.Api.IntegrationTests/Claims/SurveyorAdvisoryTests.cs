using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Claims;

/// <summary>
/// Task TS4.01: the S4 India motor surveyor advisory through E11 (design.md LLD-2.8 S4 row, DOM-102, FR-144, AC-69.1…69.6).
/// On the seeded claims: IN-MOT-000201 (Indemnity reserve INR 46,000.00 + excess INR 5,000.00 is above INR 50,000.00) is
/// advised; IN-MOT-000202 (45,000.00 + 5,000.00 is exactly the threshold), IN-PRP-000301 (property) and UK-MOT-000123
/// (other market) are not. The advisory is never one of <c>flags</c>.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class SurveyorAdvisoryTests(TestDatabase database) : IAsyncLifetime
{
    private readonly WorkbenchFactory factory = new(database);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await factory.ReseedAsync();

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public async Task An_India_motor_claim_above_the_threshold_is_advised_and_never_flagged()
    {
        var api = await SignInAsync();

        var advised = await api.GetAsync("/api/claims/IN-MOT-000201", Cancellation);

        Assert.Equal(HttpStatusCode.OK, advised.Status);
        Assert.True(advised.Body.GetProperty("surveyorAdvisory").GetBoolean());
        Assert.DoesNotContain(Flags(advised.Body), f => f.Contains("Surveyor", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("IN-MOT-000202")] // exactly at the threshold
    [InlineData("IN-PRP-000301")] // property line
    [InlineData("UK-MOT-000123")] // other market
    public async Task Other_claims_are_not_advised(string number)
    {
        var api = await SignInAsync();

        var response = await api.GetAsync($"/api/claims/{number}", Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.Status);
        Assert.False(response.Body.GetProperty("surveyorAdvisory").GetBoolean());
    }

    [Fact]
    public async Task The_advisory_is_not_counted_as_a_flag()
    {
        var api = await SignInAsync();

        var summary = await api.GetAsync("/api/caseload/open/summary", Cancellation);
        Assert.Equal(HttpStatusCode.OK, summary.Status);
        Assert.DoesNotContain(
            summary.Body.GetProperty("countsByFlag").EnumerateObject().Select(p => p.Name),
            n => n.Contains("Surveyor", StringComparison.OrdinalIgnoreCase));
    }

    private async Task<WorkbenchApiSession> SignInAsync()
    {
        var password = factory.Services.GetRequiredService<IConfiguration>()["Demo:Password"]!;
        return await WorkbenchApiSession.SignInAsync(factory.CreateClient(), "adjuster.a", password, Cancellation);
    }

    private static string[] Flags(JsonElement summary) =>
        [.. summary.GetProperty("flags").EnumerateArray().Select(f => f.GetString()!)];
}
