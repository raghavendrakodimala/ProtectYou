using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using ProtectYou.Infrastructure.Configuration;

namespace ProtectYou.Api.IntegrationTests.Unit;

/// <summary>
/// <see cref="BusinessDefaultsValidator"/> and <c>ApprovalThresholds[]</c> (LLD-4: one per configured currency). Pure: the
/// committed <c>appsettings.json</c> section is bound to the options and edited in memory; no host, no database.
/// </summary>
public sealed class BusinessDefaultsValidatorApprovalThresholdTests
{
    private static readonly JsonDocumentOptions JsonOptions = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    [Fact]
    public void The_committed_defaults_give_every_configured_currency_one_threshold()
    {
        var failures = Validate(_ => { });

        Assert.Empty(failures);
    }

    [Fact]
    public void A_currency_without_a_threshold_is_refused()
    {
        var failures = Validate(o => o.ApprovalThresholds.RemoveAll(t => t.Currency == "AUD"));

        Assert.Equal([ConfigurationText.Format(ConfigurationMessageKeys.ApprovalThresholdMissing, ("currency", "AUD"))], failures);
    }

    [Fact]
    public void An_empty_threshold_list_names_every_configured_currency()
    {
        var failures = Validate(o => o.ApprovalThresholds.Clear());

        Assert.Equal(
            new[] { "AUD", "EUR", "GBP", "INR", "USD" }.Select(c => ConfigurationText.Format(ConfigurationMessageKeys.ApprovalThresholdMissing, ("currency", c))),
            failures);
    }

    [Fact]
    public void A_second_threshold_for_a_currency_is_refused_as_a_duplicate()
    {
        var failures = Validate(o => o.ApprovalThresholds.Add(new BusinessDefaultsOptions.ApprovalThresholdSettings { Currency = "GBP", Amount = "100.00" }));

        Assert.Equal([ConfigurationText.Format(ConfigurationMessageKeys.ApprovalThresholdDuplicate, ("currency", "GBP"))], failures);
    }

    [Fact]
    public void A_threshold_for_an_unlisted_currency_is_refused()
    {
        var failures = Validate(o => o.ApprovalThresholds.Add(new BusinessDefaultsOptions.ApprovalThresholdSettings { Currency = "NZD", Amount = "100.00" }));

        Assert.Equal([ConfigurationText.Format(ConfigurationMessageKeys.ApprovalThresholdCurrencyUnknown, ("currency", "NZD"))], failures);
    }

    private static IReadOnlyList<string> Validate(Action<BusinessDefaultsOptions> edit)
    {
        var path = Path.Combine(TestSupport.RepositoryRoot(), "src", "backend", "ProtectYou.Api", "appsettings.json");
        var json = JsonNode.Parse(File.ReadAllText(path), documentOptions: JsonOptions)!;
        var configuration = new ConfigurationBuilder()
            .AddJsonStream(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json.ToJsonString())))
            .Build();
        var options = configuration.GetSection(BusinessDefaultsOptions.SectionName).Get<BusinessDefaultsOptions>()!;
        edit(options);

        var result = new BusinessDefaultsValidator(configuration).Validate(null, options);
        return result.Failures?.ToList() ?? [];
    }
}
