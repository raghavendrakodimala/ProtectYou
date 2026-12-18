using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.Documents;
using ProtectYou.Domain.RepairerNetwork;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Domain.Tests.Support;

namespace ProtectYou.Domain.Tests.Communications;

/// <summary>
/// Message attachments as a Domain value type (T2.15a; design.md M-11, A-T1.05; LLD-2.3 <see cref="Message.Attachments"/>,
/// <see cref="MessageAttachment"/>, <see cref="Message.AttachDocuments"/>; INV-46; US-46, US-47; DOM-27, DOM-30,
/// DOM-31): the documents are attached once, in order; a second call, an empty list, a document of another claim, a
/// repeated document id, or more than <c>MaxDocumentsPerMessage</c> documents is a programming error
/// (<see cref="InvalidOperationException"/>).
/// </summary>
public sealed class MessageAttachmentTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);
    private static readonly MarketCode Uk = new("UK");
    private static readonly Guid ClaimId = Guid.CreateVersion7(DateTimeOffset.UnixEpoch);
    private static readonly Guid OtherClaimId = Guid.CreateVersion7(DateTimeOffset.UnixEpoch.AddDays(3));
    private static readonly Actor Adjuster = new(Guid.CreateVersion7(DateTimeOffset.UnixEpoch.AddDays(1)), "Ada Adjuster", Role.Adjuster);

    public static TheoryData<MessageDirection> Directions => [MessageDirection.Outbound, MessageDirection.Inbound];

    [Fact]
    public void A_new_message_has_no_attachments()
    {
        Assert.Empty(NewMessage(MessageDirection.Outbound).Attachments);
    }

    [Theory]
    [MemberData(nameof(Directions))]
    public void AttachDocuments_attaches_each_document_in_order(MessageDirection direction)
    {
        var message = NewMessage(direction);
        var documents = new[] { Document(ClaimId), Document(ClaimId), Document(ClaimId) };

        message.AttachDocuments(documents, Defaults());

        Assert.Equal(documents.Select(x => x.Id), message.Attachments.Select(x => x.DocumentId));
    }

    [Fact]
    public void AttachDocuments_accepts_up_to_the_configured_limit()
    {
        var message = NewMessage(MessageDirection.Outbound);

        message.AttachDocuments([Document(ClaimId)], Defaults(maxDocumentsPerMessage: 1));

        Assert.Single(message.Attachments);
    }

    [Fact]
    public void A_second_call_throws_and_keeps_the_first_attachments()
    {
        var message = NewMessage(MessageDirection.Outbound);
        var first = Document(ClaimId);
        message.AttachDocuments([first], Defaults());

        Assert.Throws<InvalidOperationException>(() => message.AttachDocuments([Document(ClaimId)], Defaults()));

        Assert.Equal(first.Id, Assert.Single(message.Attachments).DocumentId);
    }

    [Fact]
    public void An_empty_list_throws()
    {
        var message = NewMessage(MessageDirection.Outbound);

        Assert.Throws<InvalidOperationException>(() => message.AttachDocuments([], Defaults()));
        Assert.Empty(message.Attachments);
    }

    [Fact]
    public void A_document_of_another_claim_throws_and_attaches_nothing()
    {
        var message = NewMessage(MessageDirection.Outbound);

        Assert.Throws<InvalidOperationException>(
            () => message.AttachDocuments([Document(ClaimId), Document(OtherClaimId)], Defaults()));
        Assert.Empty(message.Attachments);
    }

    [Fact]
    public void A_repeated_document_id_throws_and_attaches_nothing()
    {
        var message = NewMessage(MessageDirection.Outbound);
        var document = Document(ClaimId);

        Assert.Throws<InvalidOperationException>(() => message.AttachDocuments([document, document], Defaults()));
        Assert.Empty(message.Attachments);
    }

    [Fact]
    public void More_than_MaxDocumentsPerMessage_throws_and_attaches_nothing()
    {
        var message = NewMessage(MessageDirection.Outbound);
        var documents = new[] { Document(ClaimId), Document(ClaimId), Document(ClaimId), Document(ClaimId) };

        Assert.Throws<InvalidOperationException>(() => message.AttachDocuments(documents, Defaults()));
        Assert.Empty(message.Attachments);
    }

    [Fact]
    public void Document_limit_is_the_configured_value()
    {
        var message = NewMessage(MessageDirection.Outbound);

        Assert.Throws<InvalidOperationException>(
            () => message.AttachDocuments([Document(ClaimId), Document(ClaimId)], Defaults(maxDocumentsPerMessage: 1)));
    }

    [Fact]
    public void Null_arguments_are_programming_errors()
    {
        var message = NewMessage(MessageDirection.Outbound);

        Assert.Throws<ArgumentNullException>(() => message.AttachDocuments(null!, Defaults()));
        Assert.Throws<ArgumentNullException>(() => message.AttachDocuments([Document(ClaimId)], null!));
        Assert.Throws<ArgumentNullException>(() => message.AttachDocuments([null!], Defaults()));
        Assert.Empty(message.Attachments);
    }

    [Fact]
    public void Attachments_of_the_same_document_are_value_equal()
    {
        var document = Document(ClaimId);
        var one = NewMessage(MessageDirection.Outbound);
        var two = NewMessage(MessageDirection.Inbound);

        one.AttachDocuments([document], Defaults());
        two.AttachDocuments([document], Defaults());

        Assert.Equal(one.Attachments[0], two.Attachments[0]);
        Assert.NotSame(one.Attachments[0], two.Attachments[0]);
    }

    [Fact]
    public void MessageAttachment_is_a_sealed_record_with_a_get_only_document_id()
    {
        var type = typeof(MessageAttachment);
        var property = type.GetProperty(nameof(MessageAttachment.DocumentId))!;

        Assert.True(type.IsSealed);
        Assert.NotNull(type.GetMethod("<Clone>$"));
        Assert.Null(property.SetMethod);
        Assert.DoesNotContain(type.GetConstructors(), c => c.IsPublic);
    }

    private static Message NewMessage(MessageDirection direction)
    {
        var ctx = new CommandContext(Now, DateOnly.FromDateTime(Now.UtcDateTime), Defaults());
        var repairer = PrivateAccess.Create<Repairer>();
        PrivateAccess.Set(repairer, nameof(Repairer.Id), Guid.CreateVersion7());
        PrivateAccess.Set(repairer, nameof(Repairer.Name), "Test Repairer");
        PrivateAccess.Set(repairer, nameof(Repairer.Type), RepairerType.MotorRepairer);
        PrivateAccess.Set(repairer, nameof(Repairer.Market), Uk);

        var result = direction == MessageDirection.Outbound
            ? Message.CreateOutbound(ClaimId, Uk, repairer, "Estimate attached.", Adjuster, ctx)
            : Message.LogInbound(ClaimId, Uk, repairer, "Estimate attached.", Adjuster, ctx);
        return result.Value;
    }

    private static DocumentRecord Document(Guid claimId)
    {
        var document = PrivateAccess.Create<DocumentRecord>();
        PrivateAccess.Set(document, nameof(DocumentRecord.Id), Guid.CreateVersion7());
        PrivateAccess.Set(document, nameof(DocumentRecord.ClaimId), claimId);
        return document;
    }

    private static BusinessDefaultsSnapshot Defaults(int maxDocumentsPerMessage = 3)
    {
        var gbp = new Currency("GBP");
        return new BusinessDefaultsSnapshot(
            new CurrencyTable(new Dictionary<string, int> { ["GBP"] = 2 }),
            new Dictionary<MarketCode, MarketDefaults> { [Uk] = new(Uk, gbp, "Utc", 24, 48) },
            new LengthRule(10, 1000),
            new LengthRule(1, 4000),
            new LengthRule(1, 4000),
            [new DeclineReasonDefinition("Other", new HashSet<MarketCode>(), requiresCoverageAlert: false)],
            ["Photo"],
            ["Pdf"],
            maxDocumentBytes: 10_485_760,
            maxDocumentsPerMessage: maxDocumentsPerMessage,
            notificationTriggers: new HashSet<string>(StringComparer.Ordinal) { "Approved" },
            inSettlementDays: 30);
    }
}
