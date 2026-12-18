using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Identity;
using ProtectYou.Domain.Identity;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Persistence;
using ProtectYou.Infrastructure.Seeding;

namespace ProtectYou.Api.IntegrationTests.Identity;

/// <summary>
/// Task T3.05, E02 current user and every 401 variant (design.md Security "Authentication", "T3.05 blocker ruling" 2, 3,
/// 5, 7 a, b, e; AUTH-401; SEC-10; CP-1). 200 with the token's user; 401 <c>UNAUTHENTICATED</c> with a ProblemDetails body
/// and exactly one <c>WWW-Authenticate: Bearer</c> for no token, an expired token (<c>FakeTimeProvider</c>), a tampered
/// token, a malformed token, an unknown <c>sub</c> (variant 4), a role that differs from the directory (variant 5), a user
/// deleted or changed in role after sign-in, and the race where the user goes after the SEC-10 check.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class MeTests(TestDatabase database) : IAsyncLifetime
{
    private readonly IdentityWorkbenchFactory factory = new(database);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>This class reads demo data and commits changes, so it reseeds before every test.</summary>
    public async ValueTask InitializeAsync() => await factory.ReseedAsync();

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public async Task The_token_s_user_is_returned_and_the_request_line_logs_its_id()
    {
        using var client = factory.CreateClient();
        var token = await IdentityWorkbenchFactory.TokenAsync(client, "adjuster.a", factory.DemoPassword);

        using var response = await IdentityWorkbenchFactory.MeAsync(client, token);
        var body = await TestSupport.BodyAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["id", "username", "displayName", "role"], body.Select(p => p.Key).ToArray());
        Assert.Equal(SeedScenarioCatalogue.AdjusterA.Id, (Guid)body["id"]!);
        Assert.Equal("adjuster.a", (string?)body["username"]);
        Assert.Equal("Adjuster A", (string?)body["displayName"]);
        Assert.Equal("Adjuster", (string?)body["role"]);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());

        var line = Assert.Single(factory.Logs.Entries, e => e.EventId.Id == 1000
            && (string?)e.State.Single(kv => kv.Key == "RouteTemplate").Value == IdentityWorkbenchFactory.MePath);
        Assert.Equal(SeedScenarioCatalogue.AdjusterA.Id.ToString("D"), line.State.Single(kv => kv.Key == "UserId").Value);
        Assert.Equal(200, line.State.Single(kv => kv.Key == "Status").Value);
    }

    [Fact]
    public async Task No_token_gets_401_UNAUTHENTICATED_with_exactly_one_Bearer_challenge()
    {
        using var client = factory.CreateClient();

        using var response = await IdentityWorkbenchFactory.MeAsync(client, bearer: null);

        await AssertUnauthenticatedAsync(response);
        var line = Assert.Single(factory.Logs.Entries, e => e.EventId.Id == 1000);
        Assert.Equal("(anonymous)", line.State.Single(kv => kv.Key == "UserId").Value);
    }

    [Fact]
    public async Task A_token_is_accepted_until_its_lifetime_ends_and_refused_from_then_on()
    {
        using var client = factory.CreateClient();
        var (user, password) = await factory.CreateUserAsync();
        var token = await IdentityWorkbenchFactory.TokenAsync(client, user.Username, password);

        factory.Time.Advance(TimeSpan.FromHours(8) - TimeSpan.FromSeconds(1));
        using (var stillValid = await IdentityWorkbenchFactory.MeAsync(client, token))
        {
            Assert.Equal(HttpStatusCode.OK, stillValid.StatusCode);
        }

        factory.Time.Advance(TimeSpan.FromSeconds(1));
        using var expired = await IdentityWorkbenchFactory.MeAsync(client, token);
        await AssertUnauthenticatedAsync(expired);
    }

    [Fact]
    public async Task A_tampered_token_is_refused()
    {
        using var client = factory.CreateClient();
        var token = await IdentityWorkbenchFactory.TokenAsync(client, "adjuster.a", factory.DemoPassword);
        var middle = token.Length / 2;
        var tampered = token[..middle] + (token[middle] == 'A' ? 'B' : 'A') + token[(middle + 1)..];

        using var response = await IdentityWorkbenchFactory.MeAsync(client, tampered);

        await AssertUnauthenticatedAsync(response);
    }

    [Fact]
    public async Task A_malformed_token_is_refused()
    {
        using var client = factory.CreateClient();

        using var response = await IdentityWorkbenchFactory.MeAsync(client, "not-a-token");

        await AssertUnauthenticatedAsync(response);
    }

    [Fact]
    public async Task Variant_4_a_valid_token_whose_sub_is_not_in_the_directory_gets_401_never_403()
    {
        using var client = factory.CreateClient();
        var stranger = User.Create(Guid.NewGuid(), "stranger", "Stranger", Role.Adjuster, _ => "not-a-hash");
        var token = factory.Services.GetRequiredService<ITokenIssuer>().Issue(stranger);

        using var response = await IdentityWorkbenchFactory.MeAsync(client, token.AccessToken);

        await AssertUnauthenticatedAsync(response);
    }

    [Fact]
    public async Task Variant_5_a_valid_token_whose_role_differs_from_the_directory_gets_401()
    {
        using var client = factory.CreateClient();
        var seeded = SeedScenarioCatalogue.AdjusterA;
        var promoted = User.Create(seeded.Id, seeded.Username, seeded.DisplayName, Role.Manager, _ => "not-a-hash");
        var token = factory.Services.GetRequiredService<ITokenIssuer>().Issue(promoted);

        using var response = await IdentityWorkbenchFactory.MeAsync(client, token.AccessToken);

        await AssertUnauthenticatedAsync(response);
    }

    [Fact]
    public async Task A_token_whose_user_was_deleted_after_sign_in_is_refused()
    {
        using var client = factory.CreateClient();
        var (user, password) = await factory.CreateUserAsync();
        var token = await IdentityWorkbenchFactory.TokenAsync(client, user.Username, password);
        await factory.DeleteUserAsync(user.Id);

        using var response = await IdentityWorkbenchFactory.MeAsync(client, token);

        await AssertUnauthenticatedAsync(response);
    }

    [Fact]
    public async Task A_token_whose_user_changed_role_after_sign_in_is_refused()
    {
        using var client = factory.CreateClient();
        var (user, password) = await factory.CreateUserAsync(Role.Adjuster);
        var token = await IdentityWorkbenchFactory.TokenAsync(client, user.Username, password);
        await factory.SetRoleAsync(user.Id, Role.Manager);

        using var response = await IdentityWorkbenchFactory.MeAsync(client, token);

        await AssertUnauthenticatedAsync(response);
    }

    [Fact]
    public async Task The_race_where_the_user_goes_after_the_check_gets_401_with_the_challenge_and_a_body()
    {
        await using var racing = new IdentityWorkbenchFactory(database, services =>
        {
            services.AddScoped<ProtectYou.Infrastructure.Identity.EfUserDirectory>();
            services.AddScoped<IUserDirectory>(sp => new GoneAfterCheckDirectory(
                sp.GetRequiredService<ProtectYou.Infrastructure.Identity.EfUserDirectory>()));
        });
        using var client = racing.CreateClient();
        var token = await IdentityWorkbenchFactory.TokenAsync(client, "adjuster.b", racing.DemoPassword);

        using var response = await IdentityWorkbenchFactory.MeAsync(client, token);

        await AssertUnauthenticatedAsync(response);
    }

    [Fact]
    public async Task FindActorAsync_returns_the_actor_of_a_known_id_and_null_for_an_unknown_one_without_throwing()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var directory = scope.ServiceProvider.GetRequiredService<IUserDirectory>();

        var known = await directory.FindActorAsync(SeedScenarioCatalogue.Manager.Id, Cancellation);
        var unknown = await directory.FindActorAsync(Guid.NewGuid(), Cancellation);

        Assert.NotNull(known);
        Assert.Equal(SeedScenarioCatalogue.Manager.Id, known.UserId);
        Assert.Equal("Manager", known.DisplayName);
        Assert.Equal(Role.Manager, known.Role);
        Assert.Null(unknown);
        Assert.Empty(scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>().ChangeTracker.Entries());
    }

    [Fact]
    public async Task The_directory_lookups_are_untracked_and_the_name_lookup_is_case_insensitive()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var directory = scope.ServiceProvider.GetRequiredService<IUserDirectory>();

        var byName = await directory.FindByUsernameAsync("ADJUSTER.B", Cancellation);
        var current = await directory.FindUserAsync(SeedScenarioCatalogue.AdjusterB.Id, Cancellation);
        var none = await directory.FindByUsernameAsync("nobody." + Guid.NewGuid().ToString("N"), Cancellation);

        Assert.Equal(SeedScenarioCatalogue.AdjusterB.Id, byName!.Id);
        Assert.Equal(new CurrentUser(SeedScenarioCatalogue.AdjusterB.Id, "adjuster.b", "Adjuster B", Role.Adjuster), current);
        Assert.Null(none);
        Assert.Empty(scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>().ChangeTracker.Entries());
    }

    [Fact]
    public void The_bearer_expiration_and_clock_come_from_configuration_and_DI()
    {
        var options = factory.Services.GetRequiredService<IOptionsMonitor<BearerTokenOptions>>().Get(BearerTokenDefaults.AuthenticationScheme);
        var configured = factory.Services.GetRequiredService<IConfiguration>()["Auth:TokenLifetime"];

        Assert.Equal("08:00:00", configured);
        Assert.Equal(TimeSpan.Parse(configured!, System.Globalization.CultureInfo.InvariantCulture), options.BearerTokenExpiration);
        Assert.Same(factory.Time, options.TimeProvider);
    }

    private static async Task AssertUnauthenticatedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", Assert.Single(response.Headers.GetValues("WWW-Authenticate")));
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await TestSupport.BodyAsync(response);
        Assert.Equal(["type", "title", "status", "detail", "code", "traceId"], body.Select(p => p.Key).ToArray());
        Assert.Equal("https://protectyou.local/problems/unauthenticated", (string?)body["type"]);
        Assert.Equal("Not signed in", (string?)body["title"]);
        Assert.Equal(401, (int?)body["status"]);
        Assert.Equal("Your session has ended. Sign in again.", (string?)body["detail"]);
        Assert.Equal("UNAUTHENTICATED", (string?)body["code"]);
        Assert.Matches("^[0-9a-f]{32}$", (string?)body["traceId"]);
    }

    /// <summary>Passes the SEC-10 check through, then reports the user as gone (ruling 7 e).</summary>
    private sealed class GoneAfterCheckDirectory(IUserDirectory inner) : IUserDirectory
    {
        public Task<User?> FindByUsernameAsync(string username, CancellationToken ct) => inner.FindByUsernameAsync(username, ct);

        public Task<CurrentUser?> FindUserAsync(Guid userId, CancellationToken ct) => Task.FromResult<CurrentUser?>(null);

        public Task<Actor?> FindActorAsync(Guid userId, CancellationToken ct) => inner.FindActorAsync(userId, ct);
    }
}
