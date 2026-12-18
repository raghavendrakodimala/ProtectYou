using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Communications;

/// <summary>
/// The letter content rules (LLD-2.9 step 1, DOM-75…DOM-78, INV-40, FR-86…FR-91): each draft carries the template key
/// and only the facts listed for it in <see cref="LetterTemplates.Catalogue"/>, in that order. The composer holds no
/// text (LD-23, H52): the wording is applied later by the renderer (T3.08a). Stateless.
/// </summary>
public sealed class LetterComposer : ILetterComposer
{
    /// <inheritdoc />
    /// <exception cref="ArgumentNullException"><paramref name="facts"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The facts are of an unknown kind, or the payee type is unknown.</exception>
    public IReadOnlyList<LetterDraft> Compose(LetterFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        return facts switch
        {
            ApprovedLetterFacts approved => [Approved(approved)],
            DeclinedLetterFacts declined => [Declined(declined)],
            PaymentConfirmedLetterFacts payment => PaymentAdvice(payment),
            _ => throw new ArgumentOutOfRangeException(nameof(facts)),
        };
    }

    private static LetterDraft Approved(ApprovedLetterFacts facts) =>
        new(
            RecipientType.Claimant,
            facts.ClaimantId,
            facts.ClaimantName,
            LetterTemplateKey.Approved,
            [
                MessageArg.Text(LetterTemplates.RecipientName, facts.ClaimantName),
                MessageArg.Text(LetterTemplates.ClaimNumber, facts.ClaimNumber.Value),
                MessageArg.Amount(LetterTemplates.PolicyExcess, facts.PolicyExcess),
            ]);

    private static LetterDraft Declined(DeclinedLetterFacts facts) =>
        new(
            RecipientType.Claimant,
            facts.ClaimantId,
            facts.ClaimantName,
            LetterTemplateKey.Declined,
            [
                MessageArg.Text(LetterTemplates.RecipientName, facts.ClaimantName),
                MessageArg.Text(LetterTemplates.ClaimNumber, facts.ClaimNumber.Value),
                MessageArg.Label(LetterTemplates.DeclineReason, ReferenceLabelKind.DeclineReason, facts.DeclineReasonCode),
                MessageArg.Text(LetterTemplates.CustomerExplanation, facts.CustomerExplanation),
                MessageArg.Label(LetterTemplates.ComplaintsBodyLine, ReferenceLabelKind.MarketComplaintsBody, facts.Market.Value),
            ]);

    private static IReadOnlyList<LetterDraft> PaymentAdvice(PaymentConfirmedLetterFacts facts)
    {
        (RecipientType Recipient, LetterTemplateKey Template)? target = facts.PayeeType switch
        {
            PayeeType.Claimant => (RecipientType.Claimant, LetterTemplateKey.PaymentAdviceClaimant),
            PayeeType.Repairer => (RecipientType.Repairer, LetterTemplateKey.PaymentAdviceRepairer),
            PayeeType.Vendor => null,
            _ => throw new ArgumentOutOfRangeException(nameof(facts)),
        };

        if (target is not { } letter)
        {
            return [];
        }

        // For a repairer the same facts read as invoice amount (gross), amount paid (net) and balance to collect from
        // the policyholder (excess applied) (FR-90, US-50); the template gives them that meaning.
        return
        [
            new LetterDraft(
                letter.Recipient,
                facts.PayeeId,
                facts.PayeeName,
                letter.Template,
                [
                    MessageArg.Text(LetterTemplates.RecipientName, facts.PayeeName),
                    MessageArg.Text(LetterTemplates.ClaimNumber, facts.ClaimNumber.Value),
                    MessageArg.Code(LetterTemplates.Reference, facts.Reference),
                    MessageArg.Amount(LetterTemplates.Gross, facts.Gross),
                    MessageArg.Amount(LetterTemplates.ExcessApplied, facts.ExcessApplied),
                    MessageArg.Amount(LetterTemplates.Net, facts.Net),
                ]),
        ];
    }
}
