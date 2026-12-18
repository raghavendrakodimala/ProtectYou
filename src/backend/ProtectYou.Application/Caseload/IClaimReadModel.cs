using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Policy;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Caseload;

/// <summary>
/// Port to the facts of one claim that are not on the aggregate (design.md "Read-port signatures (G-2)"; LLD-6 E11 row;
/// CQRS-lite, HLD-3.3). Implemented in Infrastructure by <c>EfClaimReadModel</c> (scoped, <c>AsNoTracking</c>, on the
/// request's context). T5.07, T7.01, T7.03, T7.04 and T7.05 add the members the design marks with their task.
/// </summary>
public interface IClaimReadModel
{
    /// <summary>Finds a claim's id by its number (read endpoints).</summary>
    /// <param name="number">The normalized claim number.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The id, or null when no claim has that number (the endpoint then answers 404 <c>CLAIM_NOT_FOUND</c>).</returns>
    Task<Guid?> FindClaimIdAsync(ClaimNumber number, CancellationToken ct);

    /// <summary>The read-model half of E11: the facts that are not on the aggregate.</summary>
    /// <param name="claim">The loaded claim.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The extras. A fixed number of statements, whatever the claim holds (NFR-12h).</returns>
    Task<ClaimSummaryExtras> GetSummaryExtrasAsync(Claim claim, CancellationToken ct);

    // ---- T5.07: the claim detail lists (E15, E17 to E20). Orders per LLD-6 "Claim detail lists" (R4-3). ----

    /// <summary>E15: every document row of the claim, message attachments included.</summary>
    /// <param name="claimId">The claim id.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The documents, <c>uploaded_at</c> descending then <c>id</c> descending.</returns>
    Task<IReadOnlyList<DocumentRow>> GetDocumentsAsync(Guid claimId, CancellationToken ct);

    /// <summary>E17: one thread per repairer with messages, with attachments.</summary>
    /// <param name="claimId">The claim id.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>
    /// The threads by their latest message (<c>occurred_at</c> then <c>sequence</c>) descending; the messages of a thread
    /// <c>occurred_at</c> then <c>sequence</c> ascending.
    /// </returns>
    Task<IReadOnlyList<MessageThreadRow>> GetMessageThreadsAsync(Guid claimId, CancellationToken ct);

    /// <summary>E18: the file notes of the claim.</summary>
    /// <param name="claimId">The claim id.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The notes, <c>created_at</c> descending then <c>id</c> descending.</returns>
    Task<IReadOnlyList<FileNoteRow>> GetFileNotesAsync(Guid claimId, CancellationToken ct);

    /// <summary>E19: the letters of the claim.</summary>
    /// <param name="claimId">The claim id.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The letters, <c>created_at</c> descending then <c>id</c> descending.</returns>
    Task<IReadOnlyList<LetterSummaryRow>> GetLettersAsync(Guid claimId, CancellationToken ct);

    /// <summary>E20: one letter of the claim.</summary>
    /// <param name="claimId">The claim id.</param>
    /// <param name="letterId">The letter id.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The letter, or null when the claim has no such letter (the endpoint answers 404 <c>LETTER_NOT_FOUND</c>).</returns>
    Task<LetterRow?> GetLetterAsync(Guid claimId, Guid letterId, CancellationToken ct);

    // ---- T7.01 / T7.03: the append describe steps. ----

    /// <summary>
    /// One file note of a claim, for the append's describe step (T7.01). One statement, so it opens no transaction and
    /// runs on the unit-of-work transaction inside CP-7 and as a plain read in a replay.
    /// </summary>
    /// <param name="claimId">The claim's id.</param>
    /// <param name="noteId">The note's id.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The note with its author.</returns>
    /// <exception cref="InvalidOperationException">The row is missing (it runs only for a row this request or the replayed record created).</exception>
    Task<FileNoteRow> GetFileNoteAsync(Guid claimId, Guid noteId, CancellationToken ct);

    /// <summary>The one document row of a claim; the append describe step (T7.03).</summary>
    /// <param name="claimId">The claim's id.</param>
    /// <param name="documentId">The document's id.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The row.</returns>
    /// <exception cref="InvalidOperationException">The row is missing: it runs only for a row this request or a replayed record created.</exception>
    Task<DocumentRow> GetDocumentAsync(Guid claimId, Guid documentId, CancellationToken ct);

    /// <summary>E16: where one document of a claim is stored and how it is served (T7.04).</summary>
    /// <param name="claimId">The claim's id.</param>
    /// <param name="documentId">The document's id.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The storage reference, or null when the claim has no such document (the endpoint answers 404 <c>DOCUMENT_NOT_FOUND</c>, SEC-09).</returns>
    Task<DocumentContentRef?> FindDocumentContentAsync(Guid claimId, Guid documentId, CancellationToken ct);

    /// <summary>The one message of a claim with its attachments; the append describe step (T7.05, G-2).</summary>
    /// <param name="claimId">The claim's id.</param>
    /// <param name="messageId">The message's id.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The row.</returns>
    /// <exception cref="InvalidOperationException">The row is missing: it runs only for a row this request or a replayed record created.</exception>
    Task<MessageRow> GetMessageAsync(Guid claimId, Guid messageId, CancellationToken ct);
}

/// <summary>One document's storage reference for a download (G-2).</summary>
/// <param name="StorageKey">The server-generated storage key.</param>
/// <param name="ContentType">The stored content type (derived from the detected kind).</param>
/// <param name="OriginalFileName">The normalised original file name.</param>
/// <param name="SizeBytes">The size in bytes.</param>
public sealed record DocumentContentRef(string StorageKey, string ContentType, string OriginalFileName, long SizeBytes);

/// <summary>One claim's facts that are not on the aggregate (P4 data carrier; design.md G-2).</summary>
/// <param name="PolicyNumber">The policy number.</param>
/// <param name="PolicyholderName">The policyholder's name.</param>
/// <param name="SumInsured">The sum insured, when the policy has one.</param>
/// <param name="RiskObject">The insured risk object.</param>
/// <param name="Assignee">The assignee, when assigned.</param>
/// <param name="LastChange">The claim's latest audit event, when it has one.</param>
/// <param name="ClosedAt">H55: <c>occurred_at</c> of the latest <c>Closed</c> event, only when the status is Closed.</param>
/// <param name="CoverageOverridden">
/// H55: the status is Approved and the latest <c>Approved</c> event's <c>coverageAlert</c> fact is true (R3-5).
/// </param>
/// <param name="SectionCounts">LD-21.</param>
/// <param name="DuplicateOfClaimNumber">
/// The number of the original claim of a Duplicate closure. <b>Not in the approved G-2 text</b> (design gap, raised to
/// <c>lead-engineer</c>): <c>ClosureDto.DuplicateOfClaimNumber</c> needs a number and the aggregate holds only an id.
/// </param>
/// <param name="PayeeNames">
/// Names of the Repairer and Vendor payees of the claim's payments, by payee id. <b>Not in the approved G-2 text</b>
/// (design gap, raised to <c>lead-engineer</c>): <c>PaymentSummaryDto.PayeeName</c> needs them and the aggregate holds only ids.
/// A claimant payee's name comes from the aggregate.
/// </param>
public sealed record ClaimSummaryExtras(
    string PolicyNumber,
    string PolicyholderName,
    Money? SumInsured,
    RiskObjectRecord RiskObject,
    UserRef? Assignee,
    LastChange? LastChange,
    DateTimeOffset? ClosedAt,
    bool CoverageOverridden,
    SectionCounts SectionCounts,
    ClaimNumber? DuplicateOfClaimNumber,
    IReadOnlyDictionary<Guid, string> PayeeNames);

/// <summary><c>RiskObjectDto</c> as a read record: the kind is the Domain enum.</summary>
/// <param name="Kind">The risk object kind.</param>
/// <param name="Registration">Vehicle registration.</param>
/// <param name="Make">Vehicle make.</param>
/// <param name="Model">Vehicle model.</param>
/// <param name="Address">Property address.</param>
public sealed record RiskObjectRecord(RiskObjectKind Kind, string? Registration, string? Make, string? Model, string? Address);

/// <summary><c>SectionCountsDto</c> without the suffix (LD-21).</summary>
/// <param name="Payments">Payments of the claim.</param>
/// <param name="Documents">Every document row, message attachments included.</param>
/// <param name="Messages">Every message in every repairer thread.</param>
/// <param name="FileNotes">File notes.</param>
/// <param name="Letters">Letters.</param>
public sealed record SectionCounts(int Payments, int Documents, int Messages, int FileNotes, int Letters);

/// <summary><c>LastChangeDto</c> without the suffix (LD-03, FR-113).</summary>
/// <param name="By">The acting staff member; null for an event with no actor.</param>
/// <param name="At">When it happened.</param>
/// <param name="EventType">The audit event type.</param>
public sealed record LastChange(UserRef? By, DateTimeOffset At, AuditEventType EventType);
