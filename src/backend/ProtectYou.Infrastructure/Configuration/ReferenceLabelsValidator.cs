using Microsoft.Extensions.Options;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Text;

namespace ProtectYou.Infrastructure.Configuration;

/// <summary>
/// Start-up check that every configured code has a display label (PO ruling, LD-27; LLD-2.11 "Configured-code
/// labels"; LLD-4 r7 note; H52, HLD-6.15). Registered with <c>ValidateOnStart</c> after
/// <see cref="BusinessDefaultsValidator"/>: for every configured decline reason, document type and market, and every
/// distinct reference-date rule code, the default-language entry of <c>ReferenceLabels.resx</c> must exist and must
/// not be blank. Otherwise the host refuses to start with one <c>ReferenceLabels.Missing</c> message that lists every
/// missing key.
/// </summary>
/// <param name="labels">The reference labels.</param>
/// <param name="languages">The checked supported languages; labels are read in <see cref="TextLanguages.Default"/>.</param>
public sealed class ReferenceLabelsValidator(ReferenceLabels labels, TextLanguages languages) : IValidateOptions<BusinessDefaultsOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, BusinessDefaultsOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var missing = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var reason in options.DeclineReasons)
        {
            Check(ReferenceLabelKind.DeclineReason, reason.Code);
        }

        foreach (var documentType in options.DocumentTypes)
        {
            Check(ReferenceLabelKind.DocumentType, documentType);
        }

        foreach (var market in options.Markets)
        {
            Check(ReferenceLabelKind.MarketComplaintsBody, market.Code);
        }

        foreach (var market in options.Markets)
        {
            Check(ReferenceLabelKind.ReferenceDateRule, market.ReferenceDateRule);
        }

        return missing.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(ConfigurationText.Format(
                ConfigurationMessageKeys.ReferenceLabelsMissing,
                ("keys", string.Join(", ", missing))));

        void Check(ReferenceLabelKind kind, string? code)
        {
            // A blank code is already refused by BusinessDefaultsValidator (CodeMissing); it has no key of its own.
            if (string.IsNullOrWhiteSpace(code))
            {
                return;
            }

            var key = ReferenceLabels.Key(kind, code);
            if (seen.Add(key) && !labels.TryGet(kind, code, languages.Default, out _))
            {
                missing.Add(key);
            }
        }
    }
}
