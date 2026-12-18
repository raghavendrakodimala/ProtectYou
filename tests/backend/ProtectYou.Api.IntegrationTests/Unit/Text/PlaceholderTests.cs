using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using ProtectYou.Api.Common;
using ProtectYou.Api.Common.Text;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Configuration;
using ProtectYou.Infrastructure.Text.Formatting;

namespace ProtectYou.Api.IntegrationTests.Unit.Text;

/// <summary>
/// T-PH (Task T3.01d; LLD-2.11 "Tests", HLD-6.15 test 3): for every entry of every server family present, the
/// placeholder names parsed by <see cref="TemplateFormatter"/> equal the argument names of its descriptor (errors,
/// start-up, configuration; letters across their parts, T3.08a; titles, value names, field messages and reference
/// labels take none); braces are well formed; no value holds markup or an entity. Also the run-time side of a broken entry: <see cref="ApiText"/> logs
/// <c>PipelineLog.TextResourceMissing</c> (1004, <c>Error</c>) with key, code and placeholder names only and returns
/// the <c>INTERNAL_ERROR</c> texts, never a raw key (LLD-2.11 "Resolution, fallback and logging").
/// </summary>
public sealed partial class PlaceholderTests
{
    private static readonly ProblemText InternalError = new("Unexpected error", "Something went wrong. Try again.");

    [Fact]
    public void ErrorMessages_placeholders_equal_the_descriptor_argument_names()
    {
        var entries = TextResources.Neutral(TextResources.ErrorMessages);
        var expected = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var entry in TextResources.ErrorCatalogue())
        {
            expected[TextResources.DetailKey(entry)] = entry.ArgNames;
        }

        foreach (var (key, value) in entries)
        {
            // Titles, value names and validation field messages take no argument.
            AssertPlaceholders(key, value, expected.GetValueOrDefault(key) ?? []);
        }
    }

    [Fact]
    public void StartupMessages_placeholders_equal_the_key_class_argument_names()
    {
        var entries = TextResources.Neutral(TextResources.StartupMessages);

        foreach (var (key, value) in entries)
        {
            Assert.True(StartupMessageKeys.ArgumentNames.TryGetValue(key, out var arguments), key);
            AssertPlaceholders(key, value, arguments);
        }
    }

    [Fact]
    public void DisplayText_placeholders_equal_the_key_class_argument_names()
    {
        var entries = TextResources.Neutral(TextResources.DisplayText);

        foreach (var (key, value) in entries)
        {
            Assert.True(DisplayTextKeys.ArgumentNames.TryGetValue(key, out var arguments), key);
            AssertPlaceholders(key, value, arguments);
        }
    }

    [Fact]
    public void ConfigurationMessages_placeholders_equal_the_key_class_argument_names()
    {
        var entries = TextResources.Neutral(TextResources.ConfigurationMessages);

        foreach (var (key, value) in entries)
        {
            Assert.True(ConfigurationMessageKeys.ArgumentNames.TryGetValue(key, out var arguments), key);
            AssertPlaceholders(key, value, arguments);
        }
    }

    [Fact]
    public void ReferenceLabels_take_no_placeholders()
    {
        foreach (var (key, value) in TextResources.Neutral(TextResources.ReferenceLabels))
        {
            AssertPlaceholders(key, value, []);
        }
    }

    /// <summary>
    /// Letters (T3.08a): a subject uses only some of the body's arguments, so each part's placeholders are a subset of the
    /// catalogue entry's argument names and the parts together use every one of them (the renderer's rule).
    /// </summary>
    [Fact]
    public void LetterTemplates_placeholders_equal_the_catalogue_argument_names_across_parts()
    {
        var entries = TextResources.Neutral(TextResources.LetterTemplates);

        foreach (var group in TextResources.LetterKeys().GroupBy(k => k.Entry.Key))
        {
            var arguments = group.First().Entry.ArgNames;
            var used = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (key, _) in group)
            {
                Assert.True(entries.TryGetValue(key, out var value), key);
                var placeholders = TemplateFormatter.Placeholders(value);
                Assert.All(placeholders, p => Assert.Contains(p, arguments));
                used.UnionWith(placeholders);
            }

            AssertPlaceholders(group.Key.ToString(), string.Join(" ", used.Select(u => "{" + u + "}")), arguments);
        }
    }

    [Fact]
    public void No_entry_of_any_family_contains_markup_or_entities()
    {
        foreach (var family in TextResources.AllFamilies)
        {
            foreach (var (key, value) in TextResources.Neutral(family))
            {
                Assert.False(Markup().IsMatch(value), $"{family.BaseName} '{key}' contains markup or an entity.");
            }
        }
    }

    [Theory]
    [InlineData("A {b")]
    [InlineData("A } b")]
    [InlineData("A {} b")]
    [InlineData("A {1x} b")]
    [InlineData("A {at:week} b")]
    public void A_malformed_template_is_detected(string template) =>
        Assert.Throws<TemplateFormatException>(() => TemplateFormatter.Placeholders(template));

    // ---- Run-time fallback (ApiText) -----------------------------------------------------------------------

    [Fact]
    public void A_missing_entry_logs_an_error_and_returns_the_INTERNAL_ERROR_texts()
    {
        var (text, log) = TextResources.CreateApiText();
        var error = new DomainError(
            "NO_SUCH_CODE",
            null,
            [MessageArg.Text("secretName", "Priya Fernsby")],
            new Dictionary<string, object>());

        var problem = text.Problem(error, CultureInfo.GetCultureInfo("fr-FR"));

        Assert.Equal(InternalError, problem);
        var entry = Assert.Single(log.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Equal(1004, entry.EventId.Id);
        Assert.Equal("NO_SUCH_CODE.Title", Value(entry.State, "Key"));
        Assert.Equal("NO_SUCH_CODE", Value(entry.State, "Code"));
        Assert.DoesNotContain("Priya", entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_missing_variant_logs_the_detail_key_with_placeholder_names_only()
    {
        var (text, log) = TextResources.CreateApiText();
        var error = new DomainError(
            "CLAIM_NOT_FOUND",
            "NoSuchVariant",
            [MessageArg.Text("claimNumber", "SIM-0042")],
            new Dictionary<string, object>());

        Assert.Equal(InternalError, text.Problem(error, null));

        var entry = Assert.Single(log.Entries);
        Assert.Equal("CLAIM_NOT_FOUND.Detail.NoSuchVariant", Value(entry.State, "Key"));
        Assert.Equal("claimNumber", Value(entry.State, "Placeholders"));
        Assert.DoesNotContain("SIM-0042", entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_fill_failure_logs_an_error_and_returns_the_INTERNAL_ERROR_texts()
    {
        var (text, log) = TextResources.CreateApiText();

        // NOT_ASSIGNEE needs an assignee; a wrong argument name cannot fill the template.
        var error = new DomainError("NOT_ASSIGNEE", null, [MessageArg.Text("who", "Adjuster A")], new Dictionary<string, object>());

        var problem = text.Problem(error, CultureInfo.GetCultureInfo("en"));

        Assert.Equal(InternalError, problem);
        var entry = Assert.Single(log.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Equal(1004, entry.EventId.Id);
        Assert.Equal("NOT_ASSIGNEE.Detail", Value(entry.State, "Key"));
        Assert.Equal("NOT_ASSIGNEE", Value(entry.State, "Code"));
        Assert.Equal("who", Value(entry.State, "Placeholders"));
        Assert.DoesNotContain("Adjuster A", entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_missing_value_name_is_a_fill_failure()
    {
        var (text, log) = TextResources.CreateApiText();
        var error = new DomainError(
            "INVALID_TRANSITION",
            null,
            [MessageArg.Enum("status", DayOfWeek.Monday)],
            new Dictionary<string, object>());

        Assert.Equal(InternalError, text.Problem(error, null));
        Assert.Equal("INVALID_TRANSITION.Detail", Value(Assert.Single(log.Entries).State, "Key"));
    }

    [Fact]
    public void Format_fills_any_entry_and_falls_back_to_the_INTERNAL_ERROR_detail()
    {
        var (text, log) = TextResources.CreateApiText();

        Assert.Equal(
            "Attach up to 3 documents per message.",
            text.Format("MESSAGE_DOCUMENT_LIMIT_EXCEEDED.Detail", "MESSAGE_DOCUMENT_LIMIT_EXCEEDED", null, MessageArg.Number("maxDocuments", 3)));
        Assert.Equal(
            "Indemnity can be paid only on an approved claim. Approve the claim again to retry.",
            text.Format("RETRY_INDEMNITY_NOT_APPROVED.Detail", DomainErrors.RetryIndemnityNotApprovedCode, CultureInfo.GetCultureInfo("de")));
        Assert.Empty(log.Entries);

        Assert.Equal(InternalError.Detail, text.Format("NOPE.Detail", "NOPE", null));
        Assert.Equal(1004, Assert.Single(log.Entries).EventId.Id);
    }

    [Fact]
    public void A_display_only_code_is_never_a_problem()
    {
        var (text, log) = TextResources.CreateApiText();
        var error = new DomainError(DomainErrors.RetryIndemnityNotApprovedCode, null, [], new Dictionary<string, object>());

        Assert.Equal(InternalError, text.Problem(error, null));
        Assert.Single(log.Entries);
    }

    private static void AssertPlaceholders(string key, string value, IReadOnlyList<string> arguments)
    {
        IReadOnlyList<string> placeholders;
        try
        {
            placeholders = TemplateFormatter.Placeholders(value);
        }
        catch (TemplateFormatException ex)
        {
            Assert.Fail($"'{key}' is malformed: {ex.Message}");
            return;
        }

        Assert.True(
            placeholders.Order(StringComparer.Ordinal).SequenceEqual(arguments.Order(StringComparer.Ordinal), StringComparer.Ordinal),
            $"'{key}': placeholders [{string.Join(", ", placeholders)}] differ from arguments [{string.Join(", ", arguments)}].");
    }

    private static string? Value(IReadOnlyList<KeyValuePair<string, object?>> state, string name) =>
        state.Single(kv => kv.Key == name).Value?.ToString();

    /// <summary>A <c>&lt;</c> followed by a letter or <c>/</c>, or an <c>&amp;</c> entity (T-PH).</summary>
    [GeneratedRegex(@"<[A-Za-z/]|&(#[0-9]+|#x[0-9A-Fa-f]+|[A-Za-z][A-Za-z0-9]*);")]
    private static partial Regex Markup();
}
