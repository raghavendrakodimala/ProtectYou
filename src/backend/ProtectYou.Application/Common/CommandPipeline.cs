using System.Globalization;
using ProtectYou.Application.Claims;
using ProtectYou.Application.Documents;
using ProtectYou.Application.Identity;
using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Common;

/// <summary>
/// Runs CP-3…CP-8 for every versioned command and every append, in the fixed order (design.md "Command pipeline",
/// "Pipeline signatures (G-1)"). CP-1, CP-2 and CP-9 are the Api's. The request token is honoured up to the domain
/// decision; from <see cref="IUnitOfWork.BeginAsync"/> on every call takes <see cref="CancellationToken.None"/> (R8-1).
/// </summary>
public sealed class CommandPipeline(
    ICurrentActor currentActor,
    IClaimStore claims,
    IIdempotencyStore idempotency,
    IUnitOfWork unitOfWork,
    IVersionChangeReader versionChanges,
    IUserDirectory users,
    LetterWriter letters,
    DocumentFiling filing,
    IBusinessDefaults defaults,
    TimeProvider time)
{
    private const int Ok = 200;
    private const int Created = 201;

    private readonly ICurrentActor currentActor = currentActor ?? throw new ArgumentNullException(nameof(currentActor));
    private readonly IClaimStore claims = claims ?? throw new ArgumentNullException(nameof(claims));
    private readonly IIdempotencyStore idempotency = idempotency ?? throw new ArgumentNullException(nameof(idempotency));
    private readonly IUnitOfWork unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    private readonly IVersionChangeReader versionChanges = versionChanges ?? throw new ArgumentNullException(nameof(versionChanges));
    private readonly IUserDirectory users = users ?? throw new ArgumentNullException(nameof(users));
    private readonly LetterWriter letters = letters ?? throw new ArgumentNullException(nameof(letters));
    private readonly DocumentFiling filing = filing ?? throw new ArgumentNullException(nameof(filing));
    private readonly IBusinessDefaults defaults = defaults ?? throw new ArgumentNullException(nameof(defaults));
    private readonly TimeProvider time = time ?? throw new ArgumentNullException(nameof(time));

    /// <summary>Runs a versioned command (CP-3…CP-8; CP-5 applies).</summary>
    /// <exception cref="ArgumentException"><see cref="CommandEnvelope.ExpectedVersion"/> is null.</exception>
    public async Task<CommandOutcome<TResponse>> ExecuteVersionedAsync<TPrepared, TResponse>(
        CommandEnvelope envelope,
        IVersionedCommandSteps<TPrepared, TResponse> steps,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        ArgumentNullException.ThrowIfNull(steps);
        if (envelope.ExpectedVersion is not { } expected)
        {
            throw new ArgumentException("A versioned command needs the expected version.", nameof(envelope));
        }

        var actor = currentActor.Actor;

        // CP-3
        var replay = await ReplayAsync(
            envelope,
            actor,
            (loaded, _, token) => steps.DescribeAsync(loaded, actor, time.GetUtcNow(), token),
            ct);
        if (replay is not null)
        {
            return replay;
        }

        // CP-4
        var loadedClaim = await claims.LoadAsync(envelope.ClaimNumber, ct);
        if (loadedClaim is null)
        {
            return new CommandOutcome<TResponse>.Refused(DomainErrors.ClaimNotFound(envelope.ClaimNumber));
        }

        var claim = loadedClaim.Claim;

        // CP-5
        if (claim.Version != expected)
        {
            return new CommandOutcome<TResponse>.Refused(
                await StaleErrorAsync(loadedClaim, actor, steps.OwnSendPaymentNumber, ct));
        }

        var prepared = await steps.PrepareAsync(loadedClaim, actor, ct);
        if (!prepared.IsSuccess)
        {
            return new CommandOutcome<TResponse>.Refused(prepared.Error);
        }

        // CP-6
        var now = time.GetUtcNow();
        var ctx = BuildContext(claim, now, await ResolveAssigneeAsync(claim, actor, ct));
        var acted = steps.Act(loadedClaim, prepared.Value, actor, ctx);
        if (!acted.IsSuccess)
        {
            return new CommandOutcome<TResponse>.Refused(acted.Error);
        }

        if (acted.Value is not { } domainEvent)
        {
            return new CommandOutcome<TResponse>.Completed(
                await steps.DescribeAsync(loadedClaim, actor, now, ct), Ok, claim.Version, null, CommandCompletion.NoChange);
        }

        var resource = steps.Created(loadedClaim, domainEvent);
        var status = resource is null ? Ok : Created;

        // CP-7
        await unitOfWork.BeginAsync(CancellationToken.None);
        try
        {
            var audit = AuditEventFactory.ForClaimEvent(claim, domainEvent, actor, ctx);
            unitOfWork.Add(audit);
            letters.Write(domainEvent, audit, ctx);
            var refusal = await steps.WithinTransactionAsync(
                loadedClaim, prepared.Value, domainEvent, actor, ctx, CancellationToken.None);
            if (refusal is not null)
            {
                await unitOfWork.RollbackAsync(CancellationToken.None);
                return new CommandOutcome<TResponse>.Refused(refusal);
            }

            if (domainEvent.DuplicateOriginal is { } original)
            {
                unitOfWork.Add(AuditEventFactory.DuplicateRecorded(original, claim, domainEvent.AuditEventId, actor, ctx));
            }

            if (await unitOfWork.SaveAsync(CancellationToken.None) != SaveOutcome.Saved)
            {
                return await VersionedConflictAsync(envelope, actor, steps);
            }

            var response = await steps.DescribeAsync(loadedClaim, actor, now, CancellationToken.None);
            idempotency.Add(
                actor.UserId,
                envelope.IdempotencyKey,
                new IdempotencyOutcome(
                    envelope.FingerprintHash,
                    status,
                    claim.Id,
                    claim.Number,
                    resource?.Type,
                    resource?.Reference,
                    claim.Version));
            if (await unitOfWork.CommitAsync(CancellationToken.None) != SaveOutcome.Saved)
            {
                return await VersionedConflictAsync(envelope, actor, steps);
            }

            return new CommandOutcome<TResponse>.Completed(response, status, claim.Version, resource, CommandCompletion.Committed);
        }
        catch
        {
            await TryRollbackAsync();
            throw;
        }
    }

    /// <summary>Runs an append (CP-3…CP-8; no CP-5, no assignee lookup, never <c>STALE_VERSION</c>).</summary>
    /// <exception cref="ArgumentException"><see cref="CommandEnvelope.ExpectedVersion"/> is not null.</exception>
    public async Task<CommandOutcome<TResponse>> ExecuteAppendAsync<TAct, TResponse>(
        CommandEnvelope envelope,
        IAppendCommandSteps<TAct, TResponse> steps,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        ArgumentNullException.ThrowIfNull(steps);
        if (envelope.ExpectedVersion is not null)
        {
            throw new ArgumentException("An append takes no expected version.", nameof(envelope));
        }

        var actor = currentActor.Actor;
        var committed = false;
        var commitThrew = false;
        try
        {
            // CP-3
            var replay = await ReplayAsync(
                envelope,
                actor,
                (loaded, record, token) => steps.DescribeAsync(
                    loaded,
                    record.ResourceRef ?? throw new InvalidOperationException("A stored append outcome has no resource reference."),
                    time.GetUtcNow(),
                    token),
                ct);
            if (replay is not null)
            {
                return replay;
            }

            // CP-4
            var loadedClaim = await claims.LoadAsync(envelope.ClaimNumber, ct);
            if (loadedClaim is null)
            {
                return new CommandOutcome<TResponse>.Refused(DomainErrors.ClaimNotFound(envelope.ClaimNumber));
            }

            var claim = loadedClaim.Claim;

            // CP-6
            var now = time.GetUtcNow();
            var ctx = BuildContext(claim, now, assignee: null);
            var acted = steps.Act(loadedClaim, actor, ctx);
            if (!acted.IsSuccess)
            {
                return new CommandOutcome<TResponse>.Refused(acted.Error);
            }

            // CP-7
            await unitOfWork.BeginAsync(CancellationToken.None);
            try
            {
                var reference = steps.Stage(acted.Value, unitOfWork, actor, ctx);
                var outcome = await unitOfWork.SaveAsync(CancellationToken.None);
                if (outcome != SaveOutcome.Saved)
                {
                    return await AppendConflictAsync(envelope, actor, steps, outcome);
                }

                var response = await steps.DescribeAsync(loadedClaim, reference, now, CancellationToken.None);
                idempotency.Add(
                    actor.UserId,
                    envelope.IdempotencyKey,
                    new IdempotencyOutcome(
                        envelope.FingerprintHash,
                        Created,
                        claim.Id,
                        claim.Number,
                        steps.ResourceType,
                        reference,
                        null));
                try
                {
                    outcome = await unitOfWork.CommitAsync(CancellationToken.None);
                }
                catch
                {
                    // The database may already have committed the row: keep the file for the orphan sweep.
                    commitThrew = true;
                    throw;
                }

                if (outcome != SaveOutcome.Saved)
                {
                    return await AppendConflictAsync(envelope, actor, steps, outcome);
                }

                committed = true;
                return new CommandOutcome<TResponse>.Completed(
                    response,
                    Created,
                    claim.Version,
                    new CreatedResource(steps.ResourceType, reference),
                    CommandCompletion.Committed);
            }
            catch
            {
                await TryRollbackAsync();
                throw;
            }
        }
        finally
        {
            if (!committed && !commitThrew)
            {
                filing.Discard(steps.WrittenStorageKeys);
            }
        }
    }

    private CommandContext BuildContext(Claim claim, DateTimeOffset now, Actor? assignee)
    {
        var snapshot = defaults.Current;
        return new CommandContext(now, BusinessCalendar.Today(now, snapshot.Markets[claim.Market]), snapshot, assignee);
    }

    private async Task<Actor?> ResolveAssigneeAsync(Claim claim, Actor actor, CancellationToken ct)
    {
        if (claim.AssigneeId is not { } assigneeId)
        {
            return null;
        }

        if (assigneeId == actor.UserId)
        {
            return actor;
        }

        return await users.FindActorAsync(assigneeId, ct)
            ?? throw new InvalidOperationException("The claim's assignee is not a known user.");
    }

    // CP-3, and the CP-8 re-lookup: null when the key is unknown.
    private async Task<CommandOutcome<TResponse>?> ReplayAsync<TResponse>(
        CommandEnvelope envelope,
        Actor actor,
        Func<LoadedClaim, IdempotencyOutcome, CancellationToken, Task<TResponse>> describe,
        CancellationToken ct)
    {
        var record = await idempotency.FindAsync(actor.UserId, envelope.IdempotencyKey, ct);
        if (record is null)
        {
            return null;
        }

        if (!string.Equals(record.FingerprintHash, envelope.FingerprintHash, StringComparison.Ordinal))
        {
            return new CommandOutcome<TResponse>.KeyReused();
        }

        var loaded = await claims.LoadAsync(envelope.ClaimNumber, ct);
        if (loaded is null)
        {
            return new CommandOutcome<TResponse>.Refused(DomainErrors.ClaimNotFound(envelope.ClaimNumber));
        }

        var resource = record.ResourceType is { } type && record.ResourceRef is { } reference
            ? new CreatedResource(type, reference)
            : null;
        return new CommandOutcome<TResponse>.Completed(
            await describe(loaded, record, ct), record.ResponseStatus, loaded.Claim.Version, resource, CommandCompletion.Replayed);
    }

    // CP-5 and the CP-8 stale result: who and when, with the own-send variant when it applies.
    private async Task<DomainError> StaleErrorAsync(LoadedClaim loaded, Actor actor, int? ownSendPaymentNumber, CancellationToken ct)
    {
        var claim = loaded.Claim;
        var change = await versionChanges.GetAsync(claim.Id, claim.Version, ct);
        if (ownSendPaymentNumber is { } number
            && change.EventType == AuditEventType.PaymentSent
            && change.ChangedBy.UserId == actor.UserId
            && change.Link?.EntityId == claim.Payments.SingleOrDefault(p => p.Number == number)?.Id)
        {
            return DomainErrors.StaleVersionOwnSend(claim.Version, change.ChangedBy, change.OccurredAt, number);
        }

        return DomainErrors.StaleVersion(claim.Version, change.ChangedBy, change.OccurredAt);
    }

    // CP-8, versioned: the unit of work has rolled back and cleared the tracker; every read sees committed state.
    private async Task<CommandOutcome<TResponse>> VersionedConflictAsync<TPrepared, TResponse>(
        CommandEnvelope envelope,
        Actor actor,
        IVersionedCommandSteps<TPrepared, TResponse> steps)
    {
        var replay = await ReplayAsync(
            envelope,
            actor,
            (loaded, _, token) => steps.DescribeAsync(loaded, actor, time.GetUtcNow(), token),
            CancellationToken.None);
        if (replay is not null)
        {
            return replay;
        }

        var current = await claims.LoadAsync(envelope.ClaimNumber, CancellationToken.None);
        if (current is null)
        {
            return new CommandOutcome<TResponse>.Refused(DomainErrors.ClaimNotFound(envelope.ClaimNumber));
        }

        return new CommandOutcome<TResponse>.Refused(
            await StaleErrorAsync(current, actor, steps.OwnSendPaymentNumber, CancellationToken.None),
            current.Claim.Version);
    }

    // CP-8, append: only a duplicate key can be answered; an append bumps no version, so a conflict is unexpected.
    private async Task<CommandOutcome<TResponse>> AppendConflictAsync<TAct, TResponse>(
        CommandEnvelope envelope,
        Actor actor,
        IAppendCommandSteps<TAct, TResponse> steps,
        SaveOutcome outcome)
    {
        if (outcome == SaveOutcome.DuplicateIdempotencyKey)
        {
            var replay = await ReplayAsync(
                envelope,
                actor,
                (loaded, record, token) => steps.DescribeAsync(
                    loaded,
                    record.ResourceRef ?? throw new InvalidOperationException("A stored append outcome has no resource reference."),
                    time.GetUtcNow(),
                    token),
                CancellationToken.None);
            if (replay is not null)
            {
                return replay;
            }
        }

        throw new InvalidOperationException(
            string.Create(CultureInfo.InvariantCulture, $"An append failed to save with outcome {outcome} and no stored outcome exists."));
    }

    private async Task TryRollbackAsync()
    {
        try
        {
            await unitOfWork.RollbackAsync(CancellationToken.None);
        }
        catch (InvalidOperationException)
        {
            // Nothing open (the unit of work already rolled back); the original exception is the one to surface.
        }
    }
}
