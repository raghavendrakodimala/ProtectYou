namespace ProtectYou.Domain.Communications;

/// <summary>
/// A document attached to a repairer message (LLD-2.3, M-11, A-T1.05), stored as a row of
/// <c>communications.message_attachments</c> owned by its <see cref="Message"/>. A persisted value object (H54-1 P2):
/// value-equal by <see cref="DocumentId"/>, which is safe because <see cref="Message.AttachDocuments"/> refuses a
/// repeated document id and runs only once per message (M-11 review R6-3). Created only by
/// <see cref="Message.AttachDocuments"/>.
/// </summary>
public sealed record MessageAttachment
{
    /// <summary>For EF Core materialization only (LD-15).</summary>
    private MessageAttachment()
    {
    }

    /// <summary>Creates the attachment of one document (M-11).</summary>
    /// <param name="documentId">Identifier of the attached document.</param>
    internal MessageAttachment(Guid documentId)
    {
        DocumentId = documentId;
    }

    /// <summary>Identifier of the attached document.</summary>
    public Guid DocumentId { get; }
}
