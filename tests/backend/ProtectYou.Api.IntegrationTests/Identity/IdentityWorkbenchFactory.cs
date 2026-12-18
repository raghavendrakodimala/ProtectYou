using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Domain.Identity;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Persistence;

namespace ProtectYou.Api.IntegrationTests.Identity;

/// <summary>
/// The <see cref="TestDatabase"/> host of the T3.05 Identity tests: captures every log entry in <see cref="Logs"/>,
/// replaces the DI <see cref="TimeProvider"/> with <see cref="Time"/> (so token expiry is controlled, SEC-10), and lets
/// a test replace services. Helpers sign in through E01 and create users with generated, seed-free user names and a
/// generated test password (never the demo password), so class order cannot matter.
/// </summary>
/// <param name="database">The collection's database.</param>
/// <param name="services">Extra test service registrations, applied last.</param>
internal sealed class IdentityWorkbenchFactory(TestDatabase database, Action<IServiceCollection>? services = null) : WorkbenchFactory(database)
{
    /// <summary>The E01 route.</summary>
    public const string SignInPath = "/api/auth/sign-in";

    /// <summary>The E02 route.</summary>
    public const string MePath = "/api/me";

    /// <summary>The captured log entries of the host.</summary>
    public CapturingLoggerProvider Logs { get; } = new();

    /// <summary>The host's clock, starting at the real current instant.</summary>
    public FakeTimeProvider Time { get; } = new(DateTimeOffset.UtcNow);

    /// <summary>The test host's demo password (configuration only; never printed).</summary>
    public string DemoPassword =>
        Services.GetRequiredService<IConfiguration>()["Demo:Password"]
        ?? throw new InvalidOperationException("Demo:Password is not set for the test host.");

    /// <summary>Signs in through E01.</summary>
    /// <param name="client">The client.</param>
    /// <param name="username">The user name.</param>
    /// <param name="password">The password.</param>
    /// <param name="bearer">An optional bearer token sent with the request.</param>
    /// <returns>The response.</returns>
    public static async Task<HttpResponseMessage> SignInAsync(HttpClient client, string username, string password, string? bearer = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(SignInPath, UriKind.Relative))
        {
            Content = JsonContent.Create(new { username, password }),
        };
        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    /// <summary>Signs in through E01 and returns the access token (the sign-in must succeed).</summary>
    /// <param name="client">The client.</param>
    /// <param name="username">The user name.</param>
    /// <param name="password">The password.</param>
    /// <returns>The access token.</returns>
    public static async Task<string> TokenAsync(HttpClient client, string username, string password)
    {
        using var response = await SignInAsync(client, username, password);
        response.EnsureSuccessStatusCode();
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!.AsObject();
        return (string)body["accessToken"]!;
    }

    /// <summary>Calls E02 with an optional bearer token.</summary>
    /// <param name="client">The client.</param>
    /// <param name="bearer">The token, or null for none.</param>
    /// <returns>The response.</returns>
    public static async Task<HttpResponseMessage> MeAsync(HttpClient client, string? bearer)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(MePath, UriKind.Relative));
        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    /// <summary>Creates a user with a generated name and password that the seed never uses.</summary>
    /// <param name="role">The role.</param>
    /// <returns>The user and its password.</returns>
    public async Task<(User User, string Password)> CreateUserAsync(Role role = Role.Adjuster)
    {
        var password = "pw-" + Guid.NewGuid().ToString("N");
        var hasher = new PasswordHasher<User>();
        var user = User.Create(Guid.NewGuid(), "t305." + Guid.NewGuid().ToString("N"), "Test User", role, u => hasher.HashPassword(u, password));

        await using var scope = Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>();
        context.Users.Add(user);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        return (user, password);
    }

    /// <summary>Deletes a user row.</summary>
    /// <param name="userId">The user id.</param>
    /// <returns>A task.</returns>
    public async Task DeleteUserAsync(Guid userId)
    {
        await using var scope = Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>().Users
            .Where(u => u.Id == userId)
            .ExecuteDeleteAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Changes a user's role.</summary>
    /// <param name="userId">The user id.</param>
    /// <param name="role">The new role.</param>
    /// <returns>A task.</returns>
    public async Task SetRoleAsync(Guid userId, Role role)
    {
        await using var scope = Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>().Users
            .Where(u => u.Id == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, role), TestContext.Current.CancellationToken);
    }

    /// <inheritdoc />
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(collection =>
        {
            collection.AddSingleton<ILoggerProvider>(Logs);
            collection.AddSingleton<TimeProvider>(Time);
            services?.Invoke(collection);
        });
    }
}
