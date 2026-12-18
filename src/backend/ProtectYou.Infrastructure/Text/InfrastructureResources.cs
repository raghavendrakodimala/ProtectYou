using System.Resources;
using ProtectYou.Infrastructure.Resources;
using LetterTemplatesResources = ProtectYou.Infrastructure.Resources.LetterTemplates;
using ReferenceLabelsResources = ProtectYou.Infrastructure.Resources.ReferenceLabels;

namespace ProtectYou.Infrastructure.Text;

/// <summary>
/// The resource families of Infrastructure (LLD-2.11 "Culture wiring" and "How tests open the resource sets"; R7.2-1).
/// Public as part of Infrastructure's registration surface: <c>Program</c> passes <see cref="All"/> to the
/// supported-languages check, and the resource tests enumerate it. In the Api only <c>Program</c> uses it (T-LINK).
/// </summary>
public static class InfrastructureResources
{
    /// <summary>
    /// Every Infrastructure resource family: <c>ConfigurationMessages</c>, <c>ReferenceLabels</c> and
    /// <c>LetterTemplates</c> (LLD-2.11 resource table).
    /// </summary>
    public static IReadOnlyList<ResourceManager> All { get; } =
    [
        new ResourceManager(typeof(ConfigurationMessages)),
        new ResourceManager(typeof(ReferenceLabelsResources)),
        new ResourceManager(typeof(LetterTemplatesResources)),
    ];
}
