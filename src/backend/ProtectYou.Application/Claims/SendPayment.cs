using ProtectYou.Application.Common;
using ProtectYou.Application.Reference;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Claims;

/// <summary>
/// E34, the "Send" step of a payment (SQ-04, P2; FR-64, FR-69, FR-70). The use case only gathers what the Domain call
/// needs and runs the pipeline: the simulated bank's reference and, for a repairer payee, the repairer's current name
/// for the advice letter (A-T2.09 P-2). An unknown payment number is not checked here: it reaches the Domain, which
/// answers <c>PAYMENT_NOT_FOUND</c> after the role, closed and assignee guards.
/// </summary>
/// <param name="pipeline">The command pipeline.</param>
/// <param name="references">The simulated bank's reference generator.</param>
/// <param name="referenceData">The partner lookup.</param>
/// <param name="assembler">The summary assembler.</param>
public sealed class SendPayment(
    CommandPipeline pipeline,
    IPaymentReferenceGenerator references,
    IReferenceData referenceData,
    ClaimSummaryAssembler assembler)
{
    /// <summary>Sends the payment.</summary>
    /// <param name="envelope">The bound request facts (versioned).</param>
    /// <param name="paymentNumber">The per-claim payment number from the route.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The pipeline outcome.</returns>
    public Task<CommandOutcome<ClaimSummary>> ExecuteAsync(CommandEnvelope envelope, int paymentNumber, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(envelope);

        return pipeline.ExecuteVersionedAsync(envelope, new Steps(paymentNumber, references, referenceData, assembler), ct);
    }

    private readonly record struct Prepared(string Reference, string? RepairerName);

    private sealed class Steps(
        int paymentNumber,
        IPaymentReferenceGenerator references,
        IReferenceData referenceData,
        ClaimSummaryAssembler assembler) : IVersionedCommandSteps<Prepared, ClaimSummary>
    {
        public int? OwnSendPaymentNumber => paymentNumber;

        public async Task<Result<Prepared>> PrepareAsync(LoadedClaim loaded, Actor actor, CancellationToken ct)
        {
            // The generator needs a number from 1; a number below it cannot name a payment, so the Domain refuses
            // before the (then unused) reference is read.
            var reference = references.NextReference(loaded.Claim.Number, Math.Max(paymentNumber, 1));

            string? repairerName = null;
            var payment = loaded.Claim.Payments.SingleOrDefault(p => p.Number == paymentNumber);
            if (payment is { PayeeType: PayeeType.Repairer })
            {
                repairerName = (await referenceData.FindPartnerAsync(PayeeType.Repairer, payment.PayeeId, ct))?.Name;
            }

            return Result<Prepared>.Success(new Prepared(reference, repairerName));
        }

        public Result<ClaimDomainEvent?> Act(LoadedClaim loaded, Prepared prepared, Actor actor, CommandContext ctx) =>
            loaded.Claim.SendPayment(actor, paymentNumber, prepared.Reference, prepared.RepairerName, loaded.Terms, ctx);

        public Task<ClaimSummary> DescribeAsync(LoadedClaim loaded, Actor actor, DateTimeOffset now, CancellationToken ct) =>
            assembler.AssembleAsync(loaded, actor, now, ct);
    }
}
