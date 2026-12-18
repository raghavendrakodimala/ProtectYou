using System.Globalization;
using System.Resources;
using ProtectYou.Domain.SharedKernel;
using ReferenceLabelsResources = ProtectYou.Infrastructure.Resources.ReferenceLabels;

namespace ProtectYou.Infrastructure.Text;

/// <summary>
/// The display labels of configured codes (PO ruling, LD-27; LLD-2.11 "Configured-code labels"; H52, HLD-6.15): decline
/// reasons, document types, market complaints-body lines and reference-date rules. Reads <c>ReferenceLabels.resx</c>,
/// keyed by the code verbatim (case-sensitive). One instance serves the reference-data query (request culture) and the
/// letter renderer (default culture); <c>ReferenceLabelsValidator</c> checks every configured code at start-up.
/// </summary>
public sealed class ReferenceLabels
{
    private readonly ResourceManager resources;

    /// <summary>Creates the labels over <c>ReferenceLabels.resx</c>.</summary>
    public ReferenceLabels()
        : this(new ResourceManager(typeof(ReferenceLabelsResources)))
    {
    }

    /// <summary>Creates the labels over another resource manager (tests of a blank or missing entry).</summary>
    internal ReferenceLabels(ResourceManager resources)
    {
        ArgumentNullException.ThrowIfNull(resources);

        this.resources = resources;
    }

    /// <summary>The label of a configured code in a culture, falling back along the culture chain to the neutral English.</summary>
    /// <param name="kind">The family of the code.</param>
    /// <param name="code">The configured code, verbatim.</param>
    /// <param name="culture">The culture to read.</param>
    /// <returns>The label.</returns>
    /// <exception cref="InvalidOperationException">
    /// The entry is missing or blank; this cannot happen after the start-up check.
    /// </exception>
    public string Get(ReferenceLabelKind kind, string code, CultureInfo culture) =>
        TryGet(kind, code, culture, out var label)
            ? label
            : throw new InvalidOperationException($"Reference label '{Key(kind, code)}' is missing from {resources.BaseName}.");

    /// <summary>
    /// The resource key of a configured code (LLD-2.11): <c>DeclineReason.{code}</c>, <c>DocumentType.{code}</c>,
    /// <c>Market.{code}.ComplaintsBody</c> or <c>ReferenceDateRule.{code}</c>.
    /// </summary>
    internal static string Key(ReferenceLabelKind kind, string code)
    {
        ArgumentNullException.ThrowIfNull(code);

        return kind switch
        {
            ReferenceLabelKind.DeclineReason => $"DeclineReason.{code}",
            ReferenceLabelKind.DocumentType => $"DocumentType.{code}",
            ReferenceLabelKind.MarketComplaintsBody => $"Market.{code}.ComplaintsBody",
            ReferenceLabelKind.ReferenceDateRule => $"ReferenceDateRule.{code}",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };
    }

    /// <summary>Reads a label; a missing or blank entry counts as missing (used by the start-up check).</summary>
    internal bool TryGet(ReferenceLabelKind kind, string code, CultureInfo culture, out string label)
    {
        ArgumentNullException.ThrowIfNull(culture);

        var value = resources.GetString(Key(kind, code), culture);
        label = value ?? string.Empty;
        return !string.IsNullOrWhiteSpace(value);
    }
}
