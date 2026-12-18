using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Resources;
using System.Text.RegularExpressions;
using ProtectYou.Api.Common.Text;
using ProtectYou.Infrastructure.Text.Formatting;

namespace ProtectYou.Api.IntegrationTests.Unit.Text;

/// <summary>
/// Start-up resource family (Task T0.06a; LLD-2.11 "Start-up and operator texts" and "How tests open the resource
/// sets"): early T-COMP and T-PH for <c>StartupMessages.resx</c>, plus the lookup rules of <see cref="StartupText"/>
/// (R7.1-6). The resources are opened by base name because the marker class is internal (R7.1-9).
/// </summary>
public sealed partial class StartupResourceTests
{
    private static readonly ResourceManager Startup = new(StartupText.ResourceBaseName, typeof(StartupText).Assembly);

    private static Dictionary<string, string> NeutralEntries()
    {
        var set = Startup.GetResourceSet(CultureInfo.InvariantCulture, createIfNotExists: true, tryParents: false);
        Assert.NotNull(set);

        var entries = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (DictionaryEntry entry in set)
        {
            entries.Add((string)entry.Key, Assert.IsType<string>(entry.Value));
        }

        return entries;
    }

    // ---- T-COMP (start-up family) -------------------------------------------------------------------------

    [Fact]
    public void Every_key_constant_is_declared_with_its_argument_names()
    {
        var constants = typeof(StartupMessageKeys)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal(constants, StartupMessageKeys.ArgumentNames.Keys.Order(StringComparer.Ordinal).ToList());
    }

    [Fact]
    public void Every_key_exists_in_the_neutral_resources_and_is_not_blank()
    {
        var entries = NeutralEntries();

        foreach (var key in StartupMessageKeys.ArgumentNames.Keys)
        {
            Assert.True(entries.TryGetValue(key, out var value), $"'{key}' is missing from {StartupText.ResourceBaseName}.");
            Assert.False(string.IsNullOrWhiteSpace(value), $"'{key}' is blank.");
        }
    }

    // ---- T-PH (start-up family) ---------------------------------------------------------------------------

    [Fact]
    public void Placeholders_equal_the_declared_argument_names()
    {
        var entries = NeutralEntries();

        foreach (var (key, arguments) in StartupMessageKeys.ArgumentNames)
        {
            var placeholders = TemplateFormatter.Placeholders(entries[key]);

            Assert.True(
                placeholders.Order(StringComparer.Ordinal).SequenceEqual(arguments.Order(StringComparer.Ordinal), StringComparer.Ordinal),
                $"'{key}': placeholders [{string.Join(", ", placeholders)}] differ from arguments [{string.Join(", ", arguments)}].");
        }
    }

    [Fact]
    public void No_entry_contains_markup_or_entities()
    {
        foreach (var (key, value) in NeutralEntries())
        {
            Assert.False(Markup().IsMatch(value), $"'{key}' contains markup or an entity.");
        }
    }

    // ---- StartupText ---------------------------------------------------------------------------------------

    [Fact]
    public void Lookups_use_the_neutral_resources_whatever_the_process_culture()
    {
        var expected = NeutralEntries()[StartupMessageKeys.DemoPasswordMissing];
        var saved = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fr-FR");

            Assert.Equal(expected, StartupText.Get(StartupMessageKeys.DemoPasswordMissing));
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = saved;
        }
    }

    [Fact]
    public void A_missing_key_is_a_programming_error()
    {
        Assert.Throws<InvalidOperationException>(() => StartupText.Get("Startup.DoesNotExist"));
    }

    [Theory]
    [InlineData(new string[0], "")]
    [InlineData(new[] { "Development" }, "Development")]
    [InlineData(new[] { "Development", "Demo" }, "Development or Demo")]
    [InlineData(new[] { "A", "B", "C" }, "A, B or C")]
    public void JoinOr_puts_the_last_separator_before_the_last_item(string[] items, string expected) =>
        Assert.Equal(expected, StartupText.JoinOr(items));

    [Fact]
    public void Join_uses_the_list_separator() =>
        Assert.Equal("http://0.0.0.0:5080, http://*:5081", StartupText.Join(["http://0.0.0.0:5080", "http://*:5081"]));

    // ---- T-WORD: the filled English is identical to the T0.05 / T0.06 literals ----------------------------

    [Fact]
    public void Filled_texts_are_the_English_of_record()
    {
        Assert.Equal(
            "Start-up refused: the environment 'Production' is not allowed. ProtectYou starts only as Development or Demo. Set ASPNETCORE_ENVIRONMENT explicitly (for example $env:ASPNETCORE_ENVIRONMENT='Development') and run with --no-launch-profile.",
            StartupText.Format(StartupMessageKeys.EnvironmentRefused, ("environment", "Production"), ("allowedEnvironments", "Development or Demo")));
        Assert.Equal(
            "Start-up refused: the host is bound to non-loopback address(es) http://0.0.0.0:5080, http://*:5081. ProtectYou listens on the loopback interface only (localhost, 127.0.0.1, [::1]); set Kestrel:Endpoints:Http:Url to http://localhost:5080 and run with --no-launch-profile.",
            StartupText.Format(StartupMessageKeys.NonLoopbackBinding, ("addresses", "http://0.0.0.0:5080, http://*:5081")));
        Assert.Equal(
            "ConnectionStrings:Workbench is not set. Store it with dotnet user-secrets or the ConnectionStrings__Workbench environment variable; there is no built-in default.",
            StartupText.Get(StartupMessageKeys.ConnectionStringMissing));
        Assert.Equal(
            "ConnectionStrings:Workbench must be a valid connection string that does not set Include Error Detail.",
            StartupText.Get(StartupMessageKeys.ConnectionStringInvalid));
        Assert.Equal(
            "Demo:Password is not set. Store it with dotnet user-secrets or the Demo__Password environment variable; there is no built-in default.",
            StartupText.Get(StartupMessageKeys.DemoPasswordMissing));
    }

    /// <summary>A <c>&lt;</c> followed by a letter or <c>/</c>, or an <c>&amp;</c> entity (T-PH).</summary>
    [GeneratedRegex(@"<[A-Za-z/]|&(#[0-9]+|#x[0-9A-Fa-f]+|[A-Za-z][A-Za-z0-9]*);")]
    private static partial Regex Markup();
}
