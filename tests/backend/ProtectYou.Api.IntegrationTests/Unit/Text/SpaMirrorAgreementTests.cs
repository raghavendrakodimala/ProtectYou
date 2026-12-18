using System.Text.Json;
using System.Text.Json.Nodes;

namespace ProtectYou.Api.IntegrationTests.Unit.Text;

/// <summary>
/// T-AGREE (Task T3.01d; LLD-2.11 "Tests", HLD-6.15 test 6; LD-31): loads the SPA catalogue
/// <c>src/frontend/src/app/core/i18n/messages/en.json</c> from the repository; each <c>mirror.&lt;server key&gt;</c> entry
/// equals the neutral Api <c>ErrorMessages</c> value of the same key, character for character. Passes over whatever
/// <c>mirror</c> entries exist (none is required).
/// </summary>
public sealed class SpaMirrorAgreementTests
{
    [Fact]
    public void Every_mirror_entry_equals_the_server_English()
    {
        var server = TextResources.Neutral(TextResources.ErrorMessages);
        var problems = new List<string>();

        foreach (var (key, value) in MirrorEntries())
        {
            if (!server.TryGetValue(key, out var english))
            {
                problems.Add($"mirror.{key} has no ErrorMessages entry.");
            }
            else if (!string.Equals(english, value, StringComparison.Ordinal))
            {
                problems.Add($"mirror.{key} is '{value}', the server text is '{english}'.");
            }
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void The_mirror_section_holds_only_strings()
    {
        var catalogue = Catalogue();
        if (catalogue["mirror"] is not { } mirror)
        {
            return;
        }

        var section = Assert.IsType<JsonObject>(mirror);
        Assert.All(section, entry => Assert.Equal(JsonValueKind.String, entry.Value?.GetValueKind()));
    }

    private static IEnumerable<(string Key, string Value)> MirrorEntries() =>
        Catalogue()["mirror"] is JsonObject mirror
            ? mirror.Select(entry => (entry.Key, entry.Value?.GetValueKind() == JsonValueKind.String ? entry.Value.GetValue<string>() : string.Empty))
            : [];

    private static JsonObject Catalogue()
    {
        var path = Path.Combine(TestSupport.RepositoryRoot(), "src", "frontend", "src", "app", "core", "i18n", "messages", "en.json");
        Assert.True(File.Exists(path), $"The SPA catalogue was not found at {path}.");

        return Assert.IsType<JsonObject>(JsonNode.Parse(File.ReadAllText(path)));
    }
}
