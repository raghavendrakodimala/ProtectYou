using System.Globalization;
using ProtectYou.Application.Common;
using ProtectYou.Application.Reference;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Claims;

/// <summary>
/// E33: requests a payment (SQ-04, P1, LD-02, LD-19) through <see cref="CommandPipeline"/> (G-1 use-case shape). The
/// payee is built in the "load" step from reference data (A-T2.09 P-3); the aggregate's <c>RequestPayment</c> is the
/// "act" step; the response is the claim summary, with 201 and the payment number as the created resource (R1-2).
/// </summary>
/// <param name="pipeline">The command pipeline.</param>
/// <param name="reference">The reference data (repairer and vendor payees).</param>
/// <param name="assembler">The claim summary assembler.</param>
public sealed class RequestPayment(CommandPipeline pipeline, IReferenceData reference, ClaimSummaryAssembler assembler)
{
    /// <summary>Runs the command.</summary>
    /// <param name="envelope">The bound route claim, key, fingerprint and expected version.</param>
    /// <param name="instruction">What is asked to pay.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The outcome with the claim summary.</returns>
    public Task<CommandOutcome<ClaimSummary>> ExecuteAsync(
        CommandEnvelope envelope, PaymentInstruction instruction, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        ArgumentNullException.ThrowIfNull(instruction);

        return pipeline.ExecuteVersionedAsync(envelope, new Steps(instruction, reference, assembler), ct);
    }

    /// <summary>The payee loaded in the "load" step; null when its id is unknown in reference data (P-3).</summary>
    /// <param name="Payee">The payee, or null.</param>
    private readonly record struct PreparedPayee(PayeeInfo? Payee);

    private sealed class Steps(PaymentInstruction instruction, IReferenceData reference, ClaimSummaryAssembler assembler)
        : IVersionedCommandSteps<PreparedPayee, ClaimSummary>
    {
        public async Task<Result<PreparedPayee>> PrepareAsync(LoadedClaim loaded, Actor actor, CancellationToken ct) =>
            Result<PreparedPayee>.Success(new PreparedPayee(await PayeeLookup.FindAsync(reference, loaded, instruction, ct)));

        public Result<ClaimDomainEvent?> Act(LoadedClaim loaded, PreparedPayee prepared, Actor actor, CommandContext ctx)
        {
            var result = loaded.Claim.RequestPayment(actor, instruction, prepared.Payee, loaded.Terms, ctx);
            return result.IsSuccess
                ? Result<ClaimDomainEvent?>.Success(result.Value)
                : Result<ClaimDomainEvent?>.Failure(result.Error);
        }

        public Task<ClaimSummary> DescribeAsync(LoadedClaim loaded, Actor actor, DateTimeOffset now, CancellationToken ct) =>
            assembler.AssembleAsync(loaded, actor, now, ct);

        public CreatedResource? Created(LoadedClaim loaded, ClaimDomainEvent domainEvent) =>
            new(
                IdempotencyResourceType.Payment,
                loaded.Claim.Payments.Single(p => p.Id == domainEvent.Link!.EntityId).Number.ToString(CultureInfo.InvariantCulture));
    }
}
