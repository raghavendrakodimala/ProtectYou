using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Identity;
using ProtectYou.Domain.Identity;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Identity;
using ProtectYou.Infrastructure.Persistence;
using ProtectYou.Infrastructure.Seeding;

namespace ProtectYou.Api.IntegrationTests.Identity;

/// <summary>
/// Task T3.04: <see cref="IPasswordVerifier"/> and <see cref="PlatformPasswordVerifier"/> (design.md Security
/// "Authentication", <c>IPasswordVerifier</c>; FR-04, DOM-66). The verifier accepts each seeded hash with the demo
/// password, refuses a wrong password, and for an unknown user runs against the dummy hash and returns false. The demo
/// password is read from the test host's configuration and never printed.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class PasswordVerifierTests(TestDatabase database) : IAsyncLifetime
{
    private readonly WorkbenchFactory factory = new(database);

    /// <summary>This class reads demo data, so it reseeds first (design.md "Demo data in integration tests").</summary>
    public async ValueTask InitializeAsync() => await factory.ReseedAsync();

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public void The_verifier_is_the_platform_singleton() =>
        Assert.Same(Verifier, Assert.IsType<PlatformPasswordVerifier>(factory.Services.GetRequiredService<IPasswordVerifier>()));

    [Fact]
    public async Task Every_seeded_user_is_accepted_with_the_demo_password()
    {
        var users = await SeededUsersAsync();

        Assert.Equal(3, users.Count);
        Assert.All(users, user => Assert.True(Verifier.Verify(user, DemoPassword)));
    }

    [Fact]
    public async Task A_wrong_password_is_refused()
    {
        var user = (await SeededUsersAsync()).Single(u => u.Username == SeedScenarioCatalogue.AdjusterA.Username);

        Assert.False(Verifier.Verify(user, DemoPassword + "x"));
        Assert.False(Verifier.Verify(user, string.Empty));
        Assert.False(Verifier.Verify(user, "x" + DemoPassword));
    }

    [Fact]
    public void The_dummy_user_path_returns_false_whatever_the_password()
    {
        Assert.False(Verifier.Verify(null, DemoPassword));
        Assert.False(Verifier.Verify(null, string.Empty));
        Assert.False(Verifier.Verify(null, "unknown"));
    }

    [Fact]
    public void A_null_password_throws()
    {
        Assert.Throws<ArgumentNullException>("password", () => Verifier.Verify(null, null!));
    }

    [Fact]
    public void A_hash_that_needs_rehashing_counts_as_success_and_is_not_rewritten()
    {
        var oldFormat = new PasswordHasher<User>(Options.Create(new PasswordHasherOptions { CompatibilityMode = PasswordHasherCompatibilityMode.IdentityV2 }));
        var user = User.Create(Guid.NewGuid(), "rehash." + Guid.NewGuid().ToString("N"), "Rehash", Role.Adjuster, u => oldFormat.HashPassword(u, "old-format-password"));
        var stored = user.PasswordHash;

        Assert.Equal(PasswordVerificationResult.SuccessRehashNeeded, new PasswordHasher<User>().VerifyHashedPassword(user, stored, "old-format-password"));
        Assert.True(Verifier.Verify(user, "old-format-password"));
        Assert.Equal(stored, user.PasswordHash);
    }

    [Fact]
    public async Task The_seeded_hash_is_a_platform_hash_not_the_password()
    {
        var users = await SeededUsersAsync();

        Assert.All(users, user =>
        {
            Assert.NotEqual(DemoPassword, user.PasswordHash);
            Assert.DoesNotContain(DemoPassword, user.PasswordHash, StringComparison.Ordinal);
        });
    }

    private IPasswordVerifier Verifier => factory.Services.GetRequiredService<IPasswordVerifier>();

    private string DemoPassword =>
        factory.Services.GetRequiredService<IConfiguration>()["Demo:Password"]
        ?? throw new InvalidOperationException("Demo:Password is not set for the test host.");

    private async Task<List<User>> SeededUsersAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<WorkbenchDbContext>().Users.AsNoTracking()
            .OrderBy(u => u.Username)
            .ToListAsync(TestContext.Current.CancellationToken);
    }
}
