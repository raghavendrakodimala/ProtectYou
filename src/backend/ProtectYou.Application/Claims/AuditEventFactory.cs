using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.Documents;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Claims;

/// <summary>
/// Builds the one <see cref="AuditEvent"/> of a command (CP-7, LLD-2.10, ADR-0004, HLD-6.4). For a claim event it
/// copies the Domain's type, reason, <see cref="AuditSummary"/> and <see cref="LinkedEntity"/> unchanged, uses the
/// command's pre-allocated <see cref="ClaimDomainEvent.AuditEventId"/> as the id and the claim's new version as
/// <c>claim_version</c> (LD-03, LD-04). For the append events and <see cref="AuditEventType.DuplicateRecorded"/>, which
/// have no <see cref="ClaimDomainEvent"/>, it builds the summary itself with one
/// <c>new AuditSummaryBuilder(ctx.Defaults.Currencies)</c> per summary and allocates
/// <c>Guid.CreateVersion7(ctx.Now)</c>. Every event is stamped with <c>ctx.Now</c>. Stateless; never registered in DI.
/// <c>NotificationFailed</c> is written by <c>LetterWriter</c> (T3.08a).
/// </summary>
public static class AuditEventFactory
{
    /// <summary>The audit event of a versioned claim command.</summary>
    /// <param name="claim">The claim after the command (its <see cref="Claim.Version"/> is the new version).</param>
    /// <param name="domainEvent">The event the command returned.</param>
    /// <param name="actor">The acting staff member.</param>
    /// <param name="ctx">The command's context.</param>
    /// <returns>The audit row.</returns>
    /// <exception cref="InvalidOperationException">The event carries no audit event id (<see cref="Guid.Empty"/>).</exception>
    public static AuditEvent ForClaimEvent(Claim claim, ClaimDomainEvent domainEvent, Actor actor, CommandContext ctx)
    {
        ArgumentNullException.ThrowIfNull(claim);
        ArgumentNullException.ThrowIfNull(domainEvent);
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(ctx);

        if (domainEvent.AuditEventId == Guid.Empty)
        {
            throw new InvalidOperationException($"The {domainEvent.Type} event carries no audit event id.");
        }

        return AuditEvent.Create(
            domainEvent.AuditEventId,
            claim.Id,
            domainEvent.Type,
            actor.UserId,
            ctx.Now,
            claim.Version,
            domainEvent.Summary,
            domainEvent.Reason,
            domainEvent.Link,
            relatedEventId: null);
    }

    /// <summary>The <see cref="AuditEventType.FileNoteAdded"/> event of a new file note (empty summary, linked to the note).</summary>
    /// <param name="note">The new note.</param>
    /// <param name="actor">The author.</param>
    /// <param name="ctx">The command's context.</param>
    /// <returns>The audit row.</returns>
    public static AuditEvent FileNoteAdded(FileNote note, Actor actor, CommandContext ctx)
    {
        ArgumentNullException.ThrowIfNull(note);
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(ctx);

        var summary = new AuditSummaryBuilder(ctx.Defaults.Currencies).Build();
        return Append(note.ClaimId, AuditEventType.FileNoteAdded, actor, summary, new LinkedEntity(LinkedEntityType.FileNote, note.Id), ctx);
    }

    /// <summary>
    /// The <see cref="AuditEventType.RepairerMessageSent"/> (outbound) or <see cref="AuditEventType.RepairerReplyLogged"/>
    /// (inbound) event of a new message: repairer id and, only when there are attachments, their document ids.
    /// </summary>
    /// <param name="message">The new message, with its attachments.</param>
    /// <param name="actor">The staff member who sent or logged it.</param>
    /// <param name="ctx">The command's context.</param>
    /// <returns>The audit row.</returns>
    public static AuditEvent RepairerMessage(Message message, Actor actor, CommandContext ctx)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(ctx);

        var type = message.Direction switch
        {
            MessageDirection.Outbound => AuditEventType.RepairerMessageSent,
            MessageDirection.Inbound => AuditEventType.RepairerReplyLogged,
            _ => throw new ArgumentOutOfRangeException(nameof(message), message.Direction, "The message direction is not defined."),
        };

        var builder = new AuditSummaryBuilder(ctx.Defaults.Currencies).Code(AuditFields.RepairerId, message.RepairerId!.Value);
        if (message.Attachments.Count > 0)
        {
            builder.Code(AuditFields.AttachmentDocumentIds, message.Attachments.Select(static a => a.DocumentId).ToArray());
        }

        return Append(message.ClaimId, type, actor, builder.Build(), new LinkedEntity(LinkedEntityType.Message, message.Id), ctx);
    }

    /// <summary>
    /// S3: the <see cref="AuditEventType.ClaimantEmailSent"/> event of a manual claimant email (empty summary, linked to the
    /// message; it never bumps the claim version).
    /// </summary>
    /// <param name="message">The new claimant email.</param>
    /// <param name="actor">The staff member who sent it.</param>
    /// <param name="ctx">The command's context.</param>
    /// <returns>The audit row.</returns>
    public static AuditEvent ClaimantEmailSent(Message message, Actor actor, CommandContext ctx)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(ctx);

        var summary = new AuditSummaryBuilder(ctx.Defaults.Currencies).Build();
        return Append(message.ClaimId, AuditEventType.ClaimantEmailSent, actor, summary, new LinkedEntity(LinkedEntityType.Message, message.Id), ctx);
    }

    /// <summary>The <see cref="AuditEventType.DocumentAttached"/> event of a new document: its type and size.</summary>
    /// <param name="document">The new document record.</param>
    /// <param name="actor">The uploader.</param>
    /// <param name="ctx">The command's context.</param>
    /// <returns>The audit row.</returns>
    public static AuditEvent DocumentAttached(DocumentRecord document, Actor actor, CommandContext ctx)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(ctx);

        var summary = new AuditSummaryBuilder(ctx.Defaults.Currencies)
            .Code(AuditFields.DocumentType, document.Type)
            .Code(AuditFields.SizeBytes, document.SizeBytes)
            .Build();
        return Append(document.ClaimId, AuditEventType.DocumentAttached, actor, summary, new LinkedEntity(LinkedEntityType.Document, document.Id), ctx);
    }

    /// <summary>
    /// The <see cref="AuditEventType.DuplicateRecorded"/> event written on the original of a Duplicate close (FR-32,
    /// FR-109): the duplicate's claim number, linked to the duplicate, related to its <c>Closed</c> event; the original's
    /// version is not changed (SME-05).
    /// </summary>
    /// <param name="original">The original, as locked and re-read inside the transaction.</param>
    /// <param name="duplicate">The claim closed as Duplicate.</param>
    /// <param name="closedEventId">The id of the duplicate's <c>Closed</c> audit event.</param>
    /// <param name="actor">The staff member who closed the duplicate.</param>
    /// <param name="ctx">The command's context.</param>
    /// <returns>The audit row.</returns>
    public static AuditEvent DuplicateRecorded(DuplicateCandidate original, Claim duplicate, Guid closedEventId, Actor actor, CommandContext ctx)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(duplicate);
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(ctx);

        var summary = new AuditSummaryBuilder(ctx.Defaults.Currencies)
            .Code(AuditFields.DuplicateClaimNumber, duplicate.Number.Value)
            .Build();
        return AuditEvent.Create(
            Guid.CreateVersion7(ctx.Now),
            original.ClaimId,
            AuditEventType.DuplicateRecorded,
            actor.UserId,
            ctx.Now,
            claimVersion: null,
            summary,
            reason: null,
            new LinkedEntity(LinkedEntityType.Claim, duplicate.Id),
            closedEventId);
    }

    private static AuditEvent Append(Guid claimId, AuditEventType type, Actor actor, AuditSummary summary, LinkedEntity link, CommandContext ctx) =>
        AuditEvent.Create(
            Guid.CreateVersion7(ctx.Now),
            claimId,
            type,
            actor.UserId,
            ctx.Now,
            claimVersion: null,
            summary,
            reason: null,
            link,
            relatedEventId: null);
}
