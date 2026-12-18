using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Infrastructure.Configuration;
using ProtectYou.Infrastructure.Logging;

namespace ProtectYou.Infrastructure.Persistence;

/// <summary>
/// The idempotency records in <c>platform.idempotency_records</c> on the request's <see cref="WorkbenchDbContext"/>
/// (LD-05, SA-02, SA-Q1, CP-3, CP-7, CP-8; "T3.09 blocker ruling" items 1 and 2). Scoped; shares the context, and so the
/// open transaction, with <see cref="EfUnitOfWork"/>. Holds the outcome reference only, never a body. Also runs the
/// start-up cleanup (<see cref="PurgeExpiredAsync"/>), which is not part of the port.
/// </summary>
/// <param name="context">The request's context.</param>
/// <param name="time">The clock of record ids, <c>created_at</c> and the cleanup cut-off.</param>
/// <param name="options">The validated business defaults (<c>ReplayWindowHours</c>).</param>
/// <param name="logger">The logger of the cleanup.</param>
public sealed class EfIdempotencyStore(
    WorkbenchDbContext context,
    TimeProvider time,
    IOptions<BusinessDefaultsOptions> options,
    ILogger<EfIdempotencyStore> logger) : IIdempotencyStore
{
    private const int FirstSuccessStatus = 200;
    private const int LastSuccessStatus = 299;

    private const string PaymentColumn = "Payment";
    private const string FileNoteColumn = "FileNote";
    private const string MessageColumn = "Message";
    private const string DocumentColumn = "Document";

    /// <inheritdoc />
    public async Task<IdempotencyOutcome?> FindAsync(Guid actorId, string key, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(key);

        // Untracked, so the CP-8 re-lookup after a cleared tracker reads committed rows only; no age filter (ruling item 0).
        var record = await context.Set<IdempotencyRecord>()
            .AsNoTracking()
            .SingleOrDefaultAsync(r => r.ActorId == actorId && r.IdempotencyKey == key, ct);
        if (record is null)
        {
            return null;
        }

        return new IdempotencyOutcome(
            record.FingerprintHash,
            record.ResponseStatus,
            record.ClaimId,
            record.ClaimNumber is { } number ? ClaimNumber.Normalize(number) : null,
            record.ResourceType is { } type ? FromColumn(type) : null,
            record.ResourceRef,
            record.CommittedVersion);
    }

    /// <inheritdoc />
    public void Add(Guid actorId, string key, IdempotencyOutcome outcome)
    {
        // Guard order (ruling item 1): the transaction first, then nulls, then values.
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("No unit-of-work transaction is open.");
        }

        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(outcome);
        ArgumentNullException.ThrowIfNull(outcome.FingerprintHash, nameof(outcome));

        if ((outcome.ResourceType is null) != (outcome.ResourceRef is null))
        {
            throw new ArgumentException("The resource type and reference must both be set or both be null.", nameof(outcome));
        }

        if ((outcome.ClaimId is null) != (outcome.ClaimNumber is null))
        {
            throw new ArgumentException("The claim id and number must both be set or both be null.", nameof(outcome));
        }

        if (outcome.ResponseStatus is < FirstSuccessStatus or > LastSuccessStatus)
        {
            throw new ArgumentOutOfRangeException(nameof(outcome), "Only a successful outcome (200-299) is stored.");
        }

        var resourceType = outcome.ResourceType is { } type ? ToColumn(type) : null;

        var now = time.GetUtcNow();
        context.Add(new IdempotencyRecord(
            Guid.CreateVersion7(now),
            actorId,
            key,
            outcome.FingerprintHash,
            outcome.ResponseStatus,
            outcome.ClaimId,
            outcome.ClaimNumber?.Value,
            resourceType,
            outcome.ResourceRef,
            outcome.CommittedVersion,
            now));
    }

    /// <summary>
    /// Deletes every record older than <c>ReplayWindowHours</c> in one statement (<c>ix_idempotency_created</c>), outside
    /// any unit-of-work transaction, and logs <see cref="PersistenceLog.IdempotencyRecordsPurged"/> once with the count
    /// only (also when it is 0). Run only at start-up, inside the step-4b seed switch (LD-05; ruling items 0 and 2).
    /// </summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The number of records deleted.</returns>
    public async Task<int> PurgeExpiredAsync(CancellationToken ct)
    {
        var cutoff = time.GetUtcNow().AddHours(-options.Value.ReplayWindowHours);
        var count = await context.Set<IdempotencyRecord>()
            .Where(r => r.CreatedAt < cutoff)
            .ExecuteDeleteAsync(ct);
        PersistenceLog.IdempotencyRecordsPurged(logger, count);
        return count;
    }

    private static string ToColumn(IdempotencyResourceType type) => type switch
    {
        IdempotencyResourceType.Payment => PaymentColumn,
        IdempotencyResourceType.FileNote => FileNoteColumn,
        IdempotencyResourceType.Message => MessageColumn,
        IdempotencyResourceType.Document => DocumentColumn,
        _ => throw new ArgumentOutOfRangeException(nameof(type), "The resource type is not defined."),
    };

    private static IdempotencyResourceType FromColumn(string column) => column switch
    {
        PaymentColumn => IdempotencyResourceType.Payment,
        FileNoteColumn => IdempotencyResourceType.FileNote,
        MessageColumn => IdempotencyResourceType.Message,
        DocumentColumn => IdempotencyResourceType.Document,
        _ => throw new InvalidOperationException("A stored idempotency record has an unknown resource type."),
    };
}
