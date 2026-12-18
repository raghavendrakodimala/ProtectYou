using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.Common;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Identity;
using ProtectYou.Domain.Identity;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Seeding;

namespace ProtectYou.Api.IntegrationTests.Auth;

/// <summary>
/// Task T3.06 (design.md Security "Authorization policies"; DOM-63; AC-04.2; NFR-11; TB-05): the 403 <c>ProblemDetails</c>
/// of <c>AdjusterOnly</c> and <c>ManagerOnly</c>, through two probes that run in the app's own authentication and
/// authorization pipeline, so the bodies come from <see cref="ProblemAuthorizationResultHandler"/>. Also AUTH-401
/// variants 4 and 5 on the <c>AdjusterOnly</c> probe: 401, never 403.
/// </summary>
[Collection(TestDatabase.Collection)]
public sealed class RolePolicyTests(TestDatabase database) : IAsyncLifetime
{
    private readonly ProbeWorkbenchFactory factory = new(database);

    public async ValueTask InitializeAsync() => await factory.ReseedAsync();

    public async ValueTask DisposeAsync() => await factory.DisposeAsync();

    [Fact]
    public async Task Adjuster_on_the_AdjusterOnly_probe_is_allowed()
    {
        using var response = await SendAsync(HttpMethod.Post, "/probe/adjuster", Token(SeedScenarioCatalogue.AdjusterA.Id, "adjuster.a", Role.Adjuster));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Manager_on_the_ManagerOnly_probe_is_allowed()
    {
        using var response = await SendAsync(HttpMethod.Get, "/probe/manager", Token(SeedScenarioCatalogue.Manager.Id, "manager", Role.Manager));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Manager_on_the_AdjusterOnly_probe_gets_403_ROLE_NOT_PERMITTED_with_the_exact_text()
    {
        using var response = await SendAsync(HttpMethod.Post, "/probe/adjuster", Token(SeedScenarioCatalogue.Manager.Id, "manager", Role.Manager));

        var body = await AssertForbiddenAsync(response);
        Assert.Equal("ROLE_NOT_PERMITTED", (string?)body["code"]);
        Assert.Equal("Claims Managers have view-only access.", (string?)body["detail"]);
    }

    [Fact]
    public async Task Adjuster_on_the_ManagerOnly_probe_gets_403_MANAGER_ONLY()
    {
        using var response = await SendAsync(HttpMethod.Get, "/probe/manager", Token(SeedScenarioCatalogue.AdjusterA.Id, "adjuster.a", Role.Adjuster));

        var body = await AssertForbiddenAsync(response);
        Assert.Equal("MANAGER_ONLY", (string?)body["code"]);
        Assert.Equal("This page is for the Claims Manager.", (string?)body["detail"]);
    }

    [Fact]
    public async Task No_token_on_the_probes_gets_401_never_403()
    {
        using var adjuster = await SendAsync(HttpMethod.Post, "/probe/adjuster", null);
        using var manager = await SendAsync(HttpMethod.Get, "/probe/manager", null);

        await AssertUnauthorizedAsync(adjuster);
        await AssertUnauthorizedAsync(manager);
    }

    [Fact]
    public async Task Variant_4_unknown_sub_on_the_AdjusterOnly_probe_gets_401_never_403()
    {
        using var response = await SendAsync(HttpMethod.Post, "/probe/adjuster", Token(Guid.NewGuid(), "stranger", Role.Adjuster));

        await AssertUnauthorizedAsync(response);
    }

    [Fact]
    public async Task Variant_5_role_differs_from_the_directory_on_the_AdjusterOnly_probe_gets_401_never_403()
    {
        // The directory says Manager; the token claims Adjuster. A policy-only check would let it through.
        using var response = await SendAsync(HttpMethod.Post, "/probe/adjuster", Token(SeedScenarioCatalogue.Manager.Id, "manager", Role.Adjuster));

        await AssertUnauthorizedAsync(response);
    }

    private string Token(Guid id, string username, Role role) =>
        factory.Services.GetRequiredService<ITokenIssuer>()
            .Issue(User.Create(id, username, username, role, _ => "not-a-hash")).AccessToken;

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? bearer)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static async Task<JsonObject> AssertForbiddenAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.False(response.Headers.Contains("WWW-Authenticate"));
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!.AsObject();
        Assert.Equal(403, (int?)body["status"]);
        Assert.Matches("^[0-9a-f]{32}$", (string?)body["traceId"]);
        return body;
    }

    private static async Task AssertUnauthorizedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", Assert.Single(response.Headers.GetValues("WWW-Authenticate")));
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))!.AsObject();
        Assert.Equal("UNAUTHENTICATED", (string?)body["code"]);
    }
}
