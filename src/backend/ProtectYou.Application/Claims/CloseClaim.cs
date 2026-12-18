using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Claims;

/// <summary>
/// E28 Close (SQ-05 and its note; T6–T9; INV-16; "Pipeline signatures (G-1)"). A scoped use case that builds its steps and
/// runs them through <see cref="CommandPipeline.ExecuteVersionedAsync{TPrepared, TResponse}"/>. The Domain
/// (<see cref="Claim.Close"/>) owns every rule; this class only loads the duplicate candidate before the transaction
/// (the "load" step, only for a Duplicate close) and, inside the transaction, locks the original's row and re-checks that
/// it is not closed as Duplicate (SAR-1-11, the pipeline's <c>WithinTransactionAsync</c> hook). The pipeline writes the
/// <c>Closed</c> audit event, the Declined letter and the <c>DuplicateRecorded</c> event on the original (LD-16 order).
/// </summary>
/// <param name="pipeline">The command pipeline.</param>
/// <param name="claims">The claim store (candidate lookup and lock).</param>
/// <param name="assembler">The claim summary assembler (the response).</param>
public sealed class CloseClaim(CommandPipeline pipeline, IClaimStore claims, ClaimSummaryAssembler assembler)
{
    /// <summary>Closes the claim named by the envelope.</summary>
    /// <param name="envelope">The bound claim number, idempotency key, fingerprint and expected version.</param>
    /// <param name="request">The outcome and its details (the Api maps <c>CloseRequestDto</c> to it one to one).</param>
    /// <param name="ct">The request token (the pipeline switches to <see cref="CancellationToken.None"/> at CP-7).</param>
    /// <returns>The pipeline outcome: the new claim summary, or the refusal.</returns>
    public Task<CommandOutcome<ClaimSummary>> ExecuteAsync(CommandEnvelope envelope, CloseRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        ArgumentNullException.ThrowIfNull(request);

        return pipeline.ExecuteVersionedAsync(envelope, new Steps(request, claims, assembler), ct);
    }

    /// <summary>What the "load" step reads: the original of a Duplicate close, or null.</summary>
    /// <param name="Original">The candidate as read before the transaction.</param>
    internal readonly record struct Preparation(DuplicateCandidate? Original);

    private sealed class Steps(CloseRequest request, IClaimStore claims, ClaimSummaryAssembler assembler)
        : IVersionedCommandSteps<Preparation, ClaimSummary>
    {
        public async Task<Result<Preparation>> PrepareAsync(LoadedClaim loaded, Actor actor, CancellationToken ct)
        {
            // INV-16: the Domain does not read OriginalClaimNumber; only a Duplicate close loads a candidate (no number sent,
            // or no claim with that number, leaves it null and the Domain answers DUPLICATE_ORIGINAL_INVALID).
            if (request.Outcome != ClosureOutcome.Duplicate || string.IsNullOrWhiteSpace(request.OriginalClaimNumber))
            {
                return Result<Preparation>.Success(new Preparation(null));
            }

            var original = await claims.FindDuplicateCandidateAsync(ClaimNumber.Normalize(request.OriginalClaimNumber), ct);
            return Result<Preparation>.Success(new Preparation(original));
        }

        public Result<ClaimDomainEvent?> Act(LoadedClaim loaded, Preparation prepared, Actor actor, CommandContext ctx)
        {
            var closed = loaded.Claim.Close(actor, request, loaded.Terms, prepared.Original, ctx);
            return closed.IsSuccess
                ? Result<ClaimDomainEvent?>.Success(closed.Value)
                : Result<ClaimDomainEvent?>.Failure(closed.Error);
        }

        public Task<ClaimSummary> DescribeAsync(LoadedClaim loaded, Actor actor, DateTimeOffset now, CancellationToken ct) =>
            assembler.AssembleAsync(loaded, actor, now, ct);

        public async Task<DomainError?> WithinTransactionAsync(
            LoadedClaim loaded,
            Preparation prepared,
            ClaimDomainEvent domainEvent,
            Actor actor,
            CommandContext ctx,
            CancellationToken ct)
        {
            // SAR-1-11: lock the original's row (SELECT ... FOR UPDATE, no version bump) and re-read it, so its outcome is
            // current while the lock is held. Gone, or already closed as Duplicate: refuse; the pipeline rolls back.
            // The pipeline adds DuplicateRecorded after this hook, in the same transaction.
            if (domainEvent.DuplicateOriginal is not { } original)
            {
                return null;
            }

            var locked = await claims.LockDuplicateCandidateAsync(original.ClaimId, ct);
            return locked is null || locked.CurrentOutcome == ClosureOutcome.Duplicate
                ? DomainErrors.DuplicateOriginalInvalid()
                : null;
        }
    }
}
