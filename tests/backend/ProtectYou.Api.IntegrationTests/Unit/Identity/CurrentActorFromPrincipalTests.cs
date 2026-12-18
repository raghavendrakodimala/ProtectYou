using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using ProtectYou.Api.Common;
using ProtectYou.Application.Identity;
using ProtectYou.Domain.Identity;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.IntegrationTests.Unit.Identity;

/// <summary>
/// Task T3.05, ruling 7 f and ruling 3 (design.md "T3.05 blocker ruling"; SEC-10): <see cref="CurrentActorFromPrincipal"/>
/// as a unit, over a counting <see cref="IUserDirectory"/>. One lookup per (sub, role) per scope, the same principal
/// instance back on accept, an unauthenticated principal on every rejection, and no actor without an accepted principal.
/// </summary>
public sealed class CurrentActorFromPrincipalTests
{
    private static readonly Guid UserId = new("1b0d6c2e-6a51-4a8e-9a4e-3f6f1a2b3c4d");

    [Fact]
    public async Task Two_calls_with_the_same_principal_make_one_lookup_and_return_the_same_instance()
    {
        var directory = new CountingDirectory(new Actor(UserId, "Directory Name", Role.Adjuster));
        var sut = Create(directory);
        var principal = Principal(UserId.ToString("D"), "Adjuster", "Token Name");

        var first = await sut.TransformAsync(principal);
        var second = await sut.TransformAsync(principal);

        Assert.Same(principal, first);
        Assert.Same(principal, second);
        Assert.Equal(1, directory.Calls);
        Assert.Equal(UserId, sut.Actor.UserId);
        Assert.Equal("Directory Name", sut.Actor.DisplayName);
        Assert.Equal(Role.Adjuster, sut.Actor.Role);
    }

    [Fact]
    public async Task A_different_sub_is_looked_up_again()
    {
        var directory = new CountingDirectory(null);
        var sut = Create(directory);

        await sut.TransformAsync(Principal(UserId.ToString("D"), "Adjuster"));
        await sut.TransformAsync(Principal(Guid.NewGuid().ToString("D"), "Adjuster"));

        Assert.Equal(2, directory.Calls);
    }

    [Fact]
    public async Task An_unauthenticated_principal_passes_unchanged_without_a_lookup()
    {
        var directory = new CountingDirectory(new Actor(UserId, "X", Role.Adjuster));
        var sut = Create(directory);
        var anonymous = new ClaimsPrincipal(new ClaimsIdentity());

        Assert.Same(anonymous, await sut.TransformAsync(anonymous));
        Assert.Equal(0, directory.Calls);
        Assert.Throws<InvalidOperationException>(() => sut.Actor);
    }

    public static TheoryData<Actor?, string> Rejections => new()
    {
        { null, "Adjuster" },
        { new Actor(UserId, "X", Role.Manager), "Adjuster" },
        { new Actor(UserId, "X", Role.Adjuster), "adjuster" },
        { new Actor(UserId, "X", Role.Adjuster), "0" },
    };

    [Theory]
    [MemberData(nameof(Rejections))]
    public async Task An_unknown_user_or_a_role_that_is_not_the_directory_role_name_is_rejected(Actor? stored, string roleClaim)
    {
        var sut = Create(new CountingDirectory(stored));

        var result = await sut.TransformAsync(Principal(UserId.ToString("D"), roleClaim));

        Assert.False(result.Identity?.IsAuthenticated);
        Assert.Empty(result.Claims);
        Assert.Throws<InvalidOperationException>(() => sut.Actor);
    }

    [Theory]
    [InlineData("not-a-guid")]
    [InlineData("{1b0d6c2e-6a51-4a8e-9a4e-3f6f1a2b3c4d}")]
    [InlineData("1b0d6c2e6a514a8e9a4e3f6f1a2b3c4d")]
    public async Task A_sub_that_is_not_a_D_format_guid_is_rejected_without_a_lookup(string sub)
    {
        var directory = new CountingDirectory(new Actor(UserId, "X", Role.Adjuster));
        var sut = Create(directory);

        var result = await sut.TransformAsync(Principal(sub, "Adjuster"));

        Assert.False(result.Identity?.IsAuthenticated);
        Assert.Equal(0, directory.Calls);
    }

    [Fact]
    public async Task Two_sub_claims_or_two_role_claims_are_rejected()
    {
        var directory = new CountingDirectory(new Actor(UserId, "X", Role.Adjuster));
        var sut = Create(directory);
        var twoSubs = Principal(UserId.ToString("D"), "Adjuster");
        ((ClaimsIdentity)twoSubs.Identity!).AddClaim(new Claim("sub", Guid.NewGuid().ToString("D")));
        var twoRoles = Principal(UserId.ToString("D"), "Adjuster");
        ((ClaimsIdentity)twoRoles.Identity!).AddClaim(new Claim("role", "Manager"));
        var noRole = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", UserId.ToString("D"))], "BearerToken"));

        Assert.False((await sut.TransformAsync(twoSubs)).Identity?.IsAuthenticated);
        Assert.False((await sut.TransformAsync(twoRoles)).Identity?.IsAuthenticated);
        Assert.False((await sut.TransformAsync(noRole)).Identity?.IsAuthenticated);
        Assert.Equal(0, directory.Calls);
    }

    [Fact]
    public async Task A_missing_request_context_throws()
    {
        var sut = new CurrentActorFromPrincipal(new CountingDirectory(null), new HttpContextAccessor());

        await Assert.ThrowsAsync<InvalidOperationException>(() => sut.TransformAsync(Principal(UserId.ToString("D"), "Adjuster")));
    }

    [Fact]
    public async Task A_directory_failure_is_not_caught()
    {
        var sut = Create(new ThrowingDirectory());

        await Assert.ThrowsAsync<TimeoutException>(() => sut.TransformAsync(Principal(UserId.ToString("D"), "Adjuster")));
        Assert.Throws<InvalidOperationException>(() => sut.Actor);
    }

    [Fact]
    public async Task The_lookup_uses_the_request_abort_token()
    {
        var directory = new CountingDirectory(new Actor(UserId, "X", Role.Adjuster));
        using var abort = new CancellationTokenSource();
        var context = new DefaultHttpContext { RequestAborted = abort.Token };
        var sut = new CurrentActorFromPrincipal(directory, new HttpContextAccessor { HttpContext = context });

        await sut.TransformAsync(Principal(UserId.ToString("D"), "Adjuster"));

        Assert.Equal(abort.Token, directory.LastToken);
    }

    private static CurrentActorFromPrincipal Create(IUserDirectory directory) =>
        new(directory, new HttpContextAccessor { HttpContext = new DefaultHttpContext() });

    private static ClaimsPrincipal Principal(string sub, string role, string name = "Name") =>
        new(new ClaimsIdentity(
            [new Claim("sub", sub), new Claim("name", name), new Claim("role", role)],
            "BearerToken",
            "name",
            "role"));

    private sealed class CountingDirectory(Actor? actor) : IUserDirectory
    {
        public int Calls { get; private set; }

        public CancellationToken LastToken { get; private set; }

        public Task<User?> FindByUsernameAsync(string username, CancellationToken ct) => throw new NotSupportedException();

        public Task<CurrentUser?> FindUserAsync(Guid userId, CancellationToken ct) => throw new NotSupportedException();

        public Task<Actor?> FindActorAsync(Guid userId, CancellationToken ct)
        {
            Calls++;
            LastToken = ct;
            return Task.FromResult(actor);
        }
    }

    private sealed class ThrowingDirectory : IUserDirectory
    {
        public Task<User?> FindByUsernameAsync(string username, CancellationToken ct) => throw new NotSupportedException();

        public Task<CurrentUser?> FindUserAsync(Guid userId, CancellationToken ct) => throw new NotSupportedException();

        public Task<Actor?> FindActorAsync(Guid userId, CancellationToken ct) => throw new TimeoutException("database down");
    }
}
