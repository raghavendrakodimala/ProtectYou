using System.Globalization;
using System.Resources;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Claims;
using ProtectYou.Application.Common;
using ProtectYou.Application.Communications;
using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.Documents;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Infrastructure.Text;

namespace ProtectYou.Api.IntegrationTests.Unit.Text;

/// <summary>
/// T-LETTER, unit part (Task T3.08a; LLD-2.9 steps 2 and 3, LLD-2.11 "Tests" and "Resolution", R7.1-8, R7.2-2, R1-11):
/// each template renders the English of LLD-2.9 for sample facts drafted by the real <see cref="LetterComposer"/>; a
/// value is inserted literally; a missing entry, placeholder, argument or label throws
/// <see cref="LetterRenderException"/> naming keys and placeholders only, after one <c>LetterLog.LetterRenderFailed</c>
/// (5000, <c>Warning</c>) line. No database.
/// </summary>
public sealed class LetterRendererTests
{
    private const string ApprovedBody =
        "Dear Priya Fernsby,\n\nWe have approved your claim UK-MOT-000123.\n\nYour policy excess is GBP 1,250.00. We take it off the first payment or payments we make for the loss, until the full excess has been taken. If we pay a repairer directly, the repairer will ask you to pay the excess.\n\nProtectYou Claims";

    /// <summary>The eight entries of LLD-2.9 "English templates", verbatim (OQ-R7-4).</summary>
    private static readonly Dictionary<string, string> EnglishOfRecord = new(StringComparer.Ordinal)
    {
        ["Approved.Subject"] = "Your claim {claimNumber} has been approved",
        ["Approved.Body"] = "Dear {recipientName},\n\nWe have approved your claim {claimNumber}.\n\nYour policy excess is {policyExcess}. We take it off the first payment or payments we make for the loss, until the full excess has been taken. If we pay a repairer directly, the repairer will ask you to pay the excess.\n\nProtectYou Claims",
        ["Declined.Subject"] = "Decision on your claim {claimNumber}",
        ["Declined.Body"] = "Dear {recipientName},\n\nWe are sorry to tell you that we have declined your claim {claimNumber}.\n\nReason: {declineReason}\n\n{customerExplanation}\n\n{complaintsBodyLine}",
        ["PaymentAdviceClaimant.Subject"] = "Payment on your claim {claimNumber}",
        ["PaymentAdviceClaimant.Body"] = "Dear {recipientName},\n\nWe have made a payment on your claim {claimNumber}, reference {reference}.\n\nPayment amount before excess: {gross}\nPolicy excess taken off: {excessApplied}\nAmount paid to you: {net}\n\nProtectYou Claims",
        ["PaymentAdviceRepairer.Subject"] = "Payment for claim {claimNumber}",
        ["PaymentAdviceRepairer.Body"] = "Dear {recipientName},\n\nWe have made a payment to you for claim {claimNumber}, reference {reference}.\n\nInvoice amount: {gross}\nAmount paid by us: {net}\nBalance to collect from the policyholder (policy excess): {excessApplied}\n\nProtectYou Claims",
    };

    private readonly LetterComposer composer = new();

    [Fact]
    public void LetterTemplates_holds_exactly_the_English_of_record()
    {
        var entries = TextResources.Neutral(TextResources.LetterTemplates);

        Assert.Equal(EnglishOfRecord.Keys.Order(StringComparer.Ordinal), entries.Keys.Order(StringComparer.Ordinal));
        foreach (var (key, english) in EnglishOfRecord)
        {
            Assert.True(english == entries[key], $"'{key}' differs from LLD-2.9.");
            Assert.DoesNotContain('\r', entries[key]);
        }
    }

    [Fact]
    public void Approved_renders_the_English_of_record_with_a_GBP_excess()
    {
        var (renderer, log) = CreateRenderer();

        var letter = renderer.Render(Single(LetterSamples.Approved()));

        Assert.Equal("Your claim UK-MOT-000123 has been approved", letter.Subject);
        Assert.Equal(ApprovedBody, letter.Body);
        Assert.Empty(log.Entries);
    }

    [Fact]
    public void Declined_for_IE_ends_with_the_IE_complaints_line_and_shows_the_reason_label()
    {
        var (renderer, log) = CreateRenderer();

        var letter = renderer.Render(Single(LetterSamples.Declined("Excluded", "Your policy does not cover wear and tear.")));

        Assert.Equal("Decision on your claim IE-MOT-000210", letter.Subject);
        Assert.Equal(
            "Dear Aoife Byrne,\n\nWe are sorry to tell you that we have declined your claim IE-MOT-000210.\n\n"
                + "Reason: Excluded under your policy\n\nYour policy does not cover wear and tear.\n\n"
                + "If you are unhappy with our decision, you may be able to refer your complaint to the Financial Services and Pensions Ombudsman.",
            letter.Body);
        Assert.EndsWith(new ReferenceLabels().Get(ReferenceLabelKind.MarketComplaintsBody, "IE", CultureInfo.GetCultureInfo("en")), letter.Body, StringComparison.Ordinal);
        Assert.Empty(log.Entries);
    }

    [Fact]
    public void A_customer_explanation_containing_a_placeholder_is_output_literally()
    {
        var (renderer, _) = CreateRenderer();

        var letter = renderer.Render(Single(LetterSamples.Declined("Other", "Ask {assignee} or {{claimNumber}} <b>&amp;</b>.")));

        Assert.Contains("\n\nAsk {assignee} or {{claimNumber}} <b>&amp;</b>.\n\n", letter.Body, StringComparison.Ordinal);
        Assert.Contains("Reason: Other reason", letter.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void PaymentAdviceClaimant_renders_INR_amounts_with_Indian_grouping()
    {
        var (renderer, _) = CreateRenderer();

        var letter = renderer.Render(Single(LetterSamples.Payment(PayeeType.Claimant, "INR", 135_000m, 10_000m, 125_000m)));

        Assert.Equal("Payment on your claim IN-MOT-000201", letter.Subject);
        Assert.Equal(
            "Dear Arjun Mehta,\n\nWe have made a payment on your claim IN-MOT-000201, reference SIM-IN-MOT-000201-1.\n\n"
                + "Payment amount before excess: INR 1,35,000.00\nPolicy excess taken off: INR 10,000.00\nAmount paid to you: INR 1,25,000.00\n\n"
                + "ProtectYou Claims",
            letter.Body);
    }

    [Fact]
    public void PaymentAdviceRepairer_renders_invoice_paid_and_balance_in_GBP()
    {
        var (renderer, _) = CreateRenderer();

        var letter = renderer.Render(Single(LetterSamples.Payment(PayeeType.Repairer, "GBP", 2_400m, 500m, 1_900m)));

        Assert.Equal("Payment for claim IN-MOT-000201", letter.Subject);
        Assert.Equal(
            "Dear Northside Motors,\n\nWe have made a payment to you for claim IN-MOT-000201, reference SIM-IN-MOT-000201-1.\n\n"
                + "Invoice amount: GBP 2,400.00\nAmount paid by us: GBP 1,900.00\nBalance to collect from the policyholder (policy excess): GBP 500.00\n\n"
                + "ProtectYou Claims",
            letter.Body);
    }

    [Fact]
    public void The_output_does_not_follow_the_thread_culture()
    {
        var (renderer, _) = CreateRenderer();
        var (culture, uiCulture) = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fr-FR");

            Assert.Equal(ApprovedBody, renderer.Render(Single(LetterSamples.Approved())).Body);
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = (culture, uiCulture);
        }
    }

    [Fact]
    public void A_missing_template_entry_throws_naming_the_key_after_one_warning()
    {
        var (renderer, log) = CreateRenderer();
        var draft = new LetterDraft(RecipientType.Claimant, Guid.NewGuid(), "Priya Fernsby", (LetterTemplateKey)99, [MessageArg.Text("recipientName", "Priya Fernsby")]);

        var ex = Assert.Throws<LetterRenderException>(() => renderer.Render(draft));

        Assert.Equal("Letter template entry '99.Subject' is missing.", ex.Message);
        AssertSingleWarning(log, "99", "Claimant", "99.Subject");
    }

    [Fact]
    public void A_missing_body_entry_throws_naming_the_body_key()
    {
        var resources = new FixedResources(new Dictionary<string, string> { ["Approved.Subject"] = EnglishOfRecord["Approved.Subject"] });
        var (renderer, log) = CreateRenderer(resources);

        var ex = Assert.Throws<LetterRenderException>(() => renderer.Render(Single(LetterSamples.Approved())));

        Assert.Contains("'Approved.Body'", ex.Message, StringComparison.Ordinal);
        AssertSingleWarning(log, "Approved", "Claimant", "Approved.Body");
    }

    [Fact]
    public void A_malformed_template_throws_naming_the_key()
    {
        var resources = new FixedResources(new Dictionary<string, string>
        {
            ["Approved.Subject"] = "Your claim {claimNumber has been approved",
            ["Approved.Body"] = EnglishOfRecord["Approved.Body"],
        });
        var (renderer, log) = CreateRenderer(resources);

        var ex = Assert.Throws<LetterRenderException>(() => renderer.Render(Single(LetterSamples.Approved())));

        Assert.Equal("Letter template entry 'Approved.Subject' is malformed.", ex.Message);
        AssertSingleWarning(log, "Approved", "Claimant", "Approved.Subject");
    }

    [Fact]
    public void A_placeholder_with_no_argument_throws_naming_the_placeholder_only()
    {
        var (renderer, log) = CreateRenderer();
        var draft = new LetterDraft(
            RecipientType.Claimant,
            Guid.NewGuid(),
            "Priya Fernsby",
            LetterTemplateKey.Approved,
            [MessageArg.Text("recipientName", "Priya Fernsby"), MessageArg.Text("claimNumber", "UK-MOT-000123")]);

        var ex = Assert.Throws<LetterRenderException>(() => renderer.Render(draft));

        Assert.Equal("Letter template 'Approved': placeholder(s) policyExcess have no argument.", ex.Message);
        Assert.DoesNotContain("Priya", ex.Message, StringComparison.Ordinal);
        AssertSingleWarning(log, "Approved", "Claimant", "policyExcess");
    }

    [Fact]
    public void An_argument_no_placeholder_uses_throws_naming_the_argument_only()
    {
        var (renderer, log) = CreateRenderer();
        var approved = Single(LetterSamples.Approved());
        var draft = new LetterDraft(
            approved.RecipientType,
            approved.RecipientId,
            approved.RecipientName,
            approved.TemplateKey,
            [.. approved.Args, MessageArg.Text("secretNote", "do not print")]);

        var ex = Assert.Throws<LetterRenderException>(() => renderer.Render(draft));

        Assert.Equal("Letter template 'Approved': argument(s) secretNote not used by any placeholder.", ex.Message);
        Assert.DoesNotContain("do not print", ex.Message, StringComparison.Ordinal);
        AssertSingleWarning(log, "Approved", "Claimant", "secretNote");
    }

    [Fact]
    public void A_missing_reference_label_throws_naming_the_label_key()
    {
        var (renderer, log) = CreateRenderer();

        var ex = Assert.Throws<LetterRenderException>(() => renderer.Render(Single(LetterSamples.Declined("Bogus", "Private explanation."))));

        Assert.Contains("'DeclineReason.Bogus'", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Aoife", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Private explanation", ex.Message, StringComparison.Ordinal);
        AssertSingleWarning(log, "Declined", "Claimant", "DeclineReason.Bogus");
    }

    [Fact]
    public async Task The_Development_host_resolves_the_letter_writer_and_the_renderer()
    {
        await using var root = new WorkbenchFactory();
        await using var factory = root.WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Workbench"] = "Host=127.0.0.1;Port=1;Database=protectyou_test;Username=protectyou;Password=not-a-real-secret",
                ["Demo:Password"] = "not-a-real-secret",
            })));

        // Building the host runs the Development DI validation (ValidateOnBuild, ValidateScopes).
        // The scope holds the scoped EfUnitOfWork, which is only asynchronously disposable.
        await using var scope = factory.Services.CreateAsyncScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<LetterWriter>());
        Assert.IsType<ResxLetterRenderer>(scope.ServiceProvider.GetRequiredService<ILetterRenderer>());
        Assert.IsType<LetterComposer>(scope.ServiceProvider.GetRequiredService<ILetterComposer>());
    }

    internal static (ResxLetterRenderer Renderer, CapturingLogger<ResxLetterRenderer> Log) CreateRenderer(ResourceManager? resources = null)
    {
        var log = new CapturingLogger<ResxLetterRenderer>();
        var languages = new TextLanguages([CultureInfo.GetCultureInfo("en")]);
        var renderer = resources is null
            ? new ResxLetterRenderer(LetterSamples.Defaults, new ReferenceLabels(), languages, log)
            : new ResxLetterRenderer(resources, LetterSamples.Defaults, new ReferenceLabels(), languages, log);
        return (renderer, log);
    }

    private static void AssertSingleWarning(CapturingLogger<ResxLetterRenderer> log, string templateKey, string recipientType, string failing)
    {
        var entry = Assert.Single(log.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal(5000, entry.EventId.Id);
        Assert.Equal("LetterRenderFailed", entry.EventId.Name);

        var values = entry.State.Where(p => p.Key != "{OriginalFormat}").ToDictionary(p => p.Key, p => p.Value?.ToString());
        Assert.Equal(
            new Dictionary<string, string?> { ["TemplateKey"] = templateKey, ["RecipientType"] = recipientType, ["Failing"] = failing },
            values);
        Assert.DoesNotContain("Priya", entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Aoife", entry.Message, StringComparison.Ordinal);
    }

    private LetterDraft Single(LetterFacts facts) => Assert.Single(composer.Compose(facts));

    /// <summary>A resource manager over fixed entries (a missing or malformed template).</summary>
    private sealed class FixedResources(Dictionary<string, string> entries) : ResourceManager
    {
        public override string? GetString(string name, CultureInfo? culture) => entries.GetValueOrDefault(name);
    }
}

/// <summary>
/// <see cref="LetterWriter"/> (Task T3.08a; LLD-2.9 step 2, LLD-2.10 <c>NotificationFailed</c> row, INV-40, LD-14, LD-16,
/// R7.1-8, R7.4-1): letters only for configured triggers; every draft rendered before any letter is added; one
/// <c>NotificationFailed</c> per draft on a render failure and exactly one on a <c>Compose</c> failure; no actor, no
/// version, no link, related to the trigger. Pure: fake composer, renderer and unit of work (Q-07).
/// </summary>
public sealed class LetterWriterTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 10, 42, 0, TimeSpan.Zero);

    private readonly RecordingUnitOfWork unitOfWork = new();
    private readonly CommandContext ctx = new(Now, DateOnly.FromDateTime(Now.UtcDateTime), LetterSamples.Defaults.Current);

    [Fact]
    public void A_configured_trigger_adds_one_letter_per_draft_after_rendering_all()
    {
        var (domainEvent, trigger) = Approved();
        var writer = new LetterWriter(new LetterComposer(), Renderer(), LetterSamples.Defaults, unitOfWork);

        writer.Write(domainEvent, trigger, ctx);

        var letter = Assert.IsType<Letter>(Assert.Single(unitOfWork.Added));
        Assert.Equal(trigger.ClaimId, letter.ClaimId);
        Assert.Equal(trigger.Id, letter.TriggerAuditEventId);
        Assert.Equal(LetterTemplateKey.Approved, letter.TemplateKey);
        Assert.Equal(RecipientType.Claimant, letter.RecipientType);
        Assert.Equal("Priya Fernsby", letter.RecipientName);
        Assert.Equal("Your claim UK-MOT-000123 has been approved", letter.Subject);
        Assert.StartsWith("Dear Priya Fernsby,\n\n", letter.Body, StringComparison.Ordinal);
        Assert.Equal(LetterChannel.EmailSimulated, letter.Channel);
        Assert.Equal(LetterStatus.SentSimulated, letter.Status);
        Assert.Equal(Now, letter.CreatedAt);
    }

    [Fact]
    public void A_trigger_that_is_not_configured_writes_nothing_and_composes_nothing()
    {
        var (domainEvent, trigger) = Approved();
        var defaults = new LetterDefaults(LetterSamples.Snapshot([LetterTriggers.Declined, LetterTriggers.PaymentConfirmed]));
        var composer = new ThrowingComposer();

        new LetterWriter(composer, Renderer(), defaults, unitOfWork).Write(domainEvent, trigger, ctx);

        Assert.Empty(unitOfWork.Added);
        Assert.Equal(0, composer.Calls);
    }

    [Fact]
    public void An_event_without_letter_facts_writes_nothing()
    {
        var claimId = Guid.NewGuid();
        var domainEvent = new PaymentSent(new AuditSummaryBuilder(ctx.Defaults.Currencies).Build(), new LinkedEntity(LinkedEntityType.Payment, Guid.NewGuid()), letter: null)
        {
            AuditEventId = Guid.CreateVersion7(Now),
        };
        var trigger = Trigger(domainEvent, claimId);

        new LetterWriter(new ThrowingComposer(), Renderer(), LetterSamples.Defaults, unitOfWork).Write(domainEvent, trigger, ctx);

        Assert.Empty(unitOfWork.Added);
    }

    [Fact]
    public void A_render_failure_adds_no_letter_and_one_NotificationFailed_per_draft()
    {
        var (domainEvent, trigger) = Approved();
        var claimant = new LetterDraft(RecipientType.Claimant, Guid.NewGuid(), "Priya Fernsby", LetterTemplateKey.Approved, []);
        var repairer = new LetterDraft(RecipientType.Repairer, Guid.NewGuid(), "Northside Motors", LetterTemplateKey.PaymentAdviceRepairer, []);
        var renderer = new SecondRenderThrows();

        new LetterWriter(new FixedComposer(claimant, repairer), renderer, LetterSamples.Defaults, unitOfWork).Write(domainEvent, trigger, ctx);

        Assert.Equal(2, renderer.Calls);
        Assert.DoesNotContain(unitOfWork.Added, row => row is Letter);
        var failures = unitOfWork.Added.Cast<AuditEvent>().ToList();
        Assert.Equal(2, failures.Count);
        AssertNotificationFailed(failures[0], trigger, ("letterTemplateKey", "Approved"), ("recipientType", "Claimant"));
        AssertNotificationFailed(failures[1], trigger, ("letterTemplateKey", "PaymentAdviceRepairer"), ("recipientType", "Repairer"));
        Assert.NotEqual(failures[0].Id, failures[1].Id);
    }

    [Fact]
    public void A_LetterRenderException_from_the_real_renderer_becomes_NotificationFailed()
    {
        var claimId = Guid.NewGuid();
        var facts = LetterSamples.Declined("Bogus", "Private explanation.");
        var domainEvent = new ClaimClosed(
            ClaimStatus.InAssessment,
            ClaimStatus.Closed,
            "Private explanation.",
            new AuditSummaryBuilder(ctx.Defaults.Currencies).Build(),
            new LinkedEntity(LinkedEntityType.Claim, claimId),
            facts,
            duplicateOriginal: null)
        {
            AuditEventId = Guid.CreateVersion7(Now),
        };
        var trigger = Trigger(domainEvent, claimId);
        var (renderer, log) = LetterRendererTests.CreateRenderer();

        new LetterWriter(new LetterComposer(), renderer, LetterSamples.Defaults, unitOfWork).Write(domainEvent, trigger, ctx);

        var failure = Assert.IsType<AuditEvent>(Assert.Single(unitOfWork.Added));
        AssertNotificationFailed(failure, trigger, ("letterTemplateKey", "Declined"), ("recipientType", "Claimant"));
        Assert.Equal(5000, Assert.Single(log.Entries).EventId.Id);
    }

    [Fact]
    public void A_Compose_failure_adds_exactly_one_NotificationFailed_with_the_trigger_type_only()
    {
        var claimId = Guid.NewGuid();
        var domainEvent = new PaymentSent(
            new AuditSummaryBuilder(ctx.Defaults.Currencies).Build(),
            new LinkedEntity(LinkedEntityType.Payment, Guid.NewGuid()),
            LetterSamples.Payment(PayeeType.Claimant, "GBP", 100m, 0m, 100m))
        {
            AuditEventId = Guid.CreateVersion7(Now),
        };
        var trigger = Trigger(domainEvent, claimId);
        var composer = new ThrowingComposer();
        var renderer = new SecondRenderThrows();

        new LetterWriter(composer, renderer, LetterSamples.Defaults, unitOfWork).Write(domainEvent, trigger, ctx);

        Assert.Equal(1, composer.Calls);
        Assert.Equal(0, renderer.Calls);
        var failure = Assert.IsType<AuditEvent>(Assert.Single(unitOfWork.Added));
        AssertNotificationFailed(failure, trigger);
        Assert.Equal("PaymentSent", failure.Summary.Facts["triggerEventType"]);
    }

    [Fact]
    public void A_trigger_audit_event_of_another_domain_event_is_refused()
    {
        var (domainEvent, _) = Approved();
        var (_, otherTrigger) = Approved();
        var writer = new LetterWriter(new LetterComposer(), Renderer(), LetterSamples.Defaults, unitOfWork);

        Assert.Throws<ArgumentException>(() => writer.Write(domainEvent, otherTrigger, ctx));
        Assert.Empty(unitOfWork.Added);
    }

    private static ResxLetterRenderer Renderer() => LetterRendererTests.CreateRenderer().Renderer;

    private static void AssertNotificationFailed(AuditEvent failure, AuditEvent trigger, params (string Token, string Value)[] draftFacts)
    {
        Assert.Equal(AuditEventType.NotificationFailed, failure.Type);
        Assert.Equal(trigger.ClaimId, failure.ClaimId);
        Assert.Null(failure.ActorId);
        Assert.Null(failure.ClaimVersion);
        Assert.Null(failure.Link);
        Assert.Null(failure.Reason);
        Assert.Equal(trigger.Id, failure.RelatedEventId);
        Assert.Equal(Now, failure.OccurredAt);
        Assert.Empty(failure.Summary.Changes);

        var expected = new Dictionary<string, string> { ["triggerEventType"] = trigger.Type.ToString() };
        foreach (var (token, value) in draftFacts)
        {
            expected[token] = value;
        }

        Assert.Equal(expected, failure.Summary.Facts);
    }

    private (ClaimApproved Event, AuditEvent Trigger) Approved()
    {
        var claimId = Guid.NewGuid();
        var domainEvent = new ClaimApproved(
            ClaimStatus.InAssessment,
            ClaimStatus.Approved,
            overrideReason: null,
            new AuditSummaryBuilder(ctx.Defaults.Currencies).Build(),
            new LinkedEntity(LinkedEntityType.Claim, claimId),
            LetterSamples.Approved())
        {
            AuditEventId = Guid.CreateVersion7(Now),
        };
        return (domainEvent, Trigger(domainEvent, claimId));
    }

    private AuditEvent Trigger(ClaimDomainEvent domainEvent, Guid claimId) =>
        AuditEvent.Create(
            domainEvent.AuditEventId,
            claimId,
            domainEvent.Type,
            Guid.NewGuid(),
            Now,
            claimVersion: 4,
            domainEvent.Summary,
            domainEvent.Reason,
            domainEvent.Link,
            relatedEventId: null);

    private sealed class RecordingUnitOfWork : IUnitOfWork
    {
        public List<object> Added { get; } = [];

        public Task BeginAsync(CancellationToken ct) => throw new NotSupportedException();

        public void Add(AuditEvent auditEvent) => Added.Add(auditEvent);

        public void Add(Letter letter) => Added.Add(letter);

        public void Add(FileNote note) => throw new NotSupportedException();

        public void Add(Message message) => throw new NotSupportedException();

        public void Add(DocumentRecord document) => throw new NotSupportedException();

        public Task<SaveOutcome> SaveAsync(CancellationToken ct) => throw new NotSupportedException();

        public Task<SaveOutcome> CommitAsync(CancellationToken ct) => throw new NotSupportedException();

        public Task RollbackAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FixedComposer(params LetterDraft[] drafts) : ILetterComposer
    {
        public IReadOnlyList<LetterDraft> Compose(LetterFacts facts) => drafts;
    }

    private sealed class ThrowingComposer : ILetterComposer
    {
        public int Calls { get; private set; }

        public IReadOnlyList<LetterDraft> Compose(LetterFacts facts)
        {
            Calls++;
            throw new InvalidOperationException("Composer defect.");
        }
    }

    private sealed class SecondRenderThrows : ILetterRenderer
    {
        public int Calls { get; private set; }

        public RenderedLetter Render(LetterDraft draft)
        {
            Calls++;
            return Calls < 2 ? new RenderedLetter("Subject", "Body") : throw new InvalidOperationException("Renderer defect.");
        }
    }
}

/// <summary>Sample letter facts and business defaults for the letter tests (GBP, EUR, INR at 2 minor units).</summary>
internal static class LetterSamples
{
    public static readonly IBusinessDefaults Defaults = new LetterDefaults(Snapshot(LetterTriggers.All));

    public static BusinessDefaultsSnapshot Snapshot(IEnumerable<string> triggers) => new(
        new CurrencyTable(new Dictionary<string, int> { ["GBP"] = 2, ["EUR"] = 2, ["INR"] = 2 }),
        new Dictionary<MarketCode, MarketDefaults>(),
        new LengthRule(10, 1000),
        new LengthRule(1, 4000),
        new LengthRule(1, 4000),
        [],
        ["Photo"],
        ["Pdf"],
        10_485_760,
        3,
        triggers.ToHashSet(StringComparer.Ordinal),
        30);

    public static ApprovedLetterFacts Approved() =>
        new(ClaimNumber.Normalize("UK-MOT-000123"), new MarketCode("UK"), Guid.NewGuid(), "Priya Fernsby", new Money(1_250m, new Currency("GBP")));

    public static DeclinedLetterFacts Declined(string reasonCode, string explanation) =>
        new(ClaimNumber.Normalize("IE-MOT-000210"), new MarketCode("IE"), Guid.NewGuid(), "Aoife Byrne", reasonCode, explanation);

    public static PaymentConfirmedLetterFacts Payment(PayeeType payee, string currency, decimal gross, decimal excess, decimal net)
    {
        var code = new Currency(currency);
        return new(
            ClaimNumber.Normalize("IN-MOT-000201"),
            new MarketCode("IN"),
            payee,
            Guid.NewGuid(),
            payee == PayeeType.Repairer ? "Northside Motors" : "Arjun Mehta",
            new Money(gross, code),
            new Money(excess, code),
            new Money(net, code),
            "SIM-IN-MOT-000201-1");
    }
}

/// <summary>A fixed <see cref="IBusinessDefaults"/> over one snapshot.</summary>
internal sealed class LetterDefaults(BusinessDefaultsSnapshot snapshot) : IBusinessDefaults
{
    public BusinessDefaultsSnapshot Current { get; } = snapshot;
}
