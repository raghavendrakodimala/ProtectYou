using System.Data;
using Microsoft.EntityFrameworkCore;
using ProtectYou.Application.Caseload;
using ProtectYou.Application.Reference;
using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.Documents;
using ProtectYou.Domain.Identity;
using ProtectYou.Domain.Policy;
using ProtectYou.Domain.RepairerNetwork;
using ProtectYou.Infrastructure.Persistence;
using DomainPolicy = ProtectYou.Domain.Policy.Policy;

namespace ProtectYou.Infrastructure.Caseload;

/// <summary>
/// The read model of one claim (design.md "Read-port signatures (G-2)", LLD-6 E11 row; H55). Scoped, on the request's
/// <see cref="WorkbenchDbContext"/>, <c>AsNoTracking</c>. <see cref="GetSummaryExtrasAsync"/> runs two statements,
/// whatever the claim holds: one projection with correlated subqueries (the five section counts, the last change, the
/// two <c>audit_events</c> facts of H55) and one for the payee names.
/// </summary>
/// <param name="context">The request's context.</param>
public sealed class EfClaimReadModel(WorkbenchDbContext context) : IClaimReadModel
{
    /// <summary>
    /// The stored shape of an Approved event whose <c>coverageAlert</c> fact is true (LLD-2.10 "Stored jsonb shape": the
    /// value is a JSON string). A constant built from <see cref="AuditFields.CoverageAlert"/>, never from input.
    /// </summary>
    private static readonly string CoverageAlertContained = "{\"facts\":{\"" + AuditFields.CoverageAlert + "\":\"true\"}}";

    /// <inheritdoc />
    public async Task<Guid?> FindClaimIdAsync(ClaimNumber number, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(number);

        return await context.Set<Claim>().AsNoTracking()
            .Where(c => c.Number == number)
            .Select(c => (Guid?)c.Id)
            .SingleOrDefaultAsync(ct);
    }

    /// <inheritdoc />
    public async Task<DocumentRow> GetDocumentAsync(Guid claimId, Guid documentId, CancellationToken ct)
    {
        var row = await context.Set<DocumentRecord>().AsNoTracking()
            .Where(d => d.Id == documentId && d.ClaimId == claimId)
            .Join(
                context.Users.AsNoTracking(),
                d => d.UploadedBy,
                u => u.Id,
                (d, u) => new DocumentRow(
                    d.Id,
                    d.Type,
                    d.OriginalFileName,
                    d.SizeBytes,
                    d.ContentType,
                    new UserRef(u.Id, u.DisplayName),
                    d.UploadedAt))
            .SingleOrDefaultAsync(ct);
        return row ?? throw new InvalidOperationException("The document row does not exist.");
    }

    /// <inheritdoc />
    public async Task<DocumentContentRef?> FindDocumentContentAsync(Guid claimId, Guid documentId, CancellationToken ct) =>
        await context.Set<DocumentRecord>().AsNoTracking()
            .Where(d => d.Id == documentId && d.ClaimId == claimId)
            .Select(d => new DocumentContentRef(d.StorageKey, d.ContentType, d.OriginalFileName, d.SizeBytes))
            .SingleOrDefaultAsync(ct);

    /// <inheritdoc />
    public async Task<MessageRow> GetMessageAsync(Guid claimId, Guid messageId, CancellationToken ct)
    {
        var message = await (
            from m in context.Set<Message>().AsNoTracking()
            where m.ClaimId == claimId && m.Id == messageId
            join u in context.Users.AsNoTracking() on m.RecordedBy equals u.Id
            select new { m.Id, m.Direction, m.Subject, m.Text, m.RecordedBy, RecorderName = u.DisplayName, m.OccurredAt })
            .SingleOrDefaultAsync(ct)
            ?? throw new InvalidOperationException("The message to describe does not exist.");
        var documentIds = await context.Set<Message>().AsNoTracking()
            .Where(m => m.Id == messageId)
            .SelectMany(m => m.Attachments, (m, a) => a.DocumentId)
            .ToListAsync(ct);
        var documents = documentIds.Count == 0
            ? []
            : await DocumentRowsAsync(context.Set<DocumentRecord>().AsNoTracking().Where(d => documentIds.Contains(d.Id)), ct);
        return new MessageRow(
            message.Id,
            message.Direction,
            message.Subject,
            message.Text,
            new UserRef(message.RecordedBy, message.RecorderName),
            message.OccurredAt,
            [.. documents.OrderBy(d => d.UploadedAt).ThenBy(d => d.Id)]);
    }

    /// <inheritdoc />
    public async Task<FileNoteRow> GetFileNoteAsync(Guid claimId, Guid noteId, CancellationToken ct) =>
        await (
            from n in context.Set<FileNote>().AsNoTracking()
            join u in context.Users.AsNoTracking() on n.AuthorId equals u.Id
            where n.ClaimId == claimId && n.Id == noteId
            select new FileNoteRow(n.Id, n.Text, new UserRef(u.Id, u.DisplayName), n.CreatedAt))
            .SingleOrDefaultAsync(ct)
        ?? throw new InvalidOperationException("The file note to describe does not exist.");

    /// <inheritdoc />
    public async Task<ClaimSummaryExtras> GetSummaryExtrasAsync(Claim claim, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(claim);

        // R3-1: two statements, so one REPEATABLE READ transaction, opened only when none is open (E11's snapshot and CP-7's
        // unit of work already hold one).
        if (context.Database.CurrentTransaction is not null)
        {
            return await ReadExtrasAsync(claim, ct);
        }

        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var extras = await ReadExtrasAsync(claim, ct);
        await transaction.CommitAsync(ct);
        return extras;
    }

    private async Task<ClaimSummaryExtras> ReadExtrasAsync(Claim claim, CancellationToken ct)
    {

        var id = claim.Id;
        var events = context.Set<AuditEvent>().AsNoTracking();
        var claims = context.Set<Claim>().AsNoTracking();

        var row = await (
            from c in claims
            where c.Id == id
            join p in context.Policies.AsNoTracking() on c.PolicyId equals p.Id
            join h in context.Policyholders.AsNoTracking() on p.PolicyholderId equals h.Id
            select new
            {
                p.PolicyNumber,
                PolicyholderName = h.Name,
                p.SumInsured,
                p.RiskObject,
                AssigneeName = context.Users.Where(u => u.Id == c.AssigneeId).Select(u => u.DisplayName).FirstOrDefault(),
                LastAt = events.Where(a => a.ClaimId == id)
                    .OrderByDescending(a => a.OccurredAt).ThenByDescending(a => EF.Property<long>(a, "Sequence"))
                    .Select(a => (DateTimeOffset?)a.OccurredAt).FirstOrDefault(),
                LastActorId = events.Where(a => a.ClaimId == id)
                    .OrderByDescending(a => a.OccurredAt).ThenByDescending(a => EF.Property<long>(a, "Sequence"))
                    .Select(a => a.ActorId).FirstOrDefault(),
                LastActorName = context.Users.Where(u => u.Id == events.Where(a => a.ClaimId == id)
                        .OrderByDescending(a => a.OccurredAt).ThenByDescending(a => EF.Property<long>(a, "Sequence"))
                        .Select(a => a.ActorId).FirstOrDefault())
                    .Select(u => u.DisplayName).FirstOrDefault(),
                LastType = events.Where(a => a.ClaimId == id)
                    .OrderByDescending(a => a.OccurredAt).ThenByDescending(a => EF.Property<long>(a, "Sequence"))
                    .Select(a => (AuditEventType?)a.Type).FirstOrDefault(),
                ClosedAt = c.Status == ClaimStatus.Closed
                    ? events.Where(a => a.ClaimId == id && a.Type == AuditEventType.Closed)
                        .OrderByDescending(a => a.OccurredAt).ThenByDescending(a => EF.Property<long>(a, "Sequence"))
                        .Select(a => (DateTimeOffset?)a.OccurredAt).FirstOrDefault()
                    : null,
                CoverageOverridden = c.Status == ClaimStatus.Approved
                    && events.Where(a => a.ClaimId == id && a.Type == AuditEventType.Approved)
                        .OrderByDescending(a => a.OccurredAt).ThenByDescending(a => EF.Property<long>(a, "Sequence"))
                        .Select(a => EF.Functions.JsonContains(a.Summary, CoverageAlertContained))
                        .FirstOrDefault(),
                DuplicateOfNumber = claims.Where(o => o.Id == c.Closure!.DuplicateOfClaimId).Select(o => o.Number).FirstOrDefault(),
                Payments = context.Set<Payment>().Count(x => EF.Property<Guid>(x, "ClaimId") == id),
                Documents = context.Set<DocumentRecord>().Count(d => d.ClaimId == id),
                Messages = context.Set<Message>().Count(m => m.ClaimId == id),
                FileNotes = context.Set<FileNote>().Count(n => n.ClaimId == id),
                Letters = context.Set<Letter>().Count(l => l.ClaimId == id),
            })
            .SingleAsync(ct);

        // R5-4: each arm filters on the payee ids of its own type, so an id is never matched in the wrong table.
        var repairerIds = PayeeIds(claim, PayeeType.Repairer);
        var vendorIds = PayeeIds(claim, PayeeType.Vendor);
        var names = await context.Set<Repairer>().AsNoTracking().Where(r => repairerIds.Contains(r.Id)).Select(r => new { r.Id, r.Name })
            .Concat(context.Set<Vendor>().AsNoTracking().Where(v => vendorIds.Contains(v.Id)).Select(v => new { v.Id, v.Name }))
            .ToListAsync(ct);

        var assignee = claim.AssigneeId is { } assigneeId && row.AssigneeName is { } assigneeName
            ? new UserRef(assigneeId, assigneeName)
            : null;

        LastChange? lastChange = null;
        if (row.LastAt is { } at && row.LastType is { } type)
        {
            UserRef? by = null;
            if (row.LastActorId is { } actorId)
            {
                by = new UserRef(actorId, row.LastActorName ?? throw new InvalidOperationException("The actor of an audit event is missing."));
            }

            lastChange = new LastChange(by, at, type);
        }

        var risk = row.RiskObject;
        return new ClaimSummaryExtras(
            row.PolicyNumber,
            row.PolicyholderName,
            row.SumInsured,
            new RiskObjectRecord(risk.Kind, risk.Registration, risk.Make, risk.Model, risk.Address),
            assignee,
            lastChange,
            row.ClosedAt,
            row.CoverageOverridden,
            new SectionCounts(row.Payments, row.Documents, row.Messages, row.FileNotes, row.Letters),
            row.DuplicateOfNumber,
            names.ToDictionary(n => n.Id, n => n.Name));
    }

    private static Guid[] PayeeIds(Claim claim, PayeeType type) =>
        [.. claim.Payments.Where(p => p.PayeeType == type).Select(p => p.PayeeId).Distinct()];

    // ---- T5.07: the claim detail lists (E15, E17 to E20) -------------------------------------------------------------

    /// <inheritdoc />
    public async Task<IReadOnlyList<DocumentRow>> GetDocumentsAsync(Guid claimId, CancellationToken ct) =>
        await DocumentRowsAsync(context.Set<DocumentRecord>().AsNoTracking().Where(d => d.ClaimId == claimId), ct);

    /// <inheritdoc />
    public async Task<IReadOnlyList<MessageThreadRow>> GetMessageThreadsAsync(Guid claimId, CancellationToken ct)
    {
        // R3-1: messages, repairers, attachments and their documents are several statements: one REPEATABLE READ
        // transaction, opened only when none is open.
        if (context.Database.CurrentTransaction is not null)
        {
            return await ReadThreadsAsync(claimId, ct);
        }

        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var threads = await ReadThreadsAsync(claimId, ct);
        await transaction.CommitAsync(ct);
        return threads;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<FileNoteRow>> GetFileNotesAsync(Guid claimId, CancellationToken ct)
    {
        var rows = await (
            from n in context.Set<FileNote>().AsNoTracking()
            where n.ClaimId == claimId
            join u in context.Users.AsNoTracking() on n.AuthorId equals u.Id
            orderby n.CreatedAt descending, n.Id descending
            select new { n.Id, n.Text, n.AuthorId, AuthorName = u.DisplayName, n.CreatedAt })
            .ToListAsync(ct);
        return [.. rows.Select(r => new FileNoteRow(r.Id, r.Text, new UserRef(r.AuthorId, r.AuthorName), r.CreatedAt))];
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<LetterSummaryRow>> GetLettersAsync(Guid claimId, CancellationToken ct) =>
        await context.Set<Letter>().AsNoTracking()
            .Where(l => l.ClaimId == claimId)
            .OrderByDescending(l => l.CreatedAt).ThenByDescending(l => l.Id)
            .Select(l => new LetterSummaryRow(l.Id, l.TemplateKey, l.RecipientType, l.RecipientName, l.Subject, l.CreatedAt, l.TriggerAuditEventId))
            .ToListAsync(ct);

    /// <inheritdoc />
    public async Task<LetterRow?> GetLetterAsync(Guid claimId, Guid letterId, CancellationToken ct) =>
        await context.Set<Letter>().AsNoTracking()
            .Where(l => l.ClaimId == claimId && l.Id == letterId)
            .Select(l => new LetterRow(
                l.Id, l.TemplateKey, l.RecipientType, l.RecipientName, l.Channel, l.Subject, l.Body, l.Status, l.CreatedAt, l.TriggerAuditEventId))
            .SingleOrDefaultAsync(ct);

    private async Task<List<DocumentRow>> DocumentRowsAsync(IQueryable<DocumentRecord> documents, CancellationToken ct)
    {
        var rows = await (
            from d in documents
            join u in context.Users.AsNoTracking() on d.UploadedBy equals u.Id
            orderby d.UploadedAt descending, d.Id descending
            select new { d.Id, d.Type, d.OriginalFileName, d.SizeBytes, d.ContentType, d.UploadedBy, UploaderName = u.DisplayName, d.UploadedAt })
            .ToListAsync(ct);
        return [.. rows.Select(r => new DocumentRow(
            r.Id, r.Type, r.OriginalFileName, r.SizeBytes, r.ContentType, new UserRef(r.UploadedBy, r.UploaderName), r.UploadedAt))];
    }

    private async Task<IReadOnlyList<MessageThreadRow>> ReadThreadsAsync(Guid claimId, CancellationToken ct)
    {
        var messages = await (
            from m in context.Set<Message>().AsNoTracking()
            where m.ClaimId == claimId
            join u in context.Users.AsNoTracking() on m.RecordedBy equals u.Id
            orderby m.OccurredAt, m.Sequence
            select new { m.Id, m.Sequence, m.RepairerId, m.Direction, m.Subject, m.Text, m.RecordedBy, RecorderName = u.DisplayName, m.OccurredAt })
            .ToListAsync(ct);
        if (messages.Count == 0)
        {
            return [];
        }

        var repairerIds = messages.Where(m => m.RepairerId is not null).Select(m => m.RepairerId!.Value).Distinct().ToArray();
        var repairers = await context.Set<Repairer>().AsNoTracking().Where(r => repairerIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, ct);

        var messageIds = messages.Select(m => m.Id).ToArray();
        var links = await context.Set<Message>().AsNoTracking()
            .Where(m => messageIds.Contains(m.Id))
            .SelectMany(m => m.Attachments, (m, a) => new { MessageId = m.Id, a.DocumentId })
            .ToListAsync(ct);
        var documentIds = links.Select(l => l.DocumentId).Distinct().ToArray();
        var documents = documentIds.Length == 0
            ? []
            : (await DocumentRowsAsync(context.Set<DocumentRecord>().AsNoTracking().Where(d => documentIds.Contains(d.Id)), ct)).ToDictionary(d => d.Id);

        // Attachments of one message: oldest upload first, then id (the design fixes no order inside a message).
        var attachments = links
            .GroupBy(l => l.MessageId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<DocumentRow>)[.. g.Select(l => documents[l.DocumentId]).OrderBy(d => d.UploadedAt).ThenBy(d => d.Id)]);

        return [.. messages
            .GroupBy(m => m.RepairerId) // a null key is the one claimant thread (S3, LD-32)
            .Select(g =>
            {
                var repairer = g.Key is { } repairerId ? repairers[repairerId] : null;
                var latest = g.Last();
                return (Latest: latest, Row: new MessageThreadRow(
                    repairer is null ? RecipientType.Claimant : RecipientType.Repairer,
                    repairer is null ? null : new RepairerRecord(repairer.Id, repairer.Name, repairer.Type.ToString(), repairer.Market.Value),
                    repairer is not null && latest.Direction == MessageDirection.Inbound,
                    [.. g.Select(m => new MessageRow(
                        m.Id,
                        m.Direction,
                        m.Subject,
                        m.Text,
                        new UserRef(m.RecordedBy, m.RecorderName),
                        m.OccurredAt,
                        attachments.GetValueOrDefault(m.Id) ?? []))]));
            })
            .OrderByDescending(t => t.Latest.OccurredAt).ThenByDescending(t => t.Latest.Sequence)
            .Select(t => t.Row)];
    }
}
