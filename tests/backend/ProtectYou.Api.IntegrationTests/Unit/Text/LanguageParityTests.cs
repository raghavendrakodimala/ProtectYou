using System.Globalization;
using System.Xml.Linq;
using ProtectYou.Infrastructure.Text.Formatting;

namespace ProtectYou.Api.IntegrationTests.Unit.Text;

/// <summary>
/// T-PAR (Task T3.01d; LLD-2.11 "Tests", HLD-6.15 test 5): for every <c>*.&lt;lang&gt;.resx</c> found beside a neutral
/// file in <c>src/backend/**/Resources/</c>, the same key set and the same placeholder names per key, parsed from the
/// source XML with <see cref="System.Xml.Linq"/>. No language file exists yet, so the repository check passes
/// trivially; the comparison itself is proven on in-memory documents.
/// </summary>
public sealed class LanguageParityTests
{
    [Fact]
    public void Every_language_file_matches_its_neutral_file()
    {
        var problems = new List<string>();

        foreach (var (neutral, language) in LanguagePairs())
        {
            problems.AddRange(Compare(XDocument.Load(neutral), XDocument.Load(language))
                .Select(p => $"{Path.GetFileName(language)}: {p}"));
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void The_neutral_resource_files_are_found()
    {
        var neutral = ResourceFiles().Where(f => LanguageOf(f) is null).Select(Path.GetFileName).ToList();

        Assert.Contains("ErrorMessages.resx", neutral);
        Assert.Contains("StartupMessages.resx", neutral);
        Assert.Contains("ConfigurationMessages.resx", neutral);
        Assert.Contains("ReferenceLabels.resx", neutral);
    }

    [Fact]
    public void A_missing_extra_or_differently_filled_key_is_reported()
    {
        var neutral = Resx(("A.Title", "Title"), ("A.Detail", "Only {assignee} can."), ("B.Detail", "Fixed."));
        var language = Resx(("A.Title", "Titre"), ("A.Detail", "Seul {who} peut."), ("C.Detail", "Extra."));

        var problems = Compare(neutral, language);

        Assert.Equal(3, problems.Count);
        Assert.Contains(problems, p => p.Contains("B.Detail", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("C.Detail", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("A.Detail", StringComparison.Ordinal));
    }

    [Fact]
    public void Identical_keys_and_placeholders_pass()
    {
        var neutral = Resx(("A.Detail", "Only {assignee} at {at:time}."));
        var language = Resx(("A.Detail", "A {at:time}, seul {assignee}."));

        Assert.Empty(Compare(neutral, language));
    }

    private static List<string> Compare(XDocument neutral, XDocument language)
    {
        var expected = Entries(neutral);
        var actual = Entries(language);
        var problems = new List<string>();

        problems.AddRange(expected.Keys.Except(actual.Keys, StringComparer.Ordinal).Select(k => $"missing key '{k}'"));
        problems.AddRange(actual.Keys.Except(expected.Keys, StringComparer.Ordinal).Select(k => $"extra key '{k}'"));

        foreach (var key in expected.Keys.Intersect(actual.Keys, StringComparer.Ordinal))
        {
            var want = Placeholders(expected[key]);
            var have = Placeholders(actual[key]);
            if (!want.SequenceEqual(have, StringComparer.Ordinal))
            {
                problems.Add($"'{key}' placeholders [{string.Join(", ", have)}] differ from [{string.Join(", ", want)}]");
            }
        }

        return problems;
    }

    private static List<string> Placeholders(string template) =>
        [.. TemplateFormatter.Placeholders(template).Order(StringComparer.Ordinal)];

    private static Dictionary<string, string> Entries(XDocument document) =>
        document.Root!.Elements("data").ToDictionary(
            d => (string)d.Attribute("name")!,
            d => (string?)d.Element("value") ?? string.Empty,
            StringComparer.Ordinal);

    private static XDocument Resx(params (string Key, string Value)[] entries) =>
        new(new XElement("root", entries.Select(e =>
            new XElement("data", new XAttribute("name", e.Key), new XElement("value", e.Value)))));

    private static IEnumerable<(string Neutral, string Language)> LanguagePairs()
    {
        foreach (var file in ResourceFiles())
        {
            if (LanguageOf(file) is not { } language)
            {
                continue;
            }

            var name = Path.GetFileName(file);
            var neutralName = name[..^(language.Length + ".resx".Length + 1)] + ".resx";
            var neutral = Path.Combine(Path.GetDirectoryName(file)!, neutralName);
            if (File.Exists(neutral))
            {
                yield return (neutral, file);
            }
        }
    }

    private static IEnumerable<string> ResourceFiles() =>
        Directory.EnumerateFiles(Path.Combine(TestSupport.RepositoryRoot(), "src", "backend"), "*.resx", SearchOption.AllDirectories)
            .Where(f => string.Equals(Path.GetFileName(Path.GetDirectoryName(f)), "Resources", StringComparison.Ordinal))
            .Where(f => !f.Split(Path.DirectorySeparatorChar).Any(s => s is "bin" or "obj"));

    /// <summary>The culture name of <c>Name.&lt;lang&gt;.resx</c>, or null for a neutral file.</summary>
    private static string? LanguageOf(string file)
    {
        var withoutExtension = Path.GetFileNameWithoutExtension(file);
        var dot = withoutExtension.LastIndexOf('.');
        if (dot < 0)
        {
            return null;
        }

        var candidate = withoutExtension[(dot + 1)..];
        try
        {
            return CultureInfo.GetCultureInfo(candidate, predefinedOnly: true).Name.Length > 0 ? candidate : null;
        }
        catch (CultureNotFoundException)
        {
            return null;
        }
    }
}
