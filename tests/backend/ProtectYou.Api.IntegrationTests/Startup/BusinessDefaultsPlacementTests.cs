using System.Collections;
using System.Globalization;
using System.Resources;
using System.Text.Json;
using System.Text.Json.Nodes;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Text;

namespace ProtectYou.Api.IntegrationTests.Startup;

/// <summary>
/// T-VN01 (Task T3.01b; VN-01 as reworded for H52; LD-27; LLD-4 r7 note; LLD-2.11 "Configured-code labels"): the
/// committed <c>BusinessDefaults</c> section holds every [DR] §5 value as a code or value and no label key; every
/// display label of a configured code is in <c>ReferenceLabels.resx</c>, with the English of record of LLD-2.9.
/// Reads files and resources only: no host, no database, no port.
/// </summary>
public sealed class BusinessDefaultsPlacementTests
{
    private static readonly JsonDocumentOptions JsonOptions = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <summary>The English of record (LLD-2.9; TA-H16), one entry per code configured in the committed file.</summary>
    private static readonly Dictionary<string, string> EnglishOfRecord = new(StringComparer.Ordinal)
    {
        ["DeclineReason.NotCovered"] = "Not covered by your policy",
        ["DeclineReason.OutsidePolicyPeriod"] = "Loss outside the policy period",
        ["DeclineReason.Excluded"] = "Excluded under your policy",
        ["DeclineReason.BelowExcess"] = "Loss is within your policy excess",
        ["DeclineReason.InformationNotProvided"] = "Information not provided",
        ["DeclineReason.Other"] = "Other reason",
        ["DocumentType.Photo"] = "Photo",
        ["DocumentType.RepairEstimate"] = "Repair Estimate",
        ["DocumentType.Invoice"] = "Invoice",
        ["DocumentType.PoliceIncidentReport"] = "Police/Incident Report",
        ["DocumentType.ProofOfOwnership"] = "Proof of Ownership",
        ["DocumentType.Correspondence"] = "Correspondence",
        ["DocumentType.Other"] = "Other",
        ["Market.UK.ComplaintsBody"] = "If you are unhappy with our decision, you may be able to refer your complaint to the Financial Ombudsman Service.",
        ["Market.IE.ComplaintsBody"] = "If you are unhappy with our decision, you may be able to refer your complaint to the Financial Services and Pensions Ombudsman.",
        ["Market.FR.ComplaintsBody"] = "If you are unhappy with our decision, you may be able to refer your complaint to the Médiateur de l'Assurance.",
        ["Market.IN.ComplaintsBody"] = "If you are unhappy with our decision, you may be able to refer your complaint to the Insurance Ombudsman.",
        ["Market.AU.ComplaintsBody"] = "If you are unhappy with our decision, you may be able to refer your complaint to the Australian Financial Complaints Authority (AFCA).",
        ["Market.US.ComplaintsBody"] = "If you are unhappy with our decision, you may be able to contact your state insurance department.",
        ["ReferenceDateRule.Utc"] = "UTC calendar date",
    };

    [Fact]
    public void The_section_holds_every_DR5_value_as_a_code_or_value()
    {
        var section = CommittedSection();

        Assert.Equal(
            ["GBP:2", "EUR:2", "INR:2", "AUD:2", "USD:2"],
            section["Currencies"]!.AsArray().Select(c => $"{(string?)c!["Code"]}:{(int)c["MinorUnits"]!}"));
        Assert.Equal(
            ["UK:GBP:Utc:48:48", "IE:EUR:Utc:48:48", "FR:EUR:Utc:48:48", "AU:AUD:Utc:48:48", "US:USD:Utc:48:48", "IN:INR:Utc:48:48"],
            section["Markets"]!.AsArray().Select(m =>
                $"{(string?)m!["Code"]}:{(string?)m["Currency"]}:{(string?)m["ReferenceDateRule"]}:{(int)m["PickUpOverdueHours"]!}:{(int)m["PaymentNeedsActionHours"]!}"));
        Assert.Equal((10, 1000), Range(section["Reason"]!));
        Assert.Equal((1, 4000), Range(section["NoteText"]!));
        Assert.Equal((1, 4000), Range(section["MessageText"]!));
        Assert.Equal(
            ["NotCovered::False", "OutsidePolicyPeriod::True", "Excluded::False", "BelowExcess::False", "InformationNotProvided:IN:False", "Other::False"],
            section["DeclineReasons"]!.AsArray().Select(r =>
                $"{(string?)r!["Code"]}:{string.Join(',', r["ExcludedMarkets"]!.AsArray().Select(x => (string?)x))}:{(bool)r["RequiresCoverageAlert"]!}"));
        Assert.Equal(
            ["Photo", "RepairEstimate", "Invoice", "PoliceIncidentReport", "ProofOfOwnership", "Correspondence", "Other"],
            Strings(section["DocumentTypes"]!));
        Assert.Equal(["Pdf", "Jpeg", "Png"], Strings(section["AllowedFileKinds"]!));
        Assert.Equal(10_485_760, (long)section["MaxDocumentBytes"]!);
        Assert.Equal(3, (int)section["MaxDocumentsPerMessage"]!);
        Assert.Equal(["Approved", "Declined", "PaymentConfirmed"], Strings(section["NotificationTriggers"]!));
        Assert.Equal(30, (int)section["InSettlementDays"]!);
        Assert.Equal(50000m, (decimal)section["InMotorSurveyorThreshold"]!["Amount"]!);
        Assert.Equal("INR", (string?)section["InMotorSurveyorThreshold"]!["Currency"]);
    }

    [Fact]
    public void The_section_holds_no_label_key_and_no_display_text()
    {
        var names = new List<string>();
        var values = new List<string>();
        Walk(CommittedSection(), names, values);

        Assert.DoesNotContain(names, n => n.Contains("Label", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(names, n => n.Contains("ComplaintsBody", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(names, n => n.Contains("Name", StringComparison.OrdinalIgnoreCase));

        // Codes and values only: no string value has a space (display text), and none is a label of record.
        Assert.All(values, v => Assert.DoesNotContain(' ', v));
        Assert.All(values, v => Assert.DoesNotContain(v, EnglishOfRecord.Values.Where(l => l.Contains(' ', StringComparison.Ordinal))));
    }

    [Fact]
    public void Every_configured_code_has_its_label_in_the_resources_and_no_other_entry_exists()
    {
        var section = CommittedSection();
        var expectedKeys = section["DeclineReasons"]!.AsArray().Select(r => $"DeclineReason.{(string?)r!["Code"]}")
            .Concat(Strings(section["DocumentTypes"]!).Select(c => $"DocumentType.{c}"))
            .Concat(section["Markets"]!.AsArray().Select(m => $"Market.{(string?)m!["Code"]}.ComplaintsBody"))
            .Concat(section["Markets"]!.AsArray().Select(m => $"ReferenceDateRule.{(string?)m!["ReferenceDateRule"]}").Distinct(StringComparer.Ordinal))
            .ToList();

        var entries = NeutralEntries();

        Assert.Equal(20, expectedKeys.Count);
        Assert.Equal(expectedKeys.Order(StringComparer.Ordinal), entries.Keys.Order(StringComparer.Ordinal));
        Assert.All(entries.Values, v => Assert.False(string.IsNullOrWhiteSpace(v)));
    }

    [Fact]
    public void The_labels_are_exactly_the_english_of_record()
    {
        var entries = NeutralEntries();

        Assert.Equal(EnglishOfRecord.Keys.Order(StringComparer.Ordinal), entries.Keys.Order(StringComparer.Ordinal));
        foreach (var (key, english) in EnglishOfRecord)
        {
            Assert.Equal(english, entries[key]);
        }
    }

    [Fact]
    public void Labels_are_served_through_ReferenceLabels_with_fallback_to_the_neutral_english()
    {
        var labels = new ReferenceLabels();

        foreach (var culture in new[] { CultureInfo.GetCultureInfo("en"), CultureInfo.InvariantCulture, CultureInfo.GetCultureInfo("fr-FR") })
        {
            Assert.Equal("Excluded under your policy", labels.Get(ReferenceLabelKind.DeclineReason, "Excluded", culture));
            Assert.Equal("Police/Incident Report", labels.Get(ReferenceLabelKind.DocumentType, "PoliceIncidentReport", culture));
            Assert.Equal(EnglishOfRecord["Market.IE.ComplaintsBody"], labels.Get(ReferenceLabelKind.MarketComplaintsBody, "IE", culture));
            Assert.Equal("UTC calendar date", labels.Get(ReferenceLabelKind.ReferenceDateRule, "Utc", culture));
        }

        Assert.Throws<InvalidOperationException>(() => labels.Get(ReferenceLabelKind.DeclineReason, "excluded", CultureInfo.GetCultureInfo("en")));
        Assert.Throws<InvalidOperationException>(() => labels.Get(ReferenceLabelKind.MarketComplaintsBody, "NZ", CultureInfo.GetCultureInfo("en")));
    }

    [Fact]
    public void The_family_is_listed_for_the_supported_languages_check()
    {
        Assert.Contains(InfrastructureResources.All, r => r.BaseName == "ProtectYou.Infrastructure.Resources.ReferenceLabels");
    }

    // ---- Helpers ----------------------------------------------------------------------------------------------------

    private static (int Min, int Max) Range(JsonNode node) => ((int)node["Min"]!, (int)node["Max"]!);

    private static List<string?> Strings(JsonNode node) => [.. node.AsArray().Select(x => (string?)x)];

    private static void Walk(JsonNode? node, List<string> names, List<string> values)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var (name, child) in obj)
                {
                    names.Add(name);
                    Walk(child, names, values);
                }

                break;
            case JsonArray array:
                foreach (var child in array)
                {
                    Walk(child, names, values);
                }

                break;
            case JsonValue value when value.GetValueKind() == JsonValueKind.String:
                values.Add(value.GetValue<string>());
                break;
        }
    }

    private static Dictionary<string, string> NeutralEntries()
    {
        var resources = InfrastructureResources.All.Single(r => r.BaseName == "ProtectYou.Infrastructure.Resources.ReferenceLabels");
        var set = resources.GetResourceSet(CultureInfo.InvariantCulture, createIfNotExists: true, tryParents: false);
        Assert.NotNull(set);

        var entries = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (DictionaryEntry entry in set)
        {
            entries.Add((string)entry.Key, Assert.IsType<string>(entry.Value));
        }

        return entries;
    }

    private static JsonObject CommittedSection() =>
        JsonNode.Parse(
            File.ReadAllText(Path.Combine(TestSupport.RepositoryRoot(), "src", "backend", "ProtectYou.Api", "appsettings.json")),
            documentOptions: JsonOptions)!["BusinessDefaults"]!.AsObject();
}
