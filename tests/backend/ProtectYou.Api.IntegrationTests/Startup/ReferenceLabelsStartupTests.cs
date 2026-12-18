using System.Globalization;
using System.Resources;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Configuration;
using ProtectYou.Infrastructure.Text;

namespace ProtectYou.Api.IntegrationTests.Startup;

/// <summary>
/// T-LBL (Task T3.01b; LD-27; LLD-2.11 "Configured-code labels"; H52, HLD-6.15): a configured code with no
/// default-language label refuses start-up with <c>ReferenceLabels.Missing</c>, which lists every missing key in one
/// message; a blank entry counts as missing. Needs no database and binds no port; the document root is a fresh folder
/// under the temp folder.
/// </summary>
public sealed class ReferenceLabelsStartupTests
{
    private const string ValidConnection = ApiProcessRunner.DummyConnection;

    private static readonly JsonDocumentOptions JsonOptions = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    [Fact]
    public void Committed_defaults_have_every_label_and_start_the_host()
    {
        using var factory = Configured();
        using var client = factory.CreateClient();

        var validators = factory.Services.GetServices<IValidateOptions<BusinessDefaultsOptions>>().ToList();
        Assert.Equal([typeof(BusinessDefaultsValidator), typeof(ReferenceLabelsValidator)], validators.Select(v => v.GetType()));
        Assert.Same(factory.Services.GetRequiredService<ReferenceLabels>(), factory.Services.GetRequiredService<ReferenceLabels>());
    }

    // Refused starts run the built Api as a process (T3.01f, F-1): Program keeps RunAsync, so no in-memory host races.
    [Fact]
    public async Task A_decline_reason_without_a_label_refuses_start_naming_the_key()
    {
        var result = await Refused(json => List(json, "DeclineReasons").Add(new JsonObject
        {
            ["Code"] = "Bogus", ["ExcludedMarkets"] = new JsonArray(), ["RequiresCoverageAlert"] = false,
        }));

        Assert.Equal(
            ["Start-up refused: these configured codes have no label in the default language: DeclineReason.Bogus. Add each key to ReferenceLabels.resx, then rebuild."],
            result.Failures);
    }

    [Fact]
    public async Task Every_missing_key_is_listed_in_one_message()
    {
        var result = await Refused(json =>
        {
            List(json, "DeclineReasons").Add(new JsonObject { ["Code"] = "Bogus", ["ExcludedMarkets"] = new JsonArray(), ["RequiresCoverageAlert"] = false });
            List(json, "DeclineReasons").Add(new JsonObject { ["Code"] = "notcovered", ["ExcludedMarkets"] = new JsonArray(), ["RequiresCoverageAlert"] = false });
            List(json, "Markets").Add(new JsonObject
            {
                ["Code"] = "NZ", ["Currency"] = "AUD", ["ReferenceDateRule"] = "Utc", ["PickUpOverdueHours"] = 48, ["PaymentNeedsActionHours"] = 48,
            });
            List(json, "Markets").Add(new JsonObject
            {
                ["Code"] = "SG", ["Currency"] = "USD", ["ReferenceDateRule"] = "Utc", ["PickUpOverdueHours"] = 48, ["PaymentNeedsActionHours"] = 48,
            });
        });

        var expected = ConfigurationText.Format(
            ConfigurationMessageKeys.ReferenceLabelsMissing,
            ("keys", "DeclineReason.Bogus, DeclineReason.notcovered, Market.NZ.ComplaintsBody, Market.SG.ComplaintsBody"));
        Assert.Equal([expected], result.Failures);
    }

    [Fact]
    public async Task The_label_check_runs_after_the_business_defaults_check_and_adds_its_own_message()
    {
        // An unknown reference-date rule and an unknown document type are refused by BusinessDefaultsValidator and have
        // no label either: both messages appear, the label message last.
        var result = await Refused(json =>
        {
            List(json, "Markets").Single(m => (string?)m!["Code"] == "FR")!["ReferenceDateRule"] = "Local";
            List(json, "DocumentTypes").Add("Selfie");
        });

        Assert.Contains(
            ConfigurationText.Format(ConfigurationMessageKeys.ReferenceDateRuleUnknown, ("market", "FR"), ("rule", "Local")),
            result.Failures);
        Assert.Equal(
            ConfigurationText.Format(ConfigurationMessageKeys.ReferenceLabelsMissing, ("keys", "DocumentType.Selfie, ReferenceDateRule.Local")),
            result.Failures.Last());
    }

    [Fact]
    public void A_blank_entry_counts_as_missing_and_labels_are_read_in_the_default_language()
    {
        var english = CultureInfo.GetCultureInfo("en");
        var stub = new StubResources(english, new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["DeclineReason.NotCovered"] = "Not covered by your policy",
            ["DeclineReason.Other"] = "   ",
            ["DocumentType.Photo"] = "Photo",
            ["Market.UK.ComplaintsBody"] = string.Empty,
            ["ReferenceDateRule.Utc"] = "UTC calendar date",
        });
        var validator = new ReferenceLabelsValidator(new ReferenceLabels(stub), new TextLanguages([english, CultureInfo.GetCultureInfo("fr")]));
        var options = new BusinessDefaultsOptions
        {
            DeclineReasons = [new() { Code = "NotCovered" }, new() { Code = "Other" }],
            DocumentTypes = ["Photo"],
            Markets = [new() { Code = "UK", ReferenceDateRule = "Utc" }, new() { Code = "IE", ReferenceDateRule = "Utc" }],
        };

        var result = validator.Validate(Options.DefaultName, options);

        Assert.True(result.Failed);
        Assert.Equal(
            [ConfigurationText.Format(ConfigurationMessageKeys.ReferenceLabelsMissing, ("keys", "DeclineReason.Other, Market.UK.ComplaintsBody, Market.IE.ComplaintsBody"))],
            result.Failures);
        Assert.NotEmpty(stub.Requested);
        Assert.All(stub.Requested, c => Assert.Same(english, c));
    }

    [Fact]
    public void Each_kind_builds_its_key_and_a_missing_or_blank_entry_throws_on_get()
    {
        var english = CultureInfo.GetCultureInfo("en");
        var labels = new ReferenceLabels(new StubResources(english, new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["DeclineReason.A"] = "a",
            ["DocumentType.B"] = "b",
            ["Market.C.ComplaintsBody"] = "c",
            ["ReferenceDateRule.D"] = "d",
            ["DeclineReason.Blank"] = " ",
        }));

        Assert.Equal("a", labels.Get(ReferenceLabelKind.DeclineReason, "A", english));
        Assert.Equal("b", labels.Get(ReferenceLabelKind.DocumentType, "B", english));
        Assert.Equal("c", labels.Get(ReferenceLabelKind.MarketComplaintsBody, "C", english));
        Assert.Equal("d", labels.Get(ReferenceLabelKind.ReferenceDateRule, "D", english));
        Assert.Throws<InvalidOperationException>(() => labels.Get(ReferenceLabelKind.DeclineReason, "Blank", english));
        var missing = Assert.Throws<InvalidOperationException>(() => labels.Get(ReferenceLabelKind.DocumentType, "a", english));
        Assert.Contains("'DocumentType.a'", missing.Message, StringComparison.Ordinal);
    }

    // ---- Helpers ----------------------------------------------------------------------------------------------------

    /// <summary>A resource manager over fixed entries that records the cultures it is asked for.</summary>
    private sealed class StubResources(CultureInfo expected, Dictionary<string, string?> entries)
        : ResourceManager("ProtectYou.Tests.StubReferenceLabels", typeof(StubResources).Assembly)
    {
        public List<CultureInfo> Requested { get; } = [];

        public override string? GetString(string name, CultureInfo? culture)
        {
            Requested.Add(culture ?? expected);
            return entries.GetValueOrDefault(name);
        }
    }

    private static JsonArray List(JsonNode json, string name) => json["BusinessDefaults"]![name]!.AsArray();

    /// <summary>Runs the built Api with the committed <c>appsettings.json</c> edited by <paramref name="edit"/>; the start must be refused.</summary>
    private static async Task<ApiProcessResult> Refused(Action<JsonNode> edit)
    {
        var result = await ApiProcessRunner.RunToExitAsync(new ApiProcessOptions { EditAppSettings = edit });

        Assert.NotEqual(0, result.ExitCode);
        return result;
    }

    /// <summary>The host with the committed <c>appsettings.json</c> (optionally edited) and the two required secrets.</summary>
    private static WebApplicationFactory<Program> Configured(Action<JsonNode>? edit = null) =>
        new WorkbenchFactory().WithWebHostBuilder(b => b.ConfigureAppConfiguration((context, configuration) =>
        {
            var index = configuration.Sources
                .Select((source, i) => (source, i))
                .Single(s => s.source is JsonConfigurationSource { Path: "appsettings.json" }).i;
            var json = JsonNode.Parse(File.ReadAllText(Path.Combine(context.HostingEnvironment.ContentRootPath, "appsettings.json")), documentOptions: JsonOptions)!;
            edit?.Invoke(json);
            configuration.Sources[index] = new JsonStreamConfigurationSource { Stream = new MemoryStream(Encoding.UTF8.GetBytes(json.ToJsonString())) };

            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Workbench"] = ValidConnection,
                ["Demo:Password"] = "demo-secret-value",
                ["Documents:RootPath"] = Path.Combine(Path.GetTempPath(), "protectyou-t301b", Guid.NewGuid().ToString("N"), "documents"),
            });
        }));
}
