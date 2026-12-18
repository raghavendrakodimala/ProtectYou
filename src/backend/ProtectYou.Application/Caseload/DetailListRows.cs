using ProtectYou.Application.Reference;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.Documents;

namespace ProtectYou.Application.Caseload;

// Read records of the claim detail lists E15 and E17 to E20 (T5.07; design.md "Read-port signatures (G-2)": each record is
// its wire DTO with the Dto suffix dropped, members in the same order, Domain enums for code strings).

/// <summary>A document of the claim (<c>DocumentDto</c>; E15 and the attachments of E17).</summary>
/// <param name="Id">The document id.</param>
/// <param name="DocumentType">The document type.</param>
/// <param name="OriginalFileName">The file name as uploaded.</param>
/// <param name="SizeBytes">The size in bytes.</param>
/// <param name="ContentType">The stored content type.</param>
/// <param name="UploadedBy">Who uploaded it.</param>
/// <param name="UploadedAt">When it was uploaded.</param>
public sealed record DocumentRow(
    Guid Id,
    DocumentType DocumentType,
    string OriginalFileName,
    long SizeBytes,
    string ContentType,
    UserRef UploadedBy,
    DateTimeOffset UploadedAt);

/// <summary>One thread of the claim (<c>MessageThreadDto</c>; E17): a repairer thread or, S3 (LD-32), the claimant thread.</summary>
/// <param name="RecipientType">Repairer or Claimant.</param>
/// <param name="Repairer">The repairer of the thread; null exactly for the claimant thread.</param>
/// <param name="AwaitingReply">Whether the thread's latest message (by <c>occurred_at</c>, <c>sequence</c>) is inbound; always false for the claimant thread.</param>
/// <param name="Messages">The messages, oldest first.</param>
public sealed record MessageThreadRow(RecipientType RecipientType, RepairerRecord? Repairer, bool AwaitingReply, IReadOnlyList<MessageRow> Messages);

/// <summary>A message (<c>MessageDto</c>).</summary>
/// <param name="Id">The message id.</param>
/// <param name="Direction">The direction.</param>
/// <param name="Subject">The subject; null for a repairer message (S3, LD-32).</param>
/// <param name="Text">The text.</param>
/// <param name="RecordedBy">Who recorded it.</param>
/// <param name="OccurredAt">When it happened.</param>
/// <param name="Attachments">The attached documents.</param>
public sealed record MessageRow(
    Guid Id,
    MessageDirection Direction,
    string? Subject,
    string Text,
    UserRef RecordedBy,
    DateTimeOffset OccurredAt,
    IReadOnlyList<DocumentRow> Attachments);

/// <summary>A file note (<c>FileNoteDto</c>; E18).</summary>
/// <param name="Id">The note id.</param>
/// <param name="Text">The text.</param>
/// <param name="Author">The author.</param>
/// <param name="CreatedAt">When it was written.</param>
public sealed record FileNoteRow(Guid Id, string Text, UserRef Author, DateTimeOffset CreatedAt);

/// <summary>A letter in the list (<c>LetterSummaryDto</c>; E19).</summary>
/// <param name="Id">The letter id.</param>
/// <param name="TemplateKey">The template.</param>
/// <param name="RecipientType">The recipient type.</param>
/// <param name="RecipientName">The recipient's name.</param>
/// <param name="Subject">The rendered subject.</param>
/// <param name="CreatedAt">When it was produced.</param>
/// <param name="TriggerAuditEventId">The audit event that produced it.</param>
public sealed record LetterSummaryRow(
    Guid Id,
    LetterTemplateKey TemplateKey,
    RecipientType RecipientType,
    string RecipientName,
    string Subject,
    DateTimeOffset CreatedAt,
    Guid TriggerAuditEventId);

/// <summary>A letter in full (<c>LetterDto</c>; E20).</summary>
/// <param name="Id">The letter id.</param>
/// <param name="TemplateKey">The template.</param>
/// <param name="RecipientType">The recipient type.</param>
/// <param name="RecipientName">The recipient's name.</param>
/// <param name="Channel">The channel (LD-28).</param>
/// <param name="Subject">The stored rendered subject.</param>
/// <param name="Body">The stored rendered body.</param>
/// <param name="Status">The status (LD-28).</param>
/// <param name="CreatedAt">When it was produced.</param>
/// <param name="TriggerAuditEventId">The audit event that produced it.</param>
public sealed record LetterRow(
    Guid Id,
    LetterTemplateKey TemplateKey,
    RecipientType RecipientType,
    string RecipientName,
    LetterChannel Channel,
    string Subject,
    string Body,
    LetterStatus Status,
    DateTimeOffset CreatedAt,
    Guid TriggerAuditEventId);
