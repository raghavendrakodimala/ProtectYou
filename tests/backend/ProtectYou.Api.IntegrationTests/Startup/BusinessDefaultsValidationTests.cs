using System.Collections;
using System.Collections.Frozen;
using System.Globalization;
using System.Reflection;
using System.Resources;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims.Flags;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Configuration;
using ProtectYou.Infrastructure.Text.Formatting;

namespace ProtectYou.Api.IntegrationTests.Startup;

/// <summary>
/// Business defaults configuration seam (Task T3.01; LLD-4, LLD-7 root validation, LLD-2.11 configuration messages;
/// HLD-6.6, ADR-0012, SA-Q4; FR-125, NFR-15, VN-01, VN-02, VN-03, SEC-02, SEC-06). Each invalid case is applied to the
/// committed <c>appsettings.json</c> and must refuse to start the Api, run as a separate process through <see cref="ApiProcessRunner"/> (T3.01f); every message comes from
/// <c>ConfigurationMessages</c> through <see cref="ConfigurationText"/>. Needs no database and binds no port; the
/// document root is always a fresh folder under the temp folder, never the default root.
/// </summary>
public sealed class BusinessDefaultsValidationTests
{
    private const string Secret = "not-a-real-secret";
    private const string ValidConnection = "Host=127.0.0.1;Port=1;Database=protectyou_test;Username=protectyou;Password=" + Secret;
    private const string DemoPassword = "demo-secret-value";

    private static readonly JsonDocumentOptions JsonOptions = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    // ---- Committed defaults ------------------------------------------------------------------------------------------

    [Fact]
    public void Committed_defaults_start_the_host_and_build_the_snapshot()
    {
        using var factory = Configured();
        var provider = factory.Services.GetRequiredService<IBusinessDefaults>();
        var snapshot = provider.Current;

        Assert.Same(snapshot, provider.Current);
        Assert.Same(provider, factory.Services.GetRequiredService<IBusinessDefaults>());

        foreach (var code in new[] { "GBP", "EUR", "INR", "AUD", "USD" })
        {
            Assert.Equal(2, snapshot.Currencies.MinorUnits(new Currency(code)));
        }

        Assert.Equal(["AU", "FR", "IE", "IN", "UK", "US"], snapshot.Markets.Keys.Select(k => k.Value).Order(StringComparer.Ordinal));
        var uk = snapshot.Markets[new MarketCode("UK")];
        Assert.Equal("GBP", uk.Currency.Code);
        Assert.Equal(BusinessCalendar.UtcRule, uk.ReferenceDateRule);
        Assert.Equal(48, uk.PickUpOverdueHours);
        Assert.Equal(48, uk.PaymentNeedsActionHours);
        Assert.Equal("INR", snapshot.Markets[new MarketCode("IN")].Currency.Code);
        Assert.Equal("EUR", snapshot.Markets[new MarketCode("FR")].Currency.Code);

        Assert.Equal((10, 1000), (snapshot.Reason.Min, snapshot.Reason.Max));
        Assert.Equal((1, 4000), (snapshot.NoteText.Min, snapshot.NoteText.Max));
        Assert.Equal((1, 4000), (snapshot.MessageText.Min, snapshot.MessageText.Max));

        Assert.Equal(
            ["NotCovered", "OutsidePolicyPeriod", "Excluded", "BelowExcess", "InformationNotProvided", "Other"],
            snapshot.DeclineReasons.Select(r => r.Code));
        Assert.Equal(["OutsidePolicyPeriod"], snapshot.DeclineReasons.Where(r => r.RequiresCoverageAlert).Select(r => r.Code));
        var informationNotProvided = snapshot.DeclineReasons.Single(r => r.Code == "InformationNotProvided");
        Assert.Equal([new MarketCode("IN")], informationNotProvided.ExcludedMarkets);
        Assert.All(snapshot.DeclineReasons.Where(r => r.Code != "InformationNotProvided"), r => Assert.Empty(r.ExcludedMarkets));

        Assert.Equal(
            ["Photo", "RepairEstimate", "Invoice", "PoliceIncidentReport", "ProofOfOwnership", "Correspondence", "Other"],
            snapshot.DocumentTypes);
        Assert.Equal(["Pdf", "Jpeg", "Png"], snapshot.AllowedFileKinds);
        Assert.Equal(10_485_760, snapshot.MaxDocumentBytes);
        Assert.Equal(3, snapshot.MaxDocumentsPerMessage);
        Assert.Equal(["Approved", "Declined", "PaymentConfirmed"], snapshot.NotificationTriggers.Order(StringComparer.Ordinal));
        Assert.Equal(30, snapshot.InSettlementDays);
        Assert.Equal(["0-7", "8-30", "31-90", "91-"], snapshot.AgeingBuckets.Select(b => $"{b.FromDays}-{b.ToDays}"));

        var options = factory.Services.GetRequiredService<IOptions<BusinessDefaultsOptions>>().Value;
        Assert.Equal(24, options.ReplayWindowHours);
    }

    [Fact]
    public void Snapshot_collections_are_frozen()
    {
        using var factory = Configured();
        var snapshot = factory.Services.GetRequiredService<IBusinessDefaults>().Current;

        Assert.IsAssignableFrom<FrozenDictionary<MarketCode, MarketDefaults>>(snapshot.Markets);
        Assert.IsAssignableFrom<FrozenSet<string>>(snapshot.NotificationTriggers);
        Assert.All(snapshot.DeclineReasons, r => Assert.IsAssignableFrom<FrozenSet<MarketCode>>(r.ExcludedMarkets));
        Assert.False(snapshot.DeclineReasons is IList<DeclineReasonDefinition> { IsReadOnly: false });
        Assert.False(snapshot.DocumentTypes is IList<string> { IsReadOnly: false });
        Assert.False(snapshot.AllowedFileKinds is IList<string> { IsReadOnly: false });
    }

    [Fact]
    public void Committed_section_holds_codes_and_values_only_and_no_other_stretch_keys()
    {
        var root = CommittedAppSettings();
        var section = root["BusinessDefaults"]!.AsObject();

        Assert.Equal(
            ["AgeingBuckets", "AllowedFileKinds", "ApprovalThresholds", "Currencies", "DeclineReasons", "DocumentTypes", "InMotorSurveyorThreshold", "InSettlementDays", "Markets", "MaxDocumentBytes",
             "MaxDocumentsPerMessage", "MessageText", "NoteText", "NotificationTriggers", "Reason", "ReplayWindowHours"],
            section.Select(p => p.Key).Order(StringComparer.Ordinal));

        var json = section.ToJsonString();
        foreach (var labelKey in new[] { "Label", "ComplaintsBody" })
        {
            Assert.DoesNotContain($"\"{labelKey}\"", json, StringComparison.Ordinal);
        }

        Assert.All(section["Markets"]!.AsArray(), m => Assert.Equal("Utc", (string?)m!["ReferenceDateRule"]));
        Assert.Equal(@"%LOCALAPPDATA%\ProtectYou\documents", (string?)root["Documents"]!["RootPath"]);
        Assert.Equal("08:00:00", (string?)root["Auth"]!["TokenLifetime"]);
    }

    // ---- VN-02 and table-driven markets -----------------------------------------------------------------------------

    [Fact]
    public void A_changed_pick_up_threshold_reaches_the_snapshot_and_the_flag_cut_off()
    {
        using var factory = Configured(json => Market(json, "UK")["PickUpOverdueHours"] = 24);
        var snapshot = factory.Services.GetRequiredService<IBusinessDefaults>().Current;
        var now = new DateTimeOffset(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

        Assert.Equal(24, snapshot.Markets[new MarketCode("UK")].PickUpOverdueHours);
        Assert.Equal(48, snapshot.Markets[new MarketCode("IE")].PickUpOverdueHours);

        var context = FlagEvaluationContext.Create(now, DateOnly.FromDateTime(now.UtcDateTime), snapshot);
        var reported = now.AddHours(-25);
        Assert.True(reported < context.PickUpCutoffs["UK"]);
        Assert.False(reported < context.PickUpCutoffs["IE"]);
    }

    [Fact]
    public void A_new_market_and_currencies_with_0_and_3_minor_units_need_no_code_change()
    {
        using var factory = Configured(json =>
        {
            var section = json["BusinessDefaults"]!;
            section["Currencies"]!.AsArray().Add(new JsonObject { ["Code"] = "JPY", ["MinorUnits"] = 0 });
            section["Currencies"]!.AsArray().Add(new JsonObject { ["Code"] = "KWD", ["MinorUnits"] = 3 });
            // LLD-4: every configured currency has exactly one approval threshold.
            section["ApprovalThresholds"]!.AsArray().Add(new JsonObject { ["Currency"] = "JPY", ["Amount"] = "1000000" });
            section["ApprovalThresholds"]!.AsArray().Add(new JsonObject { ["Currency"] = "KWD", ["Amount"] = "1500.000" });
            section["Markets"]!.AsArray().Add(new JsonObject
            {
                ["Code"] = "KW", ["Currency"] = "KWD", ["ReferenceDateRule"] = "Utc", ["PickUpOverdueHours"] = 72, ["PaymentNeedsActionHours"] = 24,
            });
        },
        // A new market also needs its complaints-body label, a resource entry (HLD-6.15, LD-27), checked by T-LBL
        // (ReferenceLabelsStartupTests); this test proves only that no code change is needed.
        host: b => b.ConfigureTestServices(services => services.Remove(services.Single(
            s => s.ServiceType == typeof(IValidateOptions<BusinessDefaultsOptions>) && s.ImplementationType == typeof(ReferenceLabelsValidator)))));
        var snapshot = factory.Services.GetRequiredService<IBusinessDefaults>().Current;

        Assert.Equal(0, snapshot.Currencies.MinorUnits(new Currency("JPY")));
        Assert.Equal(3, snapshot.Currencies.MinorUnits(new Currency("KWD")));
        Assert.Equal(72, snapshot.Markets[new MarketCode("KW")].PickUpOverdueHours);
    }

    // ---- Each invalid case refuses start ----------------------------------------------------------------------------

    public static TheoryData<string> InvalidCases => [.. Cases.Keys];

    // Refused starts run the built Api as a process (T3.01f, F-1): Program keeps RunAsync, so no in-memory host races.
    [Theory]
    [MemberData(nameof(InvalidCases))]
    public async Task An_invalid_business_default_refuses_start_with_its_configuration_message(string name)
    {
        var (edit, tokenLifetime, expected) = Cases[name];

        var result = await ApiProcessRunner.RunToExitAsync(new ApiProcessOptions
        {
            EditAppSettings = edit, ConnectionString = ValidConnection, DemoPassword = DemoPassword, TokenLifetime = tokenLifetime,
        });

        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains(expected, result.Failures);
        Assert.DoesNotContain(Secret, result.StandardOutput, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, result.StandardError, StringComparison.Ordinal);
        Assert.DoesNotContain(DemoPassword, result.StandardOutput, StringComparison.Ordinal);
        Assert.DoesNotContain(DemoPassword, result.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Refusal_wording_is_the_operator_english_of_the_resources()
    {
        var result = await ApiProcessRunner.RunToExitAsync(new ApiProcessOptions { EditAppSettings = json => Market(json, "UK")["Currency"] = "NZD" });

        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains(
            "Start-up refused: the market 'UK' uses the currency 'NZD', which is not listed in BusinessDefaults:Currencies. Add the currency or correct the market.",
            result.Failures);
    }

    private static readonly Dictionary<string, (Action<JsonNode> Edit, string? TokenLifetime, string Expected)> Cases = new()
    {
        ["approval threshold currency unknown"] = (
            j => j["BusinessDefaults"]!["ApprovalThresholds"]!.AsArray().Add(new JsonObject { ["Currency"] = "NZD", ["Amount"] = "100.00" }), null,
            ConfigurationText.Format(ConfigurationMessageKeys.ApprovalThresholdCurrencyUnknown, ("currency", "NZD"))),
        ["approval threshold missing for a listed currency"] = (
            j => j["BusinessDefaults"]!["ApprovalThresholds"]!.AsArray().RemoveAt(3), null,
            ConfigurationText.Format(ConfigurationMessageKeys.ApprovalThresholdMissing, ("currency", "AUD"))),
        ["approval threshold duplicate"] = (
            j => j["BusinessDefaults"]!["ApprovalThresholds"]!.AsArray().Add(new JsonObject { ["Currency"] = "GBP", ["Amount"] = "100.00" }), null,
            ConfigurationText.Format(ConfigurationMessageKeys.ApprovalThresholdDuplicate, ("currency", "GBP"))),
        ["approval threshold amount not positive"] = (
            j => j["BusinessDefaults"]!["ApprovalThresholds"]![0]!["Amount"] = "0.00", null,
            ConfigurationText.Format(ConfigurationMessageKeys.ApprovalThresholdAmountInvalid, ("currency", "GBP"))),
        ["currency code duplicate"] = (
            j => Item(j, "Currencies", 1)["Code"] = "GBP", null,
            ConfigurationText.Format(ConfigurationMessageKeys.CurrencyCodeDuplicate, ("code", "GBP"))),
        ["currency code not ISO"] = (
            j => Item(j, "Currencies", 4)["Code"] = "usd", null,
            ConfigurationText.Format(ConfigurationMessageKeys.CurrencyCodeInvalid, ("code", "usd"))),
        ["minor units above 4"] = (
            j => Item(j, "Currencies", 0)["MinorUnits"] = 5, null,
            ConfigurationText.Format(ConfigurationMessageKeys.CurrencyMinorUnitsOutOfRange, ("code", "GBP"), ("minorUnits", "5"))),
        ["market code duplicate"] = (
            j => Market(j, "IE")["Code"] = "UK", null,
            ConfigurationText.Format(ConfigurationMessageKeys.MarketCodeDuplicate, ("market", "UK"))),
        ["market code missing"] = (
            j => Market(j, "IE")["Code"] = "", null,
            ConfigurationText.Format(ConfigurationMessageKeys.CodeMissing, ("section", "BusinessDefaults:Markets"))),
        ["market currency not listed"] = (
            j => Market(j, "AU")["Currency"] = "NZD", null,
            ConfigurationText.Format(ConfigurationMessageKeys.MarketCurrencyUnknown, ("market", "AU"), ("currency", "NZD"))),
        ["pick-up hours zero"] = (
            j => Market(j, "UK")["PickUpOverdueHours"] = 0, null,
            ConfigurationText.Format(ConfigurationMessageKeys.MarketHoursNotPositive, ("market", "UK"), ("setting", "PickUpOverdueHours"))),
        ["payment hours negative"] = (
            j => Market(j, "IN")["PaymentNeedsActionHours"] = -1, null,
            ConfigurationText.Format(ConfigurationMessageKeys.MarketHoursNotPositive, ("market", "IN"), ("setting", "PaymentNeedsActionHours"))),
        ["unknown reference-date rule"] = (
            j => Market(j, "FR")["ReferenceDateRule"] = "Local", null,
            ConfigurationText.Format(ConfigurationMessageKeys.ReferenceDateRuleUnknown, ("market", "FR"), ("rule", "Local"))),
        ["reason min above max"] = (
            j => j["BusinessDefaults"]!["Reason"]!["Min"] = 1001, null,
            ConfigurationText.Format(ConfigurationMessageKeys.LengthRangeInvalid, ("setting", "BusinessDefaults:Reason"), ("min", "1001"), ("max", "1000"))),
        ["note min zero"] = (
            j => j["BusinessDefaults"]!["NoteText"]!["Min"] = 0, null,
            ConfigurationText.Format(ConfigurationMessageKeys.LengthRangeInvalid, ("setting", "BusinessDefaults:NoteText"), ("min", "0"), ("max", "4000"))),
        ["message min above max"] = (
            j => j["BusinessDefaults"]!["MessageText"]!["Max"] = 0, null,
            ConfigurationText.Format(ConfigurationMessageKeys.LengthRangeInvalid, ("setting", "BusinessDefaults:MessageText"), ("min", "1"), ("max", "0"))),
        ["decline reason code duplicate"] = (
            j => Item(j, "DeclineReasons", 5)["Code"] = "NotCovered", null,
            ConfigurationText.Format(ConfigurationMessageKeys.DeclineReasonCodeDuplicate, ("code", "NotCovered"))),
        ["excluded market missing"] = (
            j => Item(j, "DeclineReasons", 4)["ExcludedMarkets"] = new JsonArray("IN", "SG"), null,
            ConfigurationText.Format(ConfigurationMessageKeys.ExcludedMarketUnknown, ("code", "InformationNotProvided"), ("market", "SG"))),
        ["document types empty"] = (
            j => j["BusinessDefaults"]!["DocumentTypes"] = new JsonArray(), null,
            ConfigurationText.Get(ConfigurationMessageKeys.DocumentTypesEmpty)),
        ["document type unknown"] = (
            j => j["BusinessDefaults"]!["DocumentTypes"]!.AsArray().Add("Selfie"), null,
            ConfigurationText.Format(ConfigurationMessageKeys.DocumentTypeUnknown, ("code", "Selfie"))),
        ["file kinds empty"] = (
            j => j["BusinessDefaults"]!["AllowedFileKinds"] = new JsonArray(), null,
            ConfigurationText.Get(ConfigurationMessageKeys.AllowedFileKindsEmpty)),
        ["max document bytes zero"] = (
            j => j["BusinessDefaults"]!["MaxDocumentBytes"] = 0, null,
            ConfigurationText.Get(ConfigurationMessageKeys.MaxDocumentBytesNotPositive)),
        ["max documents per message zero"] = (
            j => j["BusinessDefaults"]!["MaxDocumentsPerMessage"] = 0, null,
            ConfigurationText.Get(ConfigurationMessageKeys.MaxDocumentsPerMessageTooSmall)),
        ["unknown trigger"] = (
            j => j["BusinessDefaults"]!["NotificationTriggers"]!.AsArray().Add("Rejected"), null,
            ConfigurationText.Format(ConfigurationMessageKeys.NotificationTriggerUnknown, ("trigger", "Rejected"))),
        ["settlement days zero"] = (
            j => j["BusinessDefaults"]!["InSettlementDays"] = 0, null,
            ConfigurationText.Get(ConfigurationMessageKeys.InSettlementDaysNotPositive)),
        ["ageing buckets empty"] = (
            j => j["BusinessDefaults"]!["AgeingBuckets"] = new JsonArray(), null,
            ConfigurationText.Get(ConfigurationMessageKeys.AgeingBucketsInvalid)),
        ["ageing buckets with a gap"] = (
            j => j["BusinessDefaults"]!["AgeingBuckets"]![1]!["FromDays"] = 9, null,
            ConfigurationText.Get(ConfigurationMessageKeys.AgeingBucketsInvalid)),
        ["ageing buckets not starting at 0"] = (
            j => j["BusinessDefaults"]!["AgeingBuckets"]![0]!["FromDays"] = 1, null,
            ConfigurationText.Get(ConfigurationMessageKeys.AgeingBucketsInvalid)),
        ["ageing buckets with a closed last bucket"] = (
            j => j["BusinessDefaults"]!["AgeingBuckets"]![3]!["ToDays"] = 365, null,
            ConfigurationText.Get(ConfigurationMessageKeys.AgeingBucketsInvalid)),
        ["surveyor threshold zero"] = (
            j => j["BusinessDefaults"]!["InMotorSurveyorThreshold"]!["Amount"] = 0, null,
            ConfigurationText.Format(ConfigurationMessageKeys.InMotorSurveyorThresholdInvalid, ("currency", "INR"))),
        ["surveyor threshold currency not listed"] = (
            j => j["BusinessDefaults"]!["InMotorSurveyorThreshold"]!["Currency"] = "XXX", null,
            ConfigurationText.Format(ConfigurationMessageKeys.InMotorSurveyorThresholdInvalid, ("currency", "XXX"))),
        ["replay window shorter than token lifetime"] = (
            j => j["BusinessDefaults"]!["ReplayWindowHours"] = 7, null,
            ConfigurationText.Format(ConfigurationMessageKeys.ReplayWindowTooShort, ("hours", "7"), ("tokenHours", "8"))),
        ["replay window shorter than a longer token lifetime"] = (
            _ => { }, "1.00:00:01",
            ConfigurationText.Format(ConfigurationMessageKeys.ReplayWindowTooShort, ("hours", "24"), ("tokenHours", "24"))),
        ["token lifetime not a time span"] = (
            _ => { }, "eight hours",
            ConfigurationText.Get(ConfigurationMessageKeys.TokenLifetimeInvalid)),
    };

    // ---- Document root (LLD-7, SEC-06) ------------------------------------------------------------------------------

    public static TheoryData<string> RefusedRoots => ["relative", "unexpanded variable", "drive root", "profile folder", "inside repository"];

    [Theory]
    [MemberData(nameof(RefusedRoots))]
    public async Task A_refused_document_root_stops_the_host_and_is_not_created(string name)
    {
        var (root, key) = name switch
        {
            "relative" => ("documents", ConfigurationMessageKeys.RootPathNotAbsolute),
            "unexpanded variable" => (Path.Combine("%PROTECTYOU_T301_UNSET_VARIABLE%", "documents"), ConfigurationMessageKeys.RootPathNotAbsolute),
            "drive root" => (Path.GetPathRoot(Path.GetTempPath())!, ConfigurationMessageKeys.RootPathDriveRoot),
            "profile folder" => (Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ConfigurationMessageKeys.RootPathProfileFolder),
            _ => (Path.Combine(TestSupport.RepositoryRoot(), "src", "backend", "documents-" + Guid.NewGuid().ToString("N")), ConfigurationMessageKeys.RootPathInsideRepository),
        };
        var existedBefore = Directory.Exists(root);

        var result = await ApiProcessRunner.RunToExitAsync(new ApiProcessOptions { DocumentsRootPath = root });

        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains(ConfigurationText.Get(key), result.Failures);
        Assert.Equal(existedBefore, Directory.Exists(root));
    }

    [Fact]
    public async Task A_document_root_inside_the_web_root_stops_the_host()
    {
        var webRoot = Path.Combine(Path.GetTempPath(), "protectyou-tests", "webroot-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(webRoot);
        var root = Path.Combine(webRoot, "documents");
        try
        {
            var result = await ApiProcessRunner.RunToExitAsync(new ApiProcessOptions { DocumentsRootPath = root, WebRoot = webRoot });

            Assert.NotEqual(0, result.ExitCode);
            Assert.Equal([ConfigurationText.Get(ConfigurationMessageKeys.RootPathInsideWebRoot)], result.Failures);
            Assert.False(Directory.Exists(root));
        }
        finally
        {
            Directory.Delete(webRoot, recursive: true);
        }
    }

    [Fact]
    public void The_document_root_is_expanded_validated_and_created()
    {
        var variable = "PROTECTYOU_T301_ROOT_" + Guid.NewGuid().ToString("N");
        var parent = NewTempFolder();
        Environment.SetEnvironmentVariable(variable, parent);
        try
        {
            using var factory = Configured(rootPath: Path.Combine($"%{variable}%", "documents"));
            using var client = factory.CreateClient();

            var expected = Path.Combine(parent, "documents");
            Assert.Equal(expected, factory.Services.GetRequiredService<IOptions<DocumentsOptions>>().Value.RootPath);
            Assert.True(Directory.Exists(expected));
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, null);
        }
    }

    // ---- Configuration messages: completeness, placeholders, neutral lookup (T-COMP, T-PH for this family) --------

    [Fact]
    public void Every_key_constant_is_declared_with_its_argument_names()
    {
        var constants = typeof(ConfigurationMessageKeys)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal(constants, ConfigurationMessageKeys.ArgumentNames.Keys.Order(StringComparer.Ordinal).ToList());
        Assert.All(constants, k => Assert.True(
            k.StartsWith("BusinessDefaults.", StringComparison.Ordinal) || k.StartsWith("Documents.RootPath.", StringComparison.Ordinal)
                || k == ConfigurationMessageKeys.ReferenceLabelsMissing,
            $"'{k}' is outside the BusinessDefaults.<Rule>, Documents.RootPath.<Rule> and ReferenceLabels.Missing keys."));
    }

    [Fact]
    public void Every_key_exists_with_exactly_its_placeholders_and_no_orphan_entry()
    {
        var entries = NeutralEntries();

        Assert.Equal(
            ConfigurationMessageKeys.ArgumentNames.Keys.Order(StringComparer.Ordinal),
            entries.Keys.Order(StringComparer.Ordinal));
        foreach (var (key, arguments) in ConfigurationMessageKeys.ArgumentNames)
        {
            Assert.False(string.IsNullOrWhiteSpace(entries[key]), $"'{key}' is blank.");
            var placeholders = TemplateFormatter.Placeholders(entries[key]);
            Assert.True(
                placeholders.Order(StringComparer.Ordinal).SequenceEqual(arguments.Order(StringComparer.Ordinal), StringComparer.Ordinal),
                $"'{key}': placeholders [{string.Join(", ", placeholders)}] differ from arguments [{string.Join(", ", arguments)}].");
            Assert.StartsWith("Start-up refused:", entries[key], StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Texts_come_from_the_neutral_resources_whatever_the_process_culture()
    {
        var original = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fr-FR");

            Assert.Equal(NeutralEntries()[ConfigurationMessageKeys.DocumentTypesEmpty], ConfigurationText.Get(ConfigurationMessageKeys.DocumentTypesEmpty));
            Assert.Equal(
                "Start-up refused: BusinessDefaults:ReplayWindowHours is 7, shorter than the token lifetime of 8 hours (Auth:TokenLifetime). Keep idempotency records at least as long as a token lives.",
                ConfigurationText.Format(ConfigurationMessageKeys.ReplayWindowTooShort, ("hours", "7"), ("tokenHours", "8")));
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = original;
        }
    }

    [Fact]
    public void A_missing_key_is_a_programming_error()
    {
        Assert.Throws<InvalidOperationException>(() => ConfigurationText.Get("BusinessDefaults.NoSuchRule"));
    }

    // ---- Helpers ----------------------------------------------------------------------------------------------------

    /// <summary>
    /// The host with the committed <c>appsettings.json</c> (optionally edited) in place of the file source, and the two
    /// required secrets and the document root added last, above user-secrets and
    /// environment variables (CI sets <c>Documents__RootPath</c>).
    /// </summary>
    private static WebApplicationFactory<Program> Configured(
        Action<JsonNode>? edit = null,
        string? rootPath = null,
        Action<IWebHostBuilder>? host = null) =>
        new WorkbenchFactory().WithWebHostBuilder(b =>
        {
            host?.Invoke(b);
            b.ConfigureAppConfiguration((context, configuration) =>
            {
                var index = configuration.Sources
                    .Select((source, i) => (source, i))
                    .Single(s => s.source is JsonConfigurationSource { Path: "appsettings.json" }).i;
                var json = JsonNode.Parse(File.ReadAllText(Path.Combine(context.HostingEnvironment.ContentRootPath, "appsettings.json")), documentOptions: JsonOptions)!;
                edit?.Invoke(json);
                configuration.Sources[index] = new JsonStreamConfigurationSource { Stream = new MemoryStream(Encoding.UTF8.GetBytes(json.ToJsonString())) };

                var values = new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Workbench"] = ValidConnection,
                    ["Demo:Password"] = DemoPassword,
                    ["Documents:RootPath"] = rootPath ?? Path.Combine(NewTempFolder(), "documents"),
                };
                configuration.AddInMemoryCollection(values);
            });
        });

    private static JsonNode Item(JsonNode json, string list, int index) => json["BusinessDefaults"]![list]![index]!;

    private static JsonNode Market(JsonNode json, string code) =>
        json["BusinessDefaults"]!["Markets"]!.AsArray().Single(m => (string?)m!["Code"] == code)!;

    private static JsonNode CommittedAppSettings() =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(TestSupport.RepositoryRoot(), "src", "backend", "ProtectYou.Api", "appsettings.json")), documentOptions: JsonOptions)!;

    private static string NewTempFolder() => Path.Combine(Path.GetTempPath(), "protectyou-t301", Guid.NewGuid().ToString("N"));

    private static Dictionary<string, string> NeutralEntries()
    {
        var resources = new ResourceManager(ConfigurationText.ResourceBaseName, typeof(ConfigurationText).Assembly);
        var set = resources.GetResourceSet(CultureInfo.InvariantCulture, createIfNotExists: true, tryParents: false);
        Assert.NotNull(set);

        var entries = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (DictionaryEntry entry in set)
        {
            entries.Add((string)entry.Key, Assert.IsType<string>(entry.Value));
        }

        return entries;
    }
}
