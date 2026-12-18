namespace ProtectYou.Domain.Communications;

/// <summary>
/// The letter template catalogue (LLD-2.3, LLD-2.9 "template key / args" table, LD-23, H52): every template key with
/// its parts and the argument names its drafts supply. No text: the wording lives in the Infrastructure
/// <c>LetterTemplates</c> resources (T3.08a), keyed <c>&lt;TemplateKey&gt;.&lt;Part&gt;</c>.
/// </summary>
public static class LetterTemplates
{
    internal const string SubjectPart = "Subject";
    internal const string BodyPart = "Body";

    internal const string RecipientName = "recipientName";
    internal const string ClaimNumber = "claimNumber";
    internal const string PolicyExcess = "policyExcess";
    internal const string DeclineReason = "declineReason";
    internal const string CustomerExplanation = "customerExplanation";
    internal const string ComplaintsBodyLine = "complaintsBodyLine";
    internal const string Reference = "reference";
    internal const string Gross = "gross";
    internal const string ExcessApplied = "excessApplied";
    internal const string Net = "net";

    /// <summary>Every template, in <see cref="LetterTemplateKey"/> order.</summary>
    public static IReadOnlyList<LetterTemplateDescriptor> Catalogue { get; } = Array.AsReadOnly<LetterTemplateDescriptor>(
    [
        new(LetterTemplateKey.Approved, [SubjectPart, BodyPart], [RecipientName, ClaimNumber, PolicyExcess]),
        new(
            LetterTemplateKey.Declined,
            [SubjectPart, BodyPart],
            [RecipientName, ClaimNumber, DeclineReason, CustomerExplanation, ComplaintsBodyLine]),
        new(
            LetterTemplateKey.PaymentAdviceClaimant,
            [SubjectPart, BodyPart],
            [RecipientName, ClaimNumber, Reference, Gross, ExcessApplied, Net]),
        new(
            LetterTemplateKey.PaymentAdviceRepairer,
            [SubjectPart, BodyPart],
            [RecipientName, ClaimNumber, Reference, Gross, ExcessApplied, Net]),
    ]);
}
