using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Resources;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ProtectYou.Api.Common;
using ProtectYou.Api.Common.Text;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Configuration;
using ProtectYou.Infrastructure.Text;

namespace ProtectYou.Api.IntegrationTests.Unit.Text;

/// <summary>
/// Shared access to the neutral resource sets and to an <see cref="ApiText"/> built for unit tests (LLD-2.11 "How tests
/// open the resource sets", R7.1-9): the Api families by their public base-name constants, the Infrastructure families
/// through <see cref="InfrastructureResources.All"/>.
/// </summary>
internal static class TextResources
{
    public static readonly ResourceManager ErrorMessages = new(ApiText.ErrorMessagesBaseName, typeof(ApiText).Assembly);

    public static readonly ResourceManager DisplayText = new(ApiText.DisplayTextBaseName, typeof(ApiText).Assembly);

    public static readonly ResourceManager StartupMessages = new(StartupText.ResourceBaseName, typeof(StartupText).Assembly);

    public static readonly ResourceManager ConfigurationMessages =
        InfrastructureResources.All.Single(r => r.BaseName == ConfigurationText.ResourceBaseName);

    public static readonly ResourceManager ReferenceLabels =
        InfrastructureResources.All.Single(r => r.BaseName == "ProtectYou.Infrastructure.Resources.ReferenceLabels");

    public static readonly ResourceManager LetterTemplates =
        InfrastructureResources.All.Single(r => r.BaseName == "ProtectYou.Infrastructure.Resources.LetterTemplates");

    /// <summary>Every server family present today .</summary>
    public static IReadOnlyList<ResourceManager> AllFamilies => [ErrorMessages, StartupMessages, DisplayText, .. InfrastructureResources.All];

    public static Dictionary<string, string> Neutral(ResourceManager family)
    {
        var set = family.GetResourceSet(CultureInfo.InvariantCulture, createIfNotExists: true, tryParents: false);
        Assert.NotNull(set);

        var entries = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (DictionaryEntry entry in set)
        {
            entries.Add((string)entry.Key, Assert.IsType<string>(entry.Value));
        }

        return entries;
    }

    /// <summary>Every <c>LetterTemplates.Catalogue</c> key × part as its resource key, with the entry's argument names (LD-23).</summary>
    public static IEnumerable<(string Key, LetterTemplateDescriptor Entry)> LetterKeys() =>
        ProtectYou.Domain.Communications.LetterTemplates.Catalogue.SelectMany(entry => entry.Parts.Select(part => ($"{entry.Key}.{part}", entry)));

    public static IEnumerable<ErrorDescriptor> ErrorCatalogue() => DomainErrors.Catalogue.Concat(ApiErrors.Catalogue);

    public static string DetailKey(ErrorDescriptor entry) =>
        entry.Variant is null ? $"{entry.Code}.Detail" : $"{entry.Code}.Detail.{entry.Variant}";

    /// <summary>The <c>ReferenceLabels</c> keys of every configured code in the committed <c>appsettings.json</c> (LD-27).</summary>
    public static HashSet<string> ConfiguredLabelKeys()
    {
        var section = JsonNode.Parse(
            File.ReadAllText(Path.Combine(TestSupport.RepositoryRoot(), "src", "backend", "ProtectYou.Api", "appsettings.json")),
            documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true })!["BusinessDefaults"]!;

        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var reason in section["DeclineReasons"]!.AsArray())
        {
            keys.Add($"DeclineReason.{(string)reason!["Code"]!}");
        }

        foreach (var type in section["DocumentTypes"]!.AsArray())
        {
            keys.Add($"DocumentType.{(string)type!}");
        }

        foreach (var market in section["Markets"]!.AsArray())
        {
            keys.Add($"Market.{(string)market!["Code"]!}.ComplaintsBody");
            keys.Add($"ReferenceDateRule.{(string)market["ReferenceDateRule"]!}");
        }

        return keys;
    }

    /// <summary>An <see cref="ApiText"/> with default language <c>en</c>, GBP/EUR/INR at 2 and JPY at 0 minor units, and a capturing logger.</summary>
    public static (ApiText Text, CapturingLogger<ApiText> Log) CreateApiText()
    {
        var localization = Options.Create(new RequestLocalizationOptions
        {
            DefaultRequestCulture = new RequestCulture(CultureInfo.InvariantCulture, CultureInfo.GetCultureInfo("en")),
        });
        var log = new CapturingLogger<ApiText>();
        return (new ApiText(new FixedDefaults(), localization, log), log);
    }

    private sealed class FixedDefaults : IBusinessDefaults
    {
        public BusinessDefaultsSnapshot Current { get; } = new(
            new CurrencyTable(new Dictionary<string, int> { ["GBP"] = 2, ["EUR"] = 2, ["INR"] = 2, ["JPY"] = 0 }),
            new Dictionary<MarketCode, MarketDefaults>(),
            new LengthRule(10, 1000),
            new LengthRule(1, 4000),
            new LengthRule(1, 4000),
            [],
            ["Photo"],
            ["Pdf"],
            10_485_760,
            3,
            new HashSet<string>(),
            30);
    }
}

/// <summary>A logger that records level, event id and the structured state of each entry.</summary>
internal sealed class CapturingLogger<T> : ILogger<T>
{
    public List<(LogLevel Level, EventId EventId, string Message, IReadOnlyList<KeyValuePair<string, object?>> State)> Entries { get; } = [];

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        var values = state as IReadOnlyList<KeyValuePair<string, object?>> ?? [];
        Entries.Add((logLevel, eventId, formatter(state, exception), values));
    }
}
