using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Identity;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Seeding;

namespace ProtectYou.Api.IntegrationTests.Identity;

/// <summary>
/// Task T3.05, E01 sign-in (design.md Security "Authentication", "T3.05 blocker ruling" 1, 5, 7 a and d; FR-01, FR-04,
/// DOM-66; S54-02). Happy path, case-insensitive name (M-1), 400 for a malformed body, identical 401
/// <c>SIGN_IN_FAILED</c> with <c>WWW-Authenticate: Bearer</c> for an unknown user and a wrong password, the 7000/7001
/// log content, and a stale token of a revoked user that does not stop a valid sign-in. The demo password comes from
/// the test host's configuration and is never printed.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class SignInTests(TestDatabase database) : IAsyncLifetime
{
    private readonly IdentityWorkbenchFactory factory = new(database);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>This class reads demo data and commits changes, so it reseeds before every test.</summary>
    public async ValueTask InitializeAsync() => await factory.ReseedAsync();

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public async Task A_seeded_adjuster_signs_in_and_gets_a_token_the_user_and_the_configured_expiry()
    {
        using var client = factory.CreateClient();
        var now = factory.Time.GetUtcNow();
        var issuedAt = now.AddTicks(-(now.UtcTicks % TimeSpan.TicksPerSecond));

        using var response = await IdentityWorkbenchFactory.SignInAsync(client, "adjuster.a", factory.DemoPassword);
        var body = await TestSupport.BodyAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["accessToken", "expiresAt", "user"], body.Select(p => p.Key).ToArray());
        Assert.False(string.IsNullOrWhiteSpace((string?)body["accessToken"]));
        Assert.Equal(issuedAt + TimeSpan.FromHours(8), DateTimeOffset.Parse((string)body["expiresAt"]!, System.Globalization.CultureInfo.InvariantCulture));
        var user = body["user"]!.AsObject();
        Assert.Equal(["id", "username", "displayName", "role"], user.Select(p => p.Key).ToArray());
        Assert.Equal(SeedScenarioCatalogue.AdjusterA.Id, (Guid)user["id"]!);
        Assert.Equal("adjuster.a", (string?)user["username"]);
        Assert.Equal("Adjuster A", (string?)user["displayName"]);
        Assert.Equal("Adjuster", (string?)user["role"]);
    }

    [Fact]
    public async Task The_manager_signs_in_with_the_Manager_role()
    {
        using var client = factory.CreateClient();

        using var response = await IdentityWorkbenchFactory.SignInAsync(client, "manager", factory.DemoPassword);
        var user = (await TestSupport.BodyAsync(response))["user"]!.AsObject();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(SeedScenarioCatalogue.Manager.Id, (Guid)user["id"]!);
        Assert.Equal("Manager", (string?)user["role"]);
    }

    [Fact]
    public async Task The_user_name_is_case_insensitive_and_the_stored_name_comes_back()
    {
        using var client = factory.CreateClient();

        using var lower = await IdentityWorkbenchFactory.SignInAsync(client, "adjuster.a", factory.DemoPassword);
        using var mixed = await IdentityWorkbenchFactory.SignInAsync(client, "Adjuster.A", factory.DemoPassword);
        var lowerUser = (await TestSupport.BodyAsync(lower))["user"]!.AsObject();
        var mixedUser = (await TestSupport.BodyAsync(mixed))["user"]!.AsObject();

        Assert.Equal(HttpStatusCode.OK, mixed.StatusCode);
        Assert.Equal((Guid)lowerUser["id"]!, (Guid)mixedUser["id"]!);
        Assert.Equal("adjuster.a", (string?)mixedUser["username"]);

        // Same sub: the mixed-case token reads E02 as adjuster.a.
        var token = (string)(await TestSupport.BodyAsync(mixed))["accessToken"]!;
        using var me = await IdentityWorkbenchFactory.MeAsync(client, token);
        Assert.Equal(SeedScenarioCatalogue.AdjusterA.Id, (Guid)(await TestSupport.BodyAsync(me))["id"]!);
    }

    [Fact]
    public async Task An_unknown_user_and_a_wrong_password_get_the_same_401_SIGN_IN_FAILED_with_the_Bearer_challenge()
    {
        using var client = factory.CreateClient();

        using var unknown = await IdentityWorkbenchFactory.SignInAsync(client, "nobody." + Guid.NewGuid().ToString("N"), factory.DemoPassword);
        using var wrong = await IdentityWorkbenchFactory.SignInAsync(client, "adjuster.a", factory.DemoPassword + "x");
        var unknownBody = await TestSupport.BodyAsync(unknown);
        var wrongBody = await TestSupport.BodyAsync(wrong);

        foreach (var (response, body) in new[] { (unknown, unknownBody), (wrong, wrongBody) })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
            Assert.Equal("Bearer", Assert.Single(response.Headers.GetValues("WWW-Authenticate")));
            Assert.Equal("https://protectyou.local/problems/sign-in-failed", (string?)body["type"]);
            Assert.Equal("Sign-in failed", (string?)body["title"]);
            Assert.Equal(401, (int?)body["status"]);
            Assert.Equal("Sign-in failed. Check your details and try again.", (string?)body["detail"]);
            Assert.Equal("SIGN_IN_FAILED", (string?)body["code"]);
        }

        // Identical bodies apart from the per-request trace id.
        unknownBody.Remove("traceId");
        wrongBody.Remove("traceId");
        Assert.Equal(unknownBody.ToJsonString(), wrongBody.ToJsonString());
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"username\":\"adjuster.a\"}")]
    [InlineData("{\"password\":\"x\"}")]
    public async Task A_body_with_a_missing_field_gets_400_VALIDATION_FAILED_for_that_field(string json)
    {
        using var client = factory.CreateClient();

        using var response = await PostRawAsync(client, json);
        var body = await TestSupport.BodyAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("VALIDATION_FAILED", (string?)body["code"]);
        var errors = body["errors"]!.AsObject();
        Assert.Equal(!json.Contains("username", StringComparison.Ordinal), errors.ContainsKey("username"));
        Assert.Equal(!json.Contains("password", StringComparison.Ordinal), errors.ContainsKey("password"));
        Assert.Equal("A value is required.", (string?)errors.First().Value![0]);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{\"username\":42,\"password\":\"x\"}")]
    public async Task A_body_that_does_not_bind_gets_400_VALIDATION_FAILED_without_echo(string json)
    {
        using var client = factory.CreateClient();

        using var response = await PostRawAsync(client, json);
        var raw = await response.Content.ReadAsStringAsync(Cancellation);
        var body = JsonNode.Parse(raw)!.AsObject();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("VALIDATION_FAILED", (string?)body["code"]);
        Assert.True(body["errors"]!.AsObject().ContainsKey("body"));
        // The random hex traceId can contain "42" by chance, so check for the echo without it.
        body.Remove("traceId");
        Assert.DoesNotContain("42", body.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_success_logs_7000_with_the_stored_user_id_and_name_only()
    {
        using var client = factory.CreateClient();

        using var response = await IdentityWorkbenchFactory.SignInAsync(client, "ADJUSTER.A", factory.DemoPassword);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var entry = Assert.Single(factory.Logs.Entries, e => e.EventId.Id == 7000);
        Assert.Equal(Microsoft.Extensions.Logging.LogLevel.Information, entry.Level);
        Assert.Equal(SeedScenarioCatalogue.AdjusterA.Id, entry.State.Single(kv => kv.Key == "UserId").Value);
        Assert.Equal("adjuster.a", entry.State.Single(kv => kv.Key == "UserName").Value);
        Assert.DoesNotContain("ADJUSTER.A", entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(factory.Logs.Entries, e => e.EventId.Id == 7001);
        AssertNoSecret();
    }

    [Fact]
    public async Task A_failure_logs_7001_with_the_outcome_only_and_no_submitted_value()
    {
        using var client = factory.CreateClient();
        var submitted = "probe." + Guid.NewGuid().ToString("N");

        using var unknown = await IdentityWorkbenchFactory.SignInAsync(client, submitted, factory.DemoPassword);
        using var wrong = await IdentityWorkbenchFactory.SignInAsync(client, "adjuster.a", submitted);

        var failures = factory.Logs.Entries.Where(e => e.EventId.Id == 7001).ToList();
        Assert.Equal(2, failures.Count);
        Assert.All(failures, entry =>
        {
            Assert.Equal(Microsoft.Extensions.Logging.LogLevel.Information, entry.Level);
            var value = Assert.Single(entry.State, kv => kv.Key != "{OriginalFormat}");
            Assert.Equal(("Outcome", (object?)"SIGN_IN_FAILED"), (value.Key, value.Value));
        });
        Assert.DoesNotContain(factory.Logs.Entries, e => e.EventId.Id == 7000);
        Assert.DoesNotContain(factory.Logs.Entries, e => e.Message.Contains(submitted, StringComparison.Ordinal));
        Assert.DoesNotContain(factory.Logs.Entries, e => e.Message.Contains("adjuster.a", StringComparison.Ordinal));
        AssertNoSecret();
    }

    [Fact]
    public async Task A_400_logs_no_sign_in_event()
    {
        using var client = factory.CreateClient();

        using var response = await PostRawAsync(client, "{}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.DoesNotContain(factory.Logs.Entries, e => e.EventId.Id is 7000 or 7001);
    }

    [Fact]
    public async Task A_stale_token_of_a_revoked_user_does_not_stop_a_valid_sign_in()
    {
        using var client = factory.CreateClient();
        var (revoked, password) = await factory.CreateUserAsync();
        var stale = await IdentityWorkbenchFactory.TokenAsync(client, revoked.Username, password);
        await factory.DeleteUserAsync(revoked.Id);

        using var response = await IdentityWorkbenchFactory.SignInAsync(client, "adjuster.b", factory.DemoPassword, bearer: stale);
        var user = (await TestSupport.BodyAsync(response))["user"]!.AsObject();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(SeedScenarioCatalogue.AdjusterB.Id, (Guid)user["id"]!);
    }

    [Fact]
    public async Task The_issued_token_carries_sub_name_and_role_claims()
    {
        var issuer = factory.Services.GetRequiredService<ITokenIssuer>();
        var protector = factory.Services
            .GetRequiredService<Microsoft.Extensions.Options.IOptionsMonitor<Microsoft.AspNetCore.Authentication.BearerToken.BearerTokenOptions>>()
            .Get(Microsoft.AspNetCore.Authentication.BearerToken.BearerTokenDefaults.AuthenticationScheme).BearerTokenProtector;
        var (user, _) = await factory.CreateUserAsync(Role.Manager);

        var token = issuer.Issue(user);
        var ticket = protector.Unprotect(token.AccessToken)!;

        Assert.Equal(user.Id.ToString("D"), ticket.Principal.FindFirst("sub")!.Value);
        Assert.Equal(user.DisplayName, ticket.Principal.FindFirst("name")!.Value);
        Assert.Equal("Manager", ticket.Principal.FindFirst("role")!.Value);
        Assert.Equal(user.DisplayName, ticket.Principal.Identity!.Name);
        Assert.True(ticket.Principal.IsInRole("Manager"));
        Assert.Equal(token.ExpiresAt, ticket.Properties.ExpiresUtc);
        Assert.Equal(ProtectYou.Api.Common.RequestLogMiddleware.SubjectClaim, "sub");
        Assert.Equal(ProtectYou.Api.Common.CurrentActorFromPrincipal.RoleClaim, "role");
    }

    private void AssertNoSecret()
    {
        var password = factory.DemoPassword;
        Assert.DoesNotContain(factory.Logs.Entries, e => e.Message.Contains(password, StringComparison.Ordinal));
        Assert.DoesNotContain(factory.Logs.Entries, e => e.Message.Contains("Bearer ", StringComparison.Ordinal));
    }

    private static async Task<HttpResponseMessage> PostRawAsync(HttpClient client, string json)
    {
        using var content = new StringContent(json, Encoding.UTF8);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return await client.PostAsync(new Uri(IdentityWorkbenchFactory.SignInPath, UriKind.Relative), content, Cancellation);
    }
}
