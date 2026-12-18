using System.Collections.Frozen;
using System.Reflection;
using System.Reflection.Emit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Tests.Communications;

/// <summary>
/// Letter content rules (T2.13; LLD-2.9 step 1 and the template-key/args table, LLD-2.3, LD-23, LD-28, INV-40,
/// DOM-75…DOM-78, FR-86…FR-91, H52): per template, the draft's key and argument set match
/// <see cref="LetterTemplates.Catalogue"/> and hold only the listed facts; a vendor payment gets no letter; the
/// composer holds no text; <see cref="Letter.Create"/> sets the channel and status codes. The wording is not asserted
/// here (it lives in the Infrastructure resources, T3.08a).
/// </summary>
public sealed class LetterComposerTests
{
    private static readonly Currency Gbp = new("GBP");
    private static readonly MarketCode Uk = new("UK");
    private static readonly ClaimNumber Number = ClaimNumber.Normalize("UK-MOT-000123");
    private static readonly Guid ClaimantId = Guid.CreateVersion7(DateTimeOffset.UnixEpoch);
    private static readonly Guid RepairerId = Guid.CreateVersion7(DateTimeOffset.UnixEpoch.AddDays(1));
    private static readonly Guid VendorId = Guid.CreateVersion7(DateTimeOffset.UnixEpoch.AddDays(2));
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 10, 30, 0, TimeSpan.Zero);

    private readonly LetterComposer composer = new();

    /// <summary>The template-key/args table of LLD-2.9: argument (name, kind) per template.</summary>
    private static readonly FrozenDictionary<LetterTemplateKey, (string Name, MessageArgKind Kind)[]> Design =
        new Dictionary<LetterTemplateKey, (string Name, MessageArgKind Kind)[]>
        {
            [LetterTemplateKey.Approved] =
            [
                ("recipientName", MessageArgKind.Text),
                ("claimNumber", MessageArgKind.Text),
                ("policyExcess", MessageArgKind.Amount),
            ],
            [LetterTemplateKey.Declined] =
            [
                ("recipientName", MessageArgKind.Text),
                ("claimNumber", MessageArgKind.Text),
                ("declineReason", MessageArgKind.Label),
                ("customerExplanation", MessageArgKind.Text),
                ("complaintsBodyLine", MessageArgKind.Label),
            ],
            [LetterTemplateKey.PaymentAdviceClaimant] =
            [
                ("recipientName", MessageArgKind.Text),
                ("claimNumber", MessageArgKind.Text),
                ("reference", MessageArgKind.Code),
                ("gross", MessageArgKind.Amount),
                ("excessApplied", MessageArgKind.Amount),
                ("net", MessageArgKind.Amount),
            ],
            [LetterTemplateKey.PaymentAdviceRepairer] =
            [
                ("recipientName", MessageArgKind.Text),
                ("claimNumber", MessageArgKind.Text),
                ("reference", MessageArgKind.Code),
                ("gross", MessageArgKind.Amount),
                ("excessApplied", MessageArgKind.Amount),
                ("net", MessageArgKind.Amount),
            ],
        }.ToFrozenDictionary();

    [Fact]
    public void Catalogue_lists_every_template_key_once_with_Subject_and_Body_and_the_designed_argument_names()
    {
        Assert.Equal(Enum.GetValues<LetterTemplateKey>(), LetterTemplates.Catalogue.Select(entry => entry.Key));
        foreach (var entry in LetterTemplates.Catalogue)
        {
            Assert.Equal(["Subject", "Body"], entry.Parts);
            Assert.Equal(Design[entry.Key].Select(arg => arg.Name), entry.ArgNames);
        }
    }

    [Fact]
    public void Approved_gives_one_claimant_draft_with_recipient_name_claim_number_and_policy_excess()
    {
        var excess = new Money(250.00m, Gbp);

        var drafts = composer.Compose(new ApprovedLetterFacts(Number, Uk, ClaimantId, "Alex Marlowe", excess));

        var draft = Assert.Single(drafts);
        AssertRecipient(draft, RecipientType.Claimant, ClaimantId, "Alex Marlowe", LetterTemplateKey.Approved);
        AssertMatchesCatalogue(draft);
        AssertText(draft, "recipientName", "Alex Marlowe");
        AssertText(draft, "claimNumber", "UK-MOT-000123");
        Assert.Equal(excess, Arg(draft, "policyExcess").Value);
    }

    [Fact]
    public void Declined_gives_one_claimant_draft_with_the_reason_code_the_explanation_and_the_market_complaints_line()
    {
        var facts = new DeclinedLetterFacts(Number, Uk, ClaimantId, "Alex Marlowe", "NotCovered", "The damage was caused by wear and tear.");

        var drafts = composer.Compose(facts);

        var draft = Assert.Single(drafts);
        AssertRecipient(draft, RecipientType.Claimant, ClaimantId, "Alex Marlowe", LetterTemplateKey.Declined);
        AssertMatchesCatalogue(draft);
        AssertText(draft, "recipientName", "Alex Marlowe");
        AssertText(draft, "claimNumber", "UK-MOT-000123");
        AssertText(draft, "customerExplanation", "The damage was caused by wear and tear.");
        AssertLabel(draft, "declineReason", ReferenceLabelKind.DeclineReason, "NotCovered");
        AssertLabel(draft, "complaintsBodyLine", ReferenceLabelKind.MarketComplaintsBody, "UK");
    }

    [Fact]
    public void Declined_complaints_line_follows_the_claim_market()
    {
        var facts = new DeclinedLetterFacts(Number, new MarketCode("IN"), ClaimantId, "Asha Rao", "Excluded", "Explanation.");

        var draft = Assert.Single(composer.Compose(facts));

        AssertLabel(draft, "complaintsBodyLine", ReferenceLabelKind.MarketComplaintsBody, "IN");
    }

    [Fact]
    public void Payment_to_the_claimant_gives_a_claimant_advice_with_reference_gross_excess_applied_and_net()
    {
        var facts = Payment(PayeeType.Claimant, ClaimantId, "Alex Marlowe", gross: 1250.00m, excess: 250.00m, net: 1000.00m);

        var draft = Assert.Single(composer.Compose(facts));

        AssertRecipient(draft, RecipientType.Claimant, ClaimantId, "Alex Marlowe", LetterTemplateKey.PaymentAdviceClaimant);
        AssertMatchesCatalogue(draft);
        AssertText(draft, "recipientName", "Alex Marlowe");
        AssertText(draft, "claimNumber", "UK-MOT-000123");
        Assert.Equal("PAY-2026-000042", Arg(draft, "reference").Value);
        Assert.Equal(new Money(1250.00m, Gbp), Arg(draft, "gross").Value);
        Assert.Equal(new Money(250.00m, Gbp), Arg(draft, "excessApplied").Value);
        Assert.Equal(new Money(1000.00m, Gbp), Arg(draft, "net").Value);
    }

    [Fact]
    public void Payment_to_a_repairer_gives_a_repairer_advice_with_invoice_as_gross_paid_as_net_and_balance_as_excess_applied()
    {
        var facts = Payment(PayeeType.Repairer, RepairerId, "Northgate Motors", gross: 1800.00m, excess: 250.00m, net: 1550.00m);

        var draft = Assert.Single(composer.Compose(facts));

        AssertRecipient(draft, RecipientType.Repairer, RepairerId, "Northgate Motors", LetterTemplateKey.PaymentAdviceRepairer);
        AssertMatchesCatalogue(draft);
        AssertText(draft, "recipientName", "Northgate Motors");
        AssertText(draft, "claimNumber", "UK-MOT-000123");
        Assert.Equal("PAY-2026-000042", Arg(draft, "reference").Value);
        Assert.Equal(new Money(1800.00m, Gbp), Arg(draft, "gross").Value);
        Assert.Equal(new Money(1550.00m, Gbp), Arg(draft, "net").Value);
        Assert.Equal(new Money(250.00m, Gbp), Arg(draft, "excessApplied").Value);
    }

    [Fact]
    public void Payment_to_a_vendor_gives_no_letter()
    {
        var facts = Payment(PayeeType.Vendor, VendorId, "Keystone Surveyors", gross: 300.00m, excess: 0m, net: 300.00m);

        Assert.Empty(composer.Compose(facts));
    }

    [Fact]
    public void Every_draft_holds_only_its_recipient_template_key_and_catalogue_arguments()
    {
        // DOM-77, FR-91: a draft has no member through which anything but the listed facts could reach a letter.
        var members = typeof(LetterDraft)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.Name != "EqualityContract")
            .Select(property => property.Name)
            .Order(StringComparer.Ordinal);

        Assert.Equal(["Args", "RecipientId", "RecipientName", "RecipientType", "TemplateKey"], members);
    }

    [Fact]
    public void Facts_name_their_notification_trigger()
    {
        Assert.Equal("Approved", new ApprovedLetterFacts(Number, Uk, ClaimantId, "Alex Marlowe", new Money(0m, Gbp)).Trigger);
        Assert.Equal("Declined", new DeclinedLetterFacts(Number, Uk, ClaimantId, "Alex Marlowe", "Other", "Explanation.").Trigger);
        Assert.Equal("PaymentConfirmed", Payment(PayeeType.Claimant, ClaimantId, "Alex Marlowe", 10m, 0m, 10m).Trigger);
    }

    [Fact]
    public void Composer_refuses_null_facts_and_facts_of_an_unknown_kind()
    {
        Assert.Throws<ArgumentNullException>(() => composer.Compose(null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => composer.Compose(new UnknownLetterFacts(Number, Uk)));
    }

    [Fact]
    public void Communications_types_hold_no_text_only_catalogue_names_and_trigger_codes()
    {
        // H52, LD-23: the only string literals in the Communications module are part names, argument names and
        // trigger codes; no sentence, label or wording of a letter is in the Domain. Compiler-generated record members
        // (ToString, PrintMembers) are skipped: their literals are member names, not letter text.
        var allowed = LetterTemplates.Catalogue
            .SelectMany(entry => entry.Parts.Concat(entry.ArgNames))
            .Concat(["Approved", "Declined", "PaymentConfirmed"])
            .ToHashSet(StringComparer.Ordinal);

        var methods = typeof(LetterComposer).Assembly.GetTypes()
            .Where(type => type.Namespace == typeof(LetterComposer).Namespace)
            .SelectMany(type => type.GetMethods(Declared).Cast<MethodBase>().Concat(type.GetConstructors(Declared)))
            .Where(method => !method.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), inherit: false))
            .ToList();

        // A guard's parameter name (CallerArgumentExpression, nameof) is an identifier, not text.
        var text = methods
            .SelectMany(method => StringLiterals.Of(method)
                .Where(literal => !allowed.Contains(literal) && !method.GetParameters().Any(parameter => parameter.Name == literal))
                .Select(literal => $"{method.DeclaringType?.Name}.{method.Name}: \"{literal}\""))
            .ToList();

        Assert.Contains(methods, method => StringLiterals.Of(method).Any());
        Assert.Empty(text);
    }

    [Fact]
    public void Letter_Create_copies_the_draft_and_sets_the_simulated_channel_and_status_codes()
    {
        var draft = Assert.Single(composer.Compose(new ApprovedLetterFacts(Number, Uk, ClaimantId, "Alex Marlowe", new Money(250m, Gbp))));
        var claimId = Guid.CreateVersion7(Now.AddDays(-3));
        var triggerId = Guid.CreateVersion7(Now);

        var letter = Letter.Create(claimId, triggerId, draft, "rendered subject", "rendered body", Context());

        Assert.Equal(claimId, letter.ClaimId);
        Assert.Equal(triggerId, letter.TriggerAuditEventId);
        Assert.Equal(RecipientType.Claimant, letter.RecipientType);
        Assert.Equal(ClaimantId, letter.RecipientId);
        Assert.Equal("Alex Marlowe", letter.RecipientName);
        Assert.Equal(LetterTemplateKey.Approved, letter.TemplateKey);
        Assert.Equal("rendered subject", letter.Subject);
        Assert.Equal("rendered body", letter.Body);
        Assert.Equal(LetterChannel.EmailSimulated, letter.Channel);
        Assert.Equal(LetterStatus.SentSimulated, letter.Status);
        Assert.Equal(Now, letter.CreatedAt);
        Assert.Equal(7, letter.Id.Version);
        Assert.NotEqual(Guid.Empty, letter.Id);
    }

    [Fact]
    public void Letter_Create_refuses_missing_inputs()
    {
        var draft = Assert.Single(composer.Compose(new ApprovedLetterFacts(Number, Uk, ClaimantId, "Alex Marlowe", new Money(250m, Gbp))));
        var ctx = Context();

        Assert.Throws<ArgumentNullException>(() => Letter.Create(Guid.Empty, Guid.Empty, null!, "s", "b", ctx));
        Assert.Throws<ArgumentNullException>(() => Letter.Create(Guid.Empty, Guid.Empty, draft, null!, "b", ctx));
        Assert.Throws<ArgumentNullException>(() => Letter.Create(Guid.Empty, Guid.Empty, draft, "s", null!, ctx));
        Assert.Throws<ArgumentNullException>(() => Letter.Create(Guid.Empty, Guid.Empty, draft, "s", "b", null!));
    }

    private const BindingFlags Declared =
        BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    private static PaymentConfirmedLetterFacts Payment(PayeeType type, Guid id, string name, decimal gross, decimal excess, decimal net) =>
        new(Number, Uk, type, id, name, new Money(gross, Gbp), new Money(excess, Gbp), new Money(net, Gbp), "PAY-2026-000042");

    private static CommandContext Context()
    {
        var snapshot = new BusinessDefaultsSnapshot(
            new CurrencyTable(new Dictionary<string, int> { ["GBP"] = 2 }),
            new Dictionary<MarketCode, MarketDefaults> { [Uk] = new(Uk, Gbp, "Utc", 24, 48) },
            new LengthRule(10, 1000),
            new LengthRule(1, 4000),
            new LengthRule(1, 4000),
            [new DeclineReasonDefinition("Other", new HashSet<MarketCode>(), requiresCoverageAlert: false)],
            ["Photo"],
            ["Pdf"],
            maxDocumentBytes: 10_485_760,
            maxDocumentsPerMessage: 5,
            notificationTriggers: new HashSet<string>(StringComparer.Ordinal) { "Approved", "Declined", "PaymentConfirmed" },
            inSettlementDays: 30);
        return new CommandContext(Now, DateOnly.FromDateTime(Now.UtcDateTime), snapshot);
    }

    private static void AssertRecipient(LetterDraft draft, RecipientType type, Guid id, string name, LetterTemplateKey key)
    {
        Assert.Equal(type, draft.RecipientType);
        Assert.Equal(id, draft.RecipientId);
        Assert.Equal(name, draft.RecipientName);
        Assert.Equal(key, draft.TemplateKey);
    }

    /// <summary>The draft's argument names, in order, equal its catalogue entry, and each kind equals the design table.</summary>
    private static void AssertMatchesCatalogue(LetterDraft draft)
    {
        var entry = Assert.Single(LetterTemplates.Catalogue, candidate => candidate.Key == draft.TemplateKey);
        Assert.Equal(entry.ArgNames, draft.Args.Select(arg => arg.Name));
        Assert.Equal(Design[draft.TemplateKey], draft.Args.Select(arg => (arg.Name, arg.Kind)));
    }

    private static MessageArg Arg(LetterDraft draft, string name) => Assert.Single(draft.Args, arg => arg.Name == name);

    private static void AssertText(LetterDraft draft, string name, string value)
    {
        var arg = Arg(draft, name);
        Assert.Equal(MessageArgKind.Text, arg.Kind);
        Assert.Equal(value, arg.Value);
        Assert.Null(arg.LabelKind);
    }

    private static void AssertLabel(LetterDraft draft, string name, ReferenceLabelKind kind, string code)
    {
        var arg = Arg(draft, name);
        Assert.Equal(MessageArgKind.Label, arg.Kind);
        Assert.Equal(kind, arg.LabelKind);
        Assert.Equal(code, arg.Value);
    }

    private sealed record UnknownLetterFacts(ClaimNumber Number, MarketCode Market) : LetterFacts(Number, Market)
    {
        public override string Trigger => "Unknown";
    }
}

/// <summary>Reads the string literals (<c>ldstr</c>) of a method body.</summary>
file static class StringLiterals
{
    private static readonly OpCode[] OneByte = new OpCode[0x100];
    private static readonly OpCode[] TwoByte = new OpCode[0x100];

    static StringLiterals()
    {
        foreach (var field in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            if (field.GetValue(null) is OpCode opCode)
            {
                var value = unchecked((ushort)opCode.Value);
                if (opCode.Size == 1)
                {
                    OneByte[value] = opCode;
                }
                else
                {
                    TwoByte[value & 0xFF] = opCode;
                }
            }
        }
    }

    public static IEnumerable<string> Of(MethodBase method)
    {
        var il = method.GetMethodBody()?.GetILAsByteArray();
        if (il is null)
        {
            yield break;
        }

        var position = 0;
        while (position < il.Length)
        {
            var code = il[position++];
            var opCode = code == 0xFE ? TwoByte[il[position++]] : OneByte[code];
            switch (opCode.OperandType)
            {
                case OperandType.InlineNone:
                    break;
                case OperandType.ShortInlineBrTarget:
                case OperandType.ShortInlineI:
                case OperandType.ShortInlineVar:
                    position += 1;
                    break;
                case OperandType.InlineVar:
                    position += 2;
                    break;
                case OperandType.InlineI8:
                case OperandType.InlineR:
                    position += 8;
                    break;
                case OperandType.InlineSwitch:
                    position += 4 + (4 * BitConverter.ToInt32(il, position));
                    break;
                case OperandType.InlineString:
                    yield return method.Module.ResolveString(BitConverter.ToInt32(il, position));
                    position += 4;
                    break;
                default:
                    position += 4;
                    break;
            }
        }
    }
}
