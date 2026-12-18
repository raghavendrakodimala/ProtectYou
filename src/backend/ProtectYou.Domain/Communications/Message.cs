using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Documents;
using ProtectYou.Domain.RepairerNetwork;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Communications;

/// <summary>
/// A message in a repairer thread (LLD-2.3); append-only. Persistence shape (T1.01, LD-15); factories
/// <see cref="CreateOutbound"/>, <see cref="LogInbound"/> and the pre-upload check <see cref="CheckAttachmentCount"/>
/// (T2.15); its documents are set once by <see cref="AttachDocuments"/> (T2.15a, M-11). A message does not change the claim: it is accepted in every claim status, closed included (INV-05).
/// </summary>
public sealed class Message
{
    /// <summary>Wire field name reported in a <c>TEXT_LENGTH_INVALID</c> refusal (E38/E39 form field <c>text</c>).</summary>
    private const string TextField = "text";

    /// <summary>Wire field name of the claimant email subject in a <c>TEXT_LENGTH_INVALID</c> refusal (E45).</summary>
    private const string SubjectField = "subject";

    private readonly List<MessageAttachment> attachments = [];

    /// <summary>For EF Core materialization only (LD-15).</summary>
    private Message()
    {
    }

    /// <summary>Identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>Database identity that orders two messages with the same instant (LD-13).</summary>
    public long Sequence { get; private set; }

    /// <summary>The claim the message belongs to.</summary>
    public Guid ClaimId { get; private set; }

    /// <summary>Who the message is addressed to or came from: a repairer (the default) or, in S3, the claimant (FR-142).</summary>
    public RecipientType RecipientType { get; private set; } = RecipientType.Repairer;

    /// <summary>The repairer of the thread; null exactly for a claimant email (S3, <c>ck_msg_recipient</c>).</summary>
    public Guid? RepairerId { get; private set; }

    /// <summary>The subject line; set only for a claimant email (S3), null for a repairer message.</summary>
    public string? Subject { get; private set; }

    /// <summary>Outbound or inbound.</summary>
    public MessageDirection Direction { get; private set; }

    /// <summary>Message text.</summary>
    public string Text { get; private set; } = null!;

    /// <summary>The staff member who recorded the message.</summary>
    public Guid RecordedBy { get; private set; }

    /// <summary>When the message was sent or received.</summary>
    public DateTimeOffset OccurredAt { get; private set; }

    /// <summary>Documents attached to the message (M-11), in the order they were attached.</summary>
    public IReadOnlyList<MessageAttachment> Attachments => attachments;

    /// <summary>
    /// Creates a message sent to a repairer (LLD-2.3, FR-79, FR-80, DOM-30, DOM-31). Checks, in order: the actor is an
    /// adjuster (INV-04, SAR-1-15, <c>ROLE_NOT_PERMITTED</c>); the repairer serves the claim's market (INV-38,
    /// <c>RECIPIENT_NOT_ALLOWED</c> with argument <c>market</c>); the text is inside
    /// <see cref="BusinessDefaultsSnapshot.MessageText"/> (INV-37, <c>TEXT_LENGTH_INVALID</c> with field <c>text</c>).
    /// The id is <c>Guid.CreateVersion7(ctx.Now)</c> (LD-04); recorded by the actor at the request's instant.
    /// </summary>
    /// <param name="claimId">The claim the message belongs to.</param>
    /// <param name="claimMarket">The claim's market.</param>
    /// <param name="to">The repairer the message is sent to.</param>
    /// <param name="text">The entered text; null counts as missing.</param>
    /// <param name="actor">The signed-in staff member.</param>
    /// <param name="ctx">The command context.</param>
    /// <returns>The message, or the refusal.</returns>
    /// <exception cref="ArgumentNullException">A reference argument other than <paramref name="text"/> is null.</exception>
    public static Result<Message> CreateOutbound(
        Guid claimId,
        MarketCode claimMarket,
        Repairer to,
        string? text,
        Actor actor,
        CommandContext ctx) =>
        Create(claimId, claimMarket, to, text, actor, ctx, MessageDirection.Outbound);

    /// <summary>
    /// Logs a reply received from a repairer (LLD-2.3, FR-81, FR-82, DOM-31), with the same checks in the same order
    /// as <see cref="CreateOutbound"/>: role (INV-04), repairer of the claim's market (INV-38), text length (INV-37).
    /// </summary>
    /// <param name="claimId">The claim the message belongs to.</param>
    /// <param name="claimMarket">The claim's market.</param>
    /// <param name="from">The repairer the reply came from.</param>
    /// <param name="text">The entered text; null counts as missing.</param>
    /// <param name="actor">The signed-in staff member who logs the reply.</param>
    /// <param name="ctx">The command context.</param>
    /// <returns>The message, or the refusal.</returns>
    /// <exception cref="ArgumentNullException">A reference argument other than <paramref name="text"/> is null.</exception>
    public static Result<Message> LogInbound(
        Guid claimId,
        MarketCode claimMarket,
        Repairer from,
        string? text,
        Actor actor,
        CommandContext ctx) =>
        Create(claimId, claimMarket, from, text, actor, ctx, MessageDirection.Inbound);

    /// <summary>
    /// Creates a manual email to the claimant (S3; US-68, FR-142, DOM-79), recorded as sent (simulated). Checks, in order:
    /// the actor is an adjuster (INV-04, <c>ROLE_NOT_PERMITTED</c>); the subject, then the text, are inside
    /// <see cref="BusinessDefaultsSnapshot.MessageText"/> (INV-37, <c>TEXT_LENGTH_INVALID</c> with field <c>subject</c> or
    /// <c>text</c>). The message is outbound with no repairer, and a claimant reply is never simulated, so it can never owe a
    /// reply (FR-143). It is accepted in every claim status (INV-05).
    /// </summary>
    /// <param name="claimId">The claim the email belongs to.</param>
    /// <param name="subject">The entered subject; null counts as missing.</param>
    /// <param name="text">The entered text; null counts as missing.</param>
    /// <param name="actor">The signed-in staff member.</param>
    /// <param name="ctx">The command context.</param>
    /// <returns>The message, or the refusal.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="actor"/> or <paramref name="ctx"/> is null.</exception>
    public static Result<Message> CreateClaimantEmail(Guid claimId, string? subject, string? text, Actor actor, CommandContext ctx)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(ctx);

        if (!actor.IsAdjuster())
        {
            return Result<Message>.Failure(DomainErrors.RoleNotPermitted());
        }

        var boundedSubject = BoundedText.Create(subject, ctx.Defaults.MessageText, SubjectField);
        if (!boundedSubject.IsSuccess)
        {
            return Result<Message>.Failure(boundedSubject.Error);
        }

        var boundedText = BoundedText.Create(text, ctx.Defaults.MessageText, TextField);
        if (!boundedText.IsSuccess)
        {
            return Result<Message>.Failure(boundedText.Error);
        }

        return Result<Message>.Success(new Message
        {
            Id = Guid.CreateVersion7(ctx.Now),
            ClaimId = claimId,
            RecipientType = RecipientType.Claimant,
            RepairerId = null,
            Subject = boundedSubject.Value.Value,
            Direction = MessageDirection.Outbound,
            Text = boundedText.Value.Value,
            RecordedBy = actor.UserId,
            OccurredAt = ctx.Now,
        });
    }

    /// <summary>
    /// Checks the number of documents of one message before any file is written (INV-46, H49, SQ-09 note): the actor
    /// is an adjuster (INV-04, <c>ROLE_NOT_PERMITTED</c>), then <paramref name="count"/> is at most
    /// <see cref="BusinessDefaultsSnapshot.MaxDocumentsPerMessage"/> (<c>MESSAGE_DOCUMENT_LIMIT_EXCEEDED</c> with
    /// <c>maxDocuments</c>).
    /// </summary>
    /// <param name="actor">The signed-in staff member.</param>
    /// <param name="count">The number of documents the message carries.</param>
    /// <param name="d">The business defaults snapshot.</param>
    /// <returns>Null when allowed; otherwise the refusal.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="actor"/> or <paramref name="d"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is negative.</exception>
    public static DomainError? CheckAttachmentCount(Actor actor, int count, BusinessDefaultsSnapshot d)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(d);
        ArgumentOutOfRangeException.ThrowIfNegative(count);

        if (!actor.IsAdjuster())
        {
            return DomainErrors.RoleNotPermitted();
        }

        return count > d.MaxDocumentsPerMessage
            ? DomainErrors.MessageDocumentLimitExceeded(d.MaxDocumentsPerMessage)
            : null;
    }

    /// <summary>
    /// Attaches the message's documents (LLD-2.3, M-11, INV-46, SQ-09 note): called once, after the files are written
    /// and before the commit. Every user error has already been refused by <see cref="CheckAttachmentCount"/> and
    /// <see cref="DocumentRecord.Create"/>, so each case below is a programming error; the exception carries no
    /// message text, because the Communications module holds no wording (H52, LD-23).
    /// </summary>
    /// <param name="documents">The documents created for this message, in the order they were uploaded.</param>
    /// <param name="d">The business defaults snapshot.</param>
    /// <exception cref="ArgumentNullException"><paramref name="documents"/>, one of its items, or <paramref name="d"/> is null.</exception>
    /// <exception cref="InvalidOperationException">
    /// The attachments were already set; the list is empty; a document belongs to another claim or a document id
    /// repeats; or there are more than <see cref="BusinessDefaultsSnapshot.MaxDocumentsPerMessage"/> documents.
    /// </exception>
    public void AttachDocuments(IReadOnlyList<DocumentRecord> documents, BusinessDefaultsSnapshot d)
    {
        ArgumentNullException.ThrowIfNull(documents);
        ArgumentNullException.ThrowIfNull(d);

        if (attachments.Count > 0)
        {
            throw new InvalidOperationException();
        }

        if (documents.Count == 0)
        {
            throw new InvalidOperationException();
        }

        var seen = new HashSet<Guid>();
        foreach (var document in documents)
        {
            ArgumentNullException.ThrowIfNull(document, nameof(documents));

            if (document.ClaimId != ClaimId)
            {
                throw new InvalidOperationException();
            }

            if (!seen.Add(document.Id))
            {
                throw new InvalidOperationException();
            }
        }

        if (documents.Count > d.MaxDocumentsPerMessage)
        {
            throw new InvalidOperationException();
        }

        foreach (var document in documents)
        {
            attachments.Add(new MessageAttachment(document.Id));
        }
    }

    private static Result<Message> Create(
        Guid claimId,
        MarketCode claimMarket,
        Repairer repairer,
        string? text,
        Actor actor,
        CommandContext ctx,
        MessageDirection direction)
    {
        ArgumentNullException.ThrowIfNull(claimMarket);
        ArgumentNullException.ThrowIfNull(repairer);
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(ctx);

        if (!actor.IsAdjuster())
        {
            return Result<Message>.Failure(DomainErrors.RoleNotPermitted());
        }

        if (repairer.Market != claimMarket)
        {
            return Result<Message>.Failure(DomainErrors.RecipientNotAllowed(claimMarket));
        }

        var bounded = BoundedText.Create(text, ctx.Defaults.MessageText, TextField);
        if (!bounded.IsSuccess)
        {
            return Result<Message>.Failure(bounded.Error);
        }

        return Result<Message>.Success(new Message
        {
            Id = Guid.CreateVersion7(ctx.Now),
            ClaimId = claimId,
            RecipientType = RecipientType.Repairer,
            RepairerId = repairer.Id,
            Direction = direction,
            Text = bounded.Value.Value,
            RecordedBy = actor.UserId,
            OccurredAt = ctx.Now,
        });
    }
}
