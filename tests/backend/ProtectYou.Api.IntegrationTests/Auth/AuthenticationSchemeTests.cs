using System.Collections;
using System.Net;
using System.Reflection;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ProtectYou.Api.Common;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Auth;

/// <summary>
/// Task T3.05, ruling 7 c (design.md "T3.05 blocker ruling" 2, F2): exactly one authentication scheme, the built-in bearer
/// token, as the default; no authorization policy (default, fallback, any named policy) and no endpoint's
/// <see cref="IAuthorizeData"/> or <see cref="AuthorizationPolicy"/> metadata names an authentication scheme, because a
/// policy with schemes would authenticate again and turn a revoked user into a 403. Also: the fallback policy requires an
/// authenticated user, and the authorization result handler is the app's. Needs no database. T3.06 re-runs it.
/// </summary>
public sealed class AuthenticationSchemeTests
{
    [Fact]
    public async Task Exactly_one_authentication_scheme_is_registered_and_it_is_the_default_bearer_token()
    {
        await using var factory = new ProbeWorkbenchFactory();
        var schemes = factory.Services.GetRequiredService<IAuthenticationSchemeProvider>();

        var all = (await schemes.GetAllSchemesAsync()).ToList();

        var only = Assert.Single(all);
        Assert.Equal(BearerTokenDefaults.AuthenticationScheme, only.Name);
        Assert.Equal(BearerTokenDefaults.AuthenticationScheme, (await schemes.GetDefaultAuthenticateSchemeAsync())?.Name);
        Assert.Equal(BearerTokenDefaults.AuthenticationScheme, (await schemes.GetDefaultChallengeSchemeAsync())?.Name);
    }

    [Fact]
    public async Task No_policy_and_no_endpoint_names_an_authentication_scheme()
    {
        await using var factory = new ProbeWorkbenchFactory();
        var options = factory.Services.GetRequiredService<IOptions<AuthorizationOptions>>().Value;
        var violations = new List<string>();

        Check("DefaultPolicy", options.DefaultPolicy);
        Check("FallbackPolicy", options.FallbackPolicy);
        foreach (var (name, policy) in NamedPolicies(options))
        {
            Check($"policy '{name}'", policy);
        }

        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints;
        Assert.NotEmpty(endpoints);
        foreach (var endpoint in endpoints)
        {
            foreach (var data in endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>())
            {
                if (!string.IsNullOrEmpty(data.AuthenticationSchemes))
                {
                    violations.Add($"endpoint '{endpoint.DisplayName}' IAuthorizeData names {data.AuthenticationSchemes}");
                }
            }

            foreach (var policy in endpoint.Metadata.GetOrderedMetadata<AuthorizationPolicy>())
            {
                Check($"endpoint '{endpoint.DisplayName}' policy", policy);
            }
        }

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));

        void Check(string where, AuthorizationPolicy? policy)
        {
            if (policy is not null && policy.AuthenticationSchemes.Count > 0)
            {
                violations.Add($"{where} names {string.Join(", ", policy.AuthenticationSchemes)}");
            }
        }
    }

    [Fact]
    public async Task The_fallback_policy_requires_an_authenticated_user_and_the_handler_is_the_apps()
    {
        await using var factory = new ProbeWorkbenchFactory();
        var options = factory.Services.GetRequiredService<IOptions<AuthorizationOptions>>().Value;

        Assert.NotNull(options.FallbackPolicy);
        Assert.IsType<DenyAnonymousAuthorizationRequirement>(Assert.Single(options.FallbackPolicy.Requirements));
        Assert.IsType<ProblemAuthorizationResultHandler>(
            factory.Services.GetRequiredService<Microsoft.AspNetCore.Authorization.IAuthorizationMiddlewareResultHandler>());
    }

    [Fact]
    public async Task The_framework_adds_no_second_WWW_Authenticate_value_to_a_401()
    {
        await using var factory = new ProbeWorkbenchFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/api/me", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", Assert.Single(response.Headers.GetValues("WWW-Authenticate")));
    }

    /// <summary>
    /// The named policies: <see cref="AuthorizationOptions"/> keeps them in a non-public map with no public enumeration,
    /// so the test reads that map by reflection and fails loudly if its shape changes.
    /// </summary>
    private static IEnumerable<(string Name, AuthorizationPolicy Policy)> NamedPolicies(AuthorizationOptions options)
    {
        var map = typeof(AuthorizationOptions)
            .GetProperties(BindingFlags.NonPublic | BindingFlags.Instance)
            .Select(p => p.GetValue(options))
            .Concat(typeof(AuthorizationOptions).GetFields(BindingFlags.NonPublic | BindingFlags.Instance).Select(f => f.GetValue(options)))
            .OfType<IDictionary>()
            .FirstOrDefault()
            ?? throw new InvalidOperationException("AuthorizationOptions no longer keeps its named policies in a dictionary.");

        foreach (DictionaryEntry entry in map)
        {
            var value = entry.Value is Task<AuthorizationPolicy?> task ? task.GetAwaiter().GetResult() : entry.Value as AuthorizationPolicy;
            if (value is not null)
            {
                yield return ((string)entry.Key, value);
            }
        }
    }
}
