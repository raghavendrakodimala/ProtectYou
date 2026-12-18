using System.Text;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Infrastructure.Text.Formatting;

/// <summary>
/// The one named-placeholder formatter (LD-25; LLD-2.11 "Named-placeholder formatter"; HLD-6.15; ADR-0015).
/// Fills a template from the shipped resources in a single left-to-right pass.
/// </summary>
/// <remarks>
/// <para>
/// Syntax: <c>{name}</c> or <c>{name:spec}</c>; <c>name</c> = <c>[A-Za-z][A-Za-z0-9]*</c>; <c>spec</c> is one of
/// <c>time</c>, <c>date</c>, <c>dateTime</c> (instants only). <c>{{</c> and <c>}}</c> are literal braces. Anything
/// else (unclosed or stray brace, empty or invalid name, unknown spec) is malformed.
/// </para>
/// <para>
/// Single pass: appended values are never scanned again, so a value containing <c>{assignee}</c>, <c>{{</c> or
/// markup comes out literally and once (T-INJ). Strict: a placeholder with no argument, an argument no placeholder
/// uses, or a malformed template throws <see cref="TemplateFormatException"/>, whose message holds the key and
/// placeholder names only, never values (HLD-6.11).
/// </para>
/// <para>
/// Linked formatter set (HLD-5.3, T-LINK): compiled into Infrastructure and linked into the Api; pure (no I/O, no
/// state); BCL and public Domain types only. Two entry points: typed arguments (<see cref="MessageArg"/>, formatted by
/// <see cref="TextValueFormatter"/>; T3.01c) and strings (start-up texts, before DI; T0.06a).
/// </para>
/// </remarks>
internal static class TemplateFormatter
{
    private const string TimeSpec = TextValueFormatter.TimeSpec;
    private const string DateSpec = TextValueFormatter.DateSpec;
    private const string DateTimeSpec = TextValueFormatter.DateTimeSpec;

    /// <summary>
    /// Fills a template from typed arguments; each value is formatted by its kind through
    /// <see cref="TextValueFormatter"/> (LLD-2.11 "Values by kind"), culture-independent (LD-29). A spec is valid only
    /// on an instant, and an instant needs one.
    /// </summary>
    /// <param name="key">The resource key, used only in failure messages.</param>
    /// <param name="template">The template read from the shipped resources.</param>
    /// <param name="args">The typed arguments; each name at most once (ordinal, case-sensitive).</param>
    /// <param name="context">The host context (minor units, enum names, reference labels).</param>
    /// <returns>The filled text.</returns>
    /// <exception cref="TemplateFormatException">The template is malformed, the arguments do not match its
    /// placeholders, an argument name repeats, or a spec does not fit an argument's kind.</exception>
    public static string Fill(string key, string template, IReadOnlyList<MessageArg> args, ITextValueContext context)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(context);

        var byName = new Dictionary<string, MessageArg>(args.Count, StringComparer.Ordinal);
        foreach (var arg in args)
        {
            ArgumentNullException.ThrowIfNull(arg, nameof(args));
            if (!byName.TryAdd(arg.Name, arg))
            {
                throw new TemplateFormatException($"Template '{key}': argument '{arg.Name}' is given more than once.");
            }
        }

        var segments = Parse(key, template);
        var used = new HashSet<string>(StringComparer.Ordinal);
        var output = new StringBuilder(template.Length);

        foreach (var segment in segments)
        {
            if (segment.Name is null)
            {
                output.Append(segment.Text);
                continue;
            }

            if (!byName.TryGetValue(segment.Name, out var arg))
            {
                throw new TemplateFormatException($"Template '{key}': placeholder '{segment.Name}' has no argument.");
            }

            if (!TextValueFormatter.FitsSpec(arg.Kind, segment.Spec))
            {
                throw new TemplateFormatException(segment.Spec is null
                    ? $"Template '{key}': placeholder '{segment.Name}' is an instant and needs a format (time, date or dateTime)."
                    : $"Template '{key}': placeholder '{segment.Name}' has format '{segment.Spec}', which a {arg.Kind} value cannot take.");
            }

            used.Add(segment.Name);
            output.Append(TextValueFormatter.Format(arg, segment.Spec, context));
        }

        ThrowIfUnused(key, byName.Keys, used);
        return output.ToString();
    }

    /// <summary>
    /// Fills a template whose arguments are all strings (start-up texts, which run before DI exists). A string
    /// value has no format, so a placeholder with a spec is refused here.
    /// </summary>
    /// <param name="key">The resource key, used only in failure messages.</param>
    /// <param name="template">The template read from the shipped resources.</param>
    /// <param name="values">The argument values by placeholder name (ordinal, case-sensitive).</param>
    /// <returns>The filled text.</returns>
    /// <exception cref="TemplateFormatException">The template is malformed or the arguments do not match its placeholders.</exception>
    public static string Fill(string key, string template, IReadOnlyDictionary<string, string> values)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(values);

        var segments = Parse(key, template);
        var used = new HashSet<string>(StringComparer.Ordinal);
        var output = new StringBuilder(template.Length);

        foreach (var segment in segments)
        {
            if (segment.Name is null)
            {
                output.Append(segment.Text);
                continue;
            }

            if (segment.Spec is not null)
            {
                throw new TemplateFormatException(
                    $"Template '{key}': placeholder '{segment.Name}' has format '{segment.Spec}', which a string value cannot take.");
            }

            if (!values.TryGetValue(segment.Name, out var value))
            {
                throw new TemplateFormatException($"Template '{key}': placeholder '{segment.Name}' has no argument.");
            }

            ArgumentNullException.ThrowIfNull(value, segment.Name);
            used.Add(segment.Name);
            output.Append(value);
        }

        ThrowIfUnused(key, values.Keys, used);
        return output.ToString();
    }

    /// <summary>
    /// The distinct placeholder names of a template, in order of first appearance (used by the placeholder tests,
    /// T-PH). Validates the whole template.
    /// </summary>
    /// <param name="template">The template read from the shipped resources.</param>
    /// <returns>The placeholder names.</returns>
    /// <exception cref="TemplateFormatException">The template is malformed.</exception>
    public static IReadOnlyList<string> Placeholders(string template)
    {
        ArgumentNullException.ThrowIfNull(template);

        var names = new List<string>();
        foreach (var segment in Parse(key: "(template)", template))
        {
            if (segment.Name is not null && !names.Contains(segment.Name, StringComparer.Ordinal))
            {
                names.Add(segment.Name);
            }
        }

        return names;
    }

    /// <summary>Throws when an argument is not used by any placeholder (names only, sorted, never values).</summary>
    private static void ThrowIfUnused(string key, IEnumerable<string> names, HashSet<string> used)
    {
        var unused = new List<string>();
        foreach (var name in names)
        {
            if (!used.Contains(name))
            {
                unused.Add(name);
            }
        }

        if (unused.Count > 0)
        {
            unused.Sort(StringComparer.Ordinal);
            throw new TemplateFormatException(
                $"Template '{key}': argument(s) {string.Join(", ", unused)} not used by any placeholder.");
        }
    }

    /// <summary>Splits the template into literal text and placeholders in one left-to-right scan.</summary>
    private static List<Segment> Parse(string key, string template)
    {
        var segments = new List<Segment>();
        var literal = new StringBuilder();
        var position = 0;

        while (position < template.Length)
        {
            var current = template[position];

            if (current == '{')
            {
                if (position + 1 < template.Length && template[position + 1] == '{')
                {
                    literal.Append('{');
                    position += 2;
                    continue;
                }

                var close = template.IndexOf('}', position + 1);
                if (close < 0)
                {
                    throw new TemplateFormatException($"Template '{key}': unclosed '{{' at position {position}.");
                }

                var body = template.Substring(position + 1, close - position - 1);
                var colon = body.IndexOf(':', StringComparison.Ordinal);
                var name = colon < 0 ? body : body[..colon];
                var spec = colon < 0 ? null : body[(colon + 1)..];

                if (!IsValidName(name))
                {
                    throw new TemplateFormatException($"Template '{key}': invalid placeholder name at position {position}.");
                }

                if (spec is not null && spec is not (TimeSpec or DateSpec or DateTimeSpec))
                {
                    throw new TemplateFormatException($"Template '{key}': placeholder '{name}' has an unknown format.");
                }

                if (literal.Length > 0)
                {
                    segments.Add(new Segment(literal.ToString(), null, null));
                    literal.Clear();
                }

                segments.Add(new Segment(null, name, spec));
                position = close + 1;
                continue;
            }

            if (current == '}')
            {
                if (position + 1 < template.Length && template[position + 1] == '}')
                {
                    literal.Append('}');
                    position += 2;
                    continue;
                }

                throw new TemplateFormatException($"Template '{key}': stray '}}' at position {position}.");
            }

            literal.Append(current);
            position++;
        }

        if (literal.Length > 0)
        {
            segments.Add(new Segment(literal.ToString(), null, null));
        }

        return segments;
    }

    private static bool IsValidName(string name)
    {
        if (name.Length == 0 || !char.IsAsciiLetter(name[0]))
        {
            return false;
        }

        foreach (var c in name)
        {
            if (!char.IsAsciiLetterOrDigit(c))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Literal text (<see cref="Name"/> null) or a placeholder with an optional spec.</summary>
    private readonly record struct Segment(string? Text, string? Name, string? Spec);
}
