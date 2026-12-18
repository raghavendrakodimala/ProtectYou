using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ProtectYou.Api.Common.Limits;
using ProtectYou.Api.Common.Text;
using ProtectYou.Api.IntegrationTests.Infrastructure;

namespace ProtectYou.Api.IntegrationTests.Startup;

/// <summary>
/// Limits options (Task T3.02a; LLD-H54 H54-4 "Options"): the committed defaults, and every zero, negative, non-whole or
/// missing value refuses start with <c>Startup.SettingInvalid</c> naming the setting only. Needs no database.
/// </summary>
public sealed class LimitsOptionsTests
{
    private static string Refusal(string setting) => StartupText.Format(StartupMessageKeys.SettingInvalid, ("setting", setting));

    [Fact]
    public void Committed_defaults_are_those_of_the_design()
    {
        using var factory = new ProbeWorkbenchFactory();
        var limits = factory.Services.GetRequiredService<IOptions<RateLimitingOptions>>().Value;
        var timeouts = factory.Services.GetRequiredService<IOptions<RequestTimeoutOptions>>().Value;

        Assert.Equal((30, 10, 1), (limits.SignIn.TokenLimit, limits.SignIn.TokensPerPeriod, limits.SignIn.ReplenishmentPeriodSeconds));
        Assert.Equal((100, 50, 1), (limits.Commands.TokenLimit, limits.Commands.TokensPerPeriod, limits.Commands.ReplenishmentPeriodSeconds));
        Assert.Equal((300, 150, 1), (limits.Reads.TokenLimit, limits.Reads.TokensPerPeriod, limits.Reads.ReplenishmentPeriodSeconds));
        Assert.Equal((60, 30, 1), (limits.NotFound.TokenLimit, limits.NotFound.TokensPerPeriod, limits.NotFound.ReplenishmentPeriodSeconds));
        Assert.Equal(2, limits.Uploads.PermitLimit);
        Assert.Equal(64, limits.Global.PermitLimit);
        Assert.Equal((30, 120, 300), (timeouts.DefaultSeconds, timeouts.UploadSeconds, timeouts.DownloadSeconds));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1.5")]
    [InlineData("many")]
    [InlineData("")]
    public void The_validator_refuses_a_bad_value_and_names_only_the_setting(string value)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["RateLimiting:Reads:TokenLimit"] = value,
        }).Build();
        var read = RateLimitingOptions.Read(configuration.GetSection(RateLimitingOptions.SectionName));

        var result = new RateLimitingOptionsValidator().Validate(null, read);

        Assert.True(result.Failed);
        Assert.Contains(Refusal("RateLimiting:Reads:TokenLimit"), result.Failures!);
        Assert.DoesNotContain(result.Failures!, f => f.Contains("many", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("RateLimiting", "SignIn", "TokensPerPeriod", "0")]
    [InlineData("RateLimiting", "Commands", "ReplenishmentPeriodSeconds", "-5")]
    [InlineData("RateLimiting", "NotFound", "TokenLimit", "2.5")]
    [InlineData("RateLimiting", "Uploads", "PermitLimit", "0")]
    [InlineData("RateLimiting", "Global", "PermitLimit", "-1")]
    [InlineData("RequestTimeouts", "", "DefaultSeconds", "0")]
    [InlineData("RequestTimeouts", "", "UploadSeconds", "1.5")]
    [InlineData("RequestTimeouts", "", "DownloadSeconds", "-300")]
    public async Task A_bad_setting_refuses_start_with_Startup_SettingInvalid(string section, string group, string key, string value)
    {
        var result = await ApiProcessRunner.RunToExitAsync(new ApiProcessOptions
        {
            EditAppSettings = json =>
            {
                var target = group.Length == 0 ? json[section]! : json[section]![group]!;
                target[key] = value;
            },
        });

        var setting = group.Length == 0 ? $"{section}:{key}" : $"{section}:{group}:{key}";
        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains(Refusal(setting), result.Failures);
    }

    [Fact]
    public void There_is_no_queue_option()
    {
        Assert.DoesNotContain(
            typeof(RateLimitingOptions).Assembly.GetTypes().Where(t => t.Namespace == typeof(RateLimitingOptions).Namespace).SelectMany(t => t.GetProperties()),
            p => p.Name.Contains("Queue", StringComparison.OrdinalIgnoreCase));
    }
}
