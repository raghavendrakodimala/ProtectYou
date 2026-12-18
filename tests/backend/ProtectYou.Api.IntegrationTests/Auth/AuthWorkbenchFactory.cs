using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Auth;

/// <summary>
/// The application under test for the AUTH sets (T8.01 to T8.03): the <c>protectyou_test</c> database, a known demo
/// password, and a <see cref="FakeTimeProvider"/> in place of the system clock, so a token can be made to expire
/// (AUTH-401 variant 2; the bearer handler reads <c>TimeProvider</c> from DI, SEC-10).
/// </summary>
public sealed class AuthWorkbenchFactory(TestDatabase database) : WorkbenchFactory(database)
{
    /// <summary>The demo password of every seeded user in these tests (a test value, not a secret).</summary>
    public const string DemoPassword = "Auth-Test-Password-1";

    /// <summary>The clock the host reads.</summary>
    public FakeTimeProvider Clock { get; } = new(DateTimeOffset.UtcNow);

    /// <inheritdoc />
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Demo:Password"] = DemoPassword }));
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
        });
    }
}
