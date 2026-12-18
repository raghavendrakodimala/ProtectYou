using ProtectYou.Api.Common;
using ProtectYou.Api.Common.Text;
using ProtectYou.Infrastructure.Configuration;
using ProtectYou.Infrastructure.Text;

namespace ProtectYou.Api.IntegrationTests.Unit.Text;

/// <summary>
/// T-ORPH (Task T3.01d; LLD-2.11 "Tests", HLD-6.15 test 2): every key in each neutral server resource set present is
/// reachable from a catalogue entry (<c>DomainErrors</c>, <c>ApiErrors</c>), a key class (<c>StartupMessageKeys</c>,
/// <c>ConfigurationMessageKeys</c>), a <c>LetterTemplates.Catalogue</c> key × part (T3.08a), a <c>Value.*</c> of a used enum, a <c>ValidationRules</c> token or field override,
/// or a configured code of the committed <c>appsettings.json</c>.
/// </summary>
public sealed class ResourceOrphanTests
{
    [Fact]
    public void Every_ErrorMessages_key_is_reachable()
    {
        var reachable = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in TextResources.ErrorCatalogue())
        {
            reachable.Add(TextResources.DetailKey(entry));
            if (!entry.DisplayOnly)
            {
                reachable.Add(entry.Code + ".Title");
            }
        }

        foreach (var type in ResourceCompletenessTests.EnumArgumentTypes)
        {
            reachable.UnionWith(Enum.GetNames(type).Select(name => $"Value.{type.Name}.{name}"));
        }

        reachable.UnionWith(ValidationRules.All.Select(rule => $"VALIDATION_FAILED.Field.{rule}"));
        reachable.UnionWith(ValidationRules.FieldOverrides.Select(o => $"VALIDATION_FAILED.Field.{o.Field}.{o.Rule}"));

        AssertNoOrphans(TextResources.ErrorMessages.BaseName, TextResources.Neutral(TextResources.ErrorMessages).Keys, reachable);
    }

    [Fact]
    public void Every_StartupMessages_key_is_reachable() =>
        AssertNoOrphans(
            StartupText.ResourceBaseName,
            TextResources.Neutral(TextResources.StartupMessages).Keys,
            StartupMessageKeys.ArgumentNames.Keys.ToHashSet(StringComparer.Ordinal));

    [Fact]
    public void Every_DisplayText_key_is_reachable() =>
        AssertNoOrphans(
            ApiText.DisplayTextBaseName,
            TextResources.Neutral(TextResources.DisplayText).Keys,
            DisplayTextKeys.ArgumentNames.Keys.ToHashSet(StringComparer.Ordinal));

    [Fact]
    public void Every_ConfigurationMessages_key_is_reachable() =>
        AssertNoOrphans(
            ConfigurationText.ResourceBaseName,
            TextResources.Neutral(TextResources.ConfigurationMessages).Keys,
            ConfigurationMessageKeys.ArgumentNames.Keys.ToHashSet(StringComparer.Ordinal));

    [Fact]
    public void Every_ReferenceLabels_key_belongs_to_a_configured_code() =>
        AssertNoOrphans(
            TextResources.ReferenceLabels.BaseName,
            TextResources.Neutral(TextResources.ReferenceLabels).Keys,
            TextResources.ConfiguredLabelKeys());

    [Fact]
    public void Every_LetterTemplates_key_is_a_catalogue_key_and_part() =>
        AssertNoOrphans(
            TextResources.LetterTemplates.BaseName,
            TextResources.Neutral(TextResources.LetterTemplates).Keys,
            TextResources.LetterKeys().Select(k => k.Key).ToHashSet(StringComparer.Ordinal));

    [Fact]
    public void Every_family_present_is_covered_by_an_orphan_check()
    {
        string[] checkedFamilies =
        [
            ApiText.ErrorMessagesBaseName,
            ApiText.DisplayTextBaseName,
            StartupText.ResourceBaseName,
            ConfigurationText.ResourceBaseName,
            TextResources.ReferenceLabels.BaseName,
            TextResources.LetterTemplates.BaseName,
        ];

        Assert.Equal(
            checkedFamilies.Order(StringComparer.Ordinal),
            TextResources.AllFamilies.Select(f => f.BaseName).Order(StringComparer.Ordinal));
        Assert.Equal(InfrastructureResources.All.Count + 3, TextResources.AllFamilies.Count);
    }

    private static void AssertNoOrphans(string family, IEnumerable<string> keys, IReadOnlySet<string> reachable)
    {
        var orphans = keys.Where(k => !reachable.Contains(k)).Order(StringComparer.Ordinal).ToList();

        Assert.True(orphans.Count == 0, $"{family} has unreachable keys: {string.Join(", ", orphans)}.");
    }
}
