using System.Globalization;
using System.Resources;
using Microsoft.Extensions.Logging;
using ProtectYou.Application.Common;
using ProtectYou.Application.Communications;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Logging;
using ProtectYou.Infrastructure.Text.Formatting;
using LetterTemplatesResources = ProtectYou.Infrastructure.Resources.LetterTemplates;

namespace ProtectYou.Infrastructure.Text;

/// <summary>
/// The letter wording (LLD-2.9 "Content rules and wording are split" step 3; LLD-2.11; LD-24, LD-25; H52, HLD-6.15):
/// reads <c>&lt;TemplateKey&gt;.Subject</c> and <c>&lt;TemplateKey&gt;.Body</c> from the <c>LetterTemplates</c> family in
/// the <b>default</b> language and fills each with <see cref="TemplateFormatter"/> in one pass; <c>Label</c> arguments
/// are resolved through <see cref="ReferenceLabels"/> in the default language (<see cref="LetterTextValueContext"/>).
/// </summary>
/// <remarks>
/// <para>
/// Strict over the whole letter: every placeholder of either part needs an argument, and every argument of the draft must
/// be used by a placeholder of at least one part (a subject uses only some of the body's arguments, so each part is
/// filled with the arguments it names). A missing entry, a malformed template, a placeholder with no argument, an unused
/// argument or a missing reference label throws <see cref="LetterRenderException"/>, whose message holds keys and
/// placeholder names only (R7.2-2, HLD-6.11).
/// </para>
/// <para>
/// Immediately before it throws, the renderer logs <see cref="LetterLog.LetterRenderFailed"/> (5000, <c>Warning</c>) with
/// the template key, the recipient type and the failing key or placeholder names, never text (R1-11): Application, which
/// turns the failure into <c>NotificationFailed</c>, cannot log (T0.04). Values are inserted once and never re-scanned,
/// so a customer explanation containing <c>{assignee}</c> is output literally (T-INJ). Stateless; a singleton.
/// </para>
/// </remarks>
public sealed class ResxLetterRenderer : ILetterRenderer
{
    private const string SubjectPart = "Subject";
    private const string BodyPart = "Body";

    private readonly ResourceManager resources;
    private readonly TextLanguages languages;
    private readonly LetterTextValueContext context;
    private readonly ILogger<ResxLetterRenderer> logger;

    /// <summary>Creates the renderer over <c>LetterTemplates.resx</c>.</summary>
    /// <param name="defaults">The business defaults (currency minor units).</param>
    /// <param name="labels">The configured-code labels.</param>
    /// <param name="languages">The checked languages (the default language).</param>
    /// <param name="logger">The logger for <see cref="LetterLog.LetterRenderFailed"/>.</param>
    public ResxLetterRenderer(IBusinessDefaults defaults, ReferenceLabels labels, TextLanguages languages, ILogger<ResxLetterRenderer> logger)
        : this(new ResourceManager(typeof(LetterTemplatesResources)), defaults, labels, languages, logger)
    {
    }

    /// <summary>Creates the renderer over another resource manager (tests of a missing or broken entry).</summary>
    internal ResxLetterRenderer(
        ResourceManager resources,
        IBusinessDefaults defaults,
        ReferenceLabels labels,
        TextLanguages languages,
        ILogger<ResxLetterRenderer> logger)
    {
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(languages);
        ArgumentNullException.ThrowIfNull(logger);

        this.resources = resources;
        this.languages = languages;
        context = new LetterTextValueContext(defaults, labels, languages);
        this.logger = logger;
    }

    /// <inheritdoc />
    /// <exception cref="LetterRenderException">The letter cannot be rendered (keys and placeholder names in the message).</exception>
    public RenderedLetter Render(LetterDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);

        var subject = Read(draft, SubjectPart);
        var body = Read(draft, BodyPart);

        var argNames = draft.Args.Select(static a => a.Name).ToHashSet(StringComparer.Ordinal);
        var used = new HashSet<string>(subject.Placeholders, StringComparer.Ordinal);
        used.UnionWith(body.Placeholders);

        var missing = used.Where(n => !argNames.Contains(n)).Order(StringComparer.Ordinal).ToList();
        if (missing.Count > 0)
        {
            var names = string.Join(", ", missing);
            throw Fail(draft, names, $"Letter template '{draft.TemplateKey}': placeholder(s) {names} have no argument.", null);
        }

        var unused = argNames.Where(n => !used.Contains(n)).Order(StringComparer.Ordinal).ToList();
        if (unused.Count > 0)
        {
            var names = string.Join(", ", unused);
            throw Fail(draft, names, $"Letter template '{draft.TemplateKey}': argument(s) {names} not used by any placeholder.", null);
        }

        return new RenderedLetter(Fill(draft, subject), Fill(draft, body));
    }

    private static string Key(LetterTemplateKey templateKey, string part) =>
        string.Create(CultureInfo.InvariantCulture, $"{templateKey}.{part}");

    /// <summary>Reads one part in the default language and parses its placeholders.</summary>
    private Part Read(LetterDraft draft, string part)
    {
        var key = Key(draft.TemplateKey, part);
        var template = resources.GetString(key, languages.Default);
        if (string.IsNullOrEmpty(template))
        {
            throw Fail(draft, key, $"Letter template entry '{key}' is missing.", null);
        }

        try
        {
            return new Part(key, template, TemplateFormatter.Placeholders(template));
        }
        catch (TemplateFormatException ex)
        {
            throw Fail(draft, key, $"Letter template entry '{key}' is malformed.", ex);
        }
    }

    /// <summary>Fills one part with the arguments its placeholders name, in one pass.</summary>
    private string Fill(LetterDraft draft, Part part)
    {
        var names = part.Placeholders.ToHashSet(StringComparer.Ordinal);
        List<MessageArg> args = [.. draft.Args.Where(a => names.Contains(a.Name))];
        try
        {
            return TemplateFormatter.Fill(part.Key, part.Template, args, context);
        }
        catch (LetterRenderException ex)
        {
            var failing = ex.Failing ?? part.Key;
            throw Fail(draft, failing, $"Letter template entry '{part.Key}' could not be filled: '{failing}' is missing.", ex);
        }
        catch (Exception ex)
        {
            // A repeated argument name, an unknown currency or any other fill failure; the message names the key only.
            throw Fail(draft, part.Key, $"Letter template entry '{part.Key}' could not be filled.", ex);
        }
    }

    /// <summary>Logs <see cref="LetterLog.LetterRenderFailed"/>, then returns the exception for the caller to throw (R1-11).</summary>
    private LetterRenderException Fail(LetterDraft draft, string failing, string message, Exception? cause)
    {
        LetterLog.LetterRenderFailed(logger, draft.TemplateKey, draft.RecipientType, failing);
        return new LetterRenderException(message, failing, cause);
    }

    /// <summary>One template part: its resource key, its text and its placeholder names.</summary>
    private sealed record Part(string Key, string Template, IReadOnlyList<string> Placeholders);
}
