using System.Collections;
using System.Globalization;
using System.Resources;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ProtectYou.Api.Common.Text;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Infrastructure.Text;

namespace ProtectYou.Api.IntegrationTests.Startup;

/// <summary>
/// T-LANG (Task T3.01a; LD-29; LLD-2.11 "Culture wiring"; LLD-4 "Localization key"; Security step 2b; HLD-6.15,
/// NFR-16, SEC-02). The supported-languages check refuses an empty list, an invalid culture name, a duplicate
/// (case-insensitive), a first entry other than <c>en</c> and a language without satellite resources, with exit code 1
/// and the matching <c>StartupMessages</c> text; <c>["en"]</c> starts and wires request localization.
/// Needs no database and binds no port: refused processes (<see cref="ApiProcessRunner"/>, T3.01f) stop before the
/// host is built, with a content root in a fresh temp folder; the starting host is the in-memory test server with a temp document root.
/// </summary>
public sealed class SupportedLanguagesTests
{
    private const string ValidConnection = ApiProcessRunner.DummyConnection;

    private static readonly string StartupFamily = StartupText.ResourceBaseName;

    // ---- The check itself (exact resource texts) -----------------------------------------------------------------

    [Fact]
    public void En_alone_is_accepted()
    {
        var families = Families();

        var loaded = SupportedLanguagesCheck.TryLoad(Configuration("en"), families, out var languages, out var refusal);

        Assert.True(loaded);
        Assert.Null(refusal);
        Assert.Equal(["en"], languages.Select(l => l.Name));
    }

    [Fact]
    public void An_empty_or_missing_list_is_refused()
    {
        Assert.False(SupportedLanguagesCheck.TryLoad(Configuration(), Families(), out var languages, out var refusal));

        Assert.Empty(languages);
        Assert.Equal(StartupText.Get(StartupMessageKeys.SupportedLanguagesEmpty), refusal);
    }

    [Theory]
    [InlineData("xx-Bogus")]
    [InlineData("english")]
    [InlineData("")]
    [InlineData(" ")]
    public void An_entry_that_is_not_a_predefined_culture_name_is_refused(string name)
    {
        Assert.False(SupportedLanguagesCheck.TryLoad(Configuration("en", name), Families(), out _, out var refusal));

        Assert.Equal(StartupText.Format(StartupMessageKeys.SupportedLanguageInvalid, ("language", name)), refusal);
    }

    [Theory]
    [InlineData("en", "en")]
    [InlineData("en", "EN")]
    [InlineData("en", "fr", "Fr")]
    public void A_duplicate_compared_case_insensitively_is_refused(params string[] names)
    {
        Assert.False(SupportedLanguagesCheck.TryLoad(Configuration(names), Families(), out _, out var refusal));

        Assert.Equal(StartupText.Format(StartupMessageKeys.SupportedLanguageDuplicate, ("language", names[^1])), refusal);
    }

    [Theory]
    [InlineData("fr")]
    [InlineData("en-GB")]
    public void A_first_entry_other_than_the_neutral_language_is_refused(string first)
    {
        Assert.False(SupportedLanguagesCheck.TryLoad(Configuration(first, "en"), Families(), out _, out var refusal));

        Assert.Equal(
            StartupText.Format(StartupMessageKeys.DefaultLanguageMismatch, ("language", first), ("neutralLanguage", "en")),
            refusal);
    }

    [Fact]
    public void A_language_without_satellite_resources_is_refused_naming_the_family()
    {
        Assert.False(SupportedLanguagesCheck.TryLoad(Configuration("en", "fr"), Families(), out _, out var refusal));

        Assert.Equal(
            StartupText.Format(StartupMessageKeys.LanguageResourcesMissing, ("language", "fr"), ("family", StartupFamily)),
            refusal);
    }

    [Fact]
    public void Every_family_is_checked_including_Infrastructure()
    {
        // The Api family has a French set here; the Infrastructure family does not.
        IReadOnlyList<ResourceManager> families = [new SatelliteStub(StartupFamily, "fr"), .. InfrastructureResources.All];

        Assert.False(SupportedLanguagesCheck.TryLoad(Configuration("en", "fr"), families, out _, out var refusal));

        Assert.Equal(
            StartupText.Format(StartupMessageKeys.LanguageResourcesMissing, ("language", "fr"), ("family", InfrastructureResources.All[0].BaseName)),
            refusal);
    }

    [Fact]
    public void A_language_with_satellite_resources_for_every_family_is_accepted_in_order()
    {
        IReadOnlyList<ResourceManager> families = [new SatelliteStub("Stub.First", "fr-FR"), new SatelliteStub("Stub.Second", "fr-FR")];

        Assert.True(SupportedLanguagesCheck.TryLoad(Configuration("en", "fr-fr"), families, out var languages, out var refusal));

        Assert.Null(refusal);
        Assert.Equal(["en", "fr-FR"], languages.Select(l => l.Name));
    }

    [Fact]
    public void Refusal_wording_is_the_operator_english_of_the_resources()
    {
        SupportedLanguagesCheck.TryLoad(Configuration("en", "fr"), Families(), out _, out var refusal);

        Assert.Equal(
            "Start-up refused: the language 'fr' is listed in Localization:SupportedLanguages, but the resource family ProtectYou.Api.Resources.StartupMessages has no satellite resources for it. Add the translated resource file and rebuild, or remove the language from the list.",
            refusal);
    }

    [Fact]
    public void Every_language_entry_starts_with_Start_up_refused()
    {
        string[] keys =
        [
            StartupMessageKeys.SupportedLanguagesEmpty,
            StartupMessageKeys.SupportedLanguageInvalid,
            StartupMessageKeys.SupportedLanguageDuplicate,
            StartupMessageKeys.DefaultLanguageMismatch,
            StartupMessageKeys.LanguageResourcesMissing,
        ];

        Assert.All(keys, key => Assert.StartsWith("Start-up refused:", StartupText.Get(key), StringComparison.Ordinal));
    }

    // ---- The real process: exit code 1 and the text on standard error -----------------------------------------------

    public static TheoryData<string, string[]> RefusedProcessCases => new()
    {
        { "empty", [] },
        { "invalid", ["en", "xx-Bogus"] },
        { "duplicate", ["en", "EN"] },
        { "first not en", ["fr", "en"] },
        { "fr without resources", ["en", "fr"] },
    };

    [Theory]
    [MemberData(nameof(RefusedProcessCases))]
    public async Task Process_start_is_refused_with_exit_code_1_and_the_matching_text(string name, string[] languages)
    {
        var expected = name switch
        {
            "empty" => StartupText.Get(StartupMessageKeys.SupportedLanguagesEmpty),
            "invalid" => StartupText.Format(StartupMessageKeys.SupportedLanguageInvalid, ("language", "xx-Bogus")),
            "duplicate" => StartupText.Format(StartupMessageKeys.SupportedLanguageDuplicate, ("language", "EN")),
            "first not en" => StartupText.Format(StartupMessageKeys.DefaultLanguageMismatch, ("language", "fr"), ("neutralLanguage", "en")),
            _ => StartupText.Format(StartupMessageKeys.LanguageResourcesMissing, ("language", "fr"), ("family", StartupFamily)),
        };

        var result = await ApiProcessRunner.RunToExitAsync(new ApiProcessOptions
        {
            EditAppSettings = json => json["Localization"]!["SupportedLanguages"] = new JsonArray(languages.Select(l => (JsonNode?)JsonValue.Create(l)).ToArray()),
        });

        Assert.Equal(SupportedLanguagesCheck.RefusedExitCode, result.ExitCode);
        Assert.Contains(expected, result.StandardError, StringComparison.Ordinal);
    }

    // ---- ["en"] starts and wires TextLanguages and request localization ---------------------------------------------

    [Fact]
    public void The_committed_en_list_starts_and_wires_text_languages_and_request_localization()
    {
        using var factory = new WorkbenchFactory().WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Workbench"] = ValidConnection,
                ["Demo:Password"] = "demo",
                ["Documents:RootPath"] = Path.Combine(NewTempFolder(), "documents"),
            })));
        using var client = factory.CreateClient();

        var textLanguages = factory.Services.GetRequiredService<TextLanguages>();
        Assert.Equal("en", textLanguages.Default.Name);
        Assert.Equal(["en"], textLanguages.Supported.Select(l => l.Name));

        var options = factory.Services.GetRequiredService<IOptions<RequestLocalizationOptions>>().Value;
        Assert.Equal(CultureInfo.InvariantCulture, options.DefaultRequestCulture.Culture);
        Assert.Equal("en", options.DefaultRequestCulture.UICulture.Name);
        Assert.Equal([CultureInfo.InvariantCulture], options.SupportedCultures!);
        Assert.Equal(["en"], options.SupportedUICultures!.Select(c => c.Name));
        Assert.True(options.FallBackToParentUICultures);
        Assert.False(options.ApplyCurrentCultureToResponseHeaders);
        var provider = Assert.Single(options.RequestCultureProviders);
        Assert.IsType<AcceptLanguageHeaderRequestCultureProvider>(provider);
    }

    // ---- Helpers --------------------------------------------------------------------------------------------------

    /// <summary>The families <c>Program</c> passes: the Api's start-up family plus Infrastructure's.</summary>
    private static IReadOnlyList<ResourceManager> Families() =>
        [new ResourceManager(StartupText.ResourceBaseName, typeof(StartupText).Assembly), .. InfrastructureResources.All];

    private static IConfiguration Configuration(params string[] languages) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(languages.Select((language, i) =>
                new KeyValuePair<string, string?>($"{SupportedLanguagesCheck.ConfigurationKey}:{i.ToString(CultureInfo.InvariantCulture)}", language)))
            .Build();

    private static string NewTempFolder() => Path.Combine(Path.GetTempPath(), "protectyou-t301a", Guid.NewGuid().ToString("N"));

    /// <summary>A resource family with a satellite set for one culture only (stands in for a translated family).</summary>
    private sealed class SatelliteStub(string baseName, string culture) : ResourceManager(baseName, typeof(SatelliteStub).Assembly)
    {
        public override ResourceSet? GetResourceSet(CultureInfo culture1, bool createIfNotExists, bool tryParents) =>
            string.Equals(culture1.Name, culture, StringComparison.OrdinalIgnoreCase) ? new ResourceSet(new EmptyReader()) : null;
    }

    private sealed class EmptyReader : IResourceReader
    {
        public void Close()
        {
        }

        public void Dispose()
        {
        }

        public IDictionaryEnumerator GetEnumerator() => new Hashtable().GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
