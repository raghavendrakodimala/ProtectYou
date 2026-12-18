using ProtectYou.Application.Caseload;
using ProtectYou.Application.Common;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Claims.Flags;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Claims;

/// <summary>
/// Builds the <see cref="ClaimSummary"/> of a loaded claim for E11 and for every versioned command response (CP-7;
/// design.md "Read-port signatures (G-2)", LLD-6 E11 row, HLD-5.5). The Domain half comes from the aggregate; the read
/// half from <see cref="IClaimReadModel"/>; the flags from <see cref="IFlagFactsQuery"/>. It never opens a transaction
/// (R1-3 (a)): inside CP-7 it runs on the unit-of-work transaction, so it reads its own writes.
/// </summary>
/// <param name="readModel">The read model.</param>
/// <param name="flags">The flag query.</param>
/// <param name="defaults">The business defaults.</param>
public sealed class ClaimSummaryAssembler(IClaimReadModel readModel, IFlagFactsQuery flags, IBusinessDefaults defaults)
{
    /// <summary>Assembles the summary of <paramref name="loaded"/> as <paramref name="viewer"/> sees it.</summary>
    /// <param name="loaded">The claim and its policy terms.</param>
    /// <param name="viewer">The signed-in staff member.</param>
    /// <param name="now">The instant of the read.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The summary.</returns>
    public async Task<ClaimSummary> AssembleAsync(LoadedClaim loaded, Actor viewer, DateTimeOffset now, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(loaded);
        ArgumentNullException.ThrowIfNull(viewer);

        var claim = loaded.Claim;
        var terms = loaded.Terms;
        var snapshot = defaults.Current;
        var today = BusinessCalendar.Today(now, snapshot.Markets[claim.Market]);

        var extras = await readModel.GetSummaryExtrasAsync(claim, ct);
        var flagList = await flags.GetFlagsAsync(claim.Id, FlagEvaluationContext.Create(now, today, snapshot), ct);

        var financials = claim.Financials(terms);

        // S4 (DOM-102): from the loaded aggregate and terms, so E11 keeps its fixed statement count.
        var advisory = snapshot.InMotorSurveyorThreshold is { } threshold
            && new SurveyorAdvisoryRule(threshold).Applies(
                claim.Status, terms.Market, terms.Line, financials.Indemnity.Reserve, terms.Excess);
        var closure = ToClosure(claim, extras);
        var claimant = claim.Claimant;

        return new ClaimSummary(
            claim.Number,
            claim.Version,
            today,
            claim.Status,
            claim.Closure?.Outcome,
            closure,
            extras.Assignee,
            claim.FollowUpDate,
            claim.ReopenCount,
            claim.ReportedAt,
            ClaimAge.Days(claim.ReportedAt, today),
            new LossRecord(claim.Loss.Description, claim.Loss.DateOfLoss, claim.Loss.Location),
            new PolicyRecord(
                extras.PolicyNumber,
                terms.Line,
                terms.Market,
                terms.Currency,
                terms.InceptionDate,
                terms.ExpiryDate,
                terms.CancellationDate,
                terms.Excess,
                financials.RemainingExcess,
                extras.SumInsured,
                extras.PolicyholderName),
            new ClaimantRecord(claimant.Id, claimant.Name, claimant.Phone, claimant.Email, claimant.Address),
            extras.RiskObject,
            new FinancialsRecord(Figures(financials.Indemnity), Figures(financials.Expense), Figures(financials.Total)),
            extras.SectionCounts,
            flagList,
            CoveragePolicy.IsAlertActive(terms, claim.Loss.DateOfLoss),
            extras.CoverageOverridden,
            financials.ExcessNotYetDeducted,
            advisory,
            [.. AllowedActionsPolicy.For(claim, viewer).Order()],
            [.. claim.ReleasesOnClose().Select(r => new MoneyRelease(r.CostType, Money.Zero(r.Amount.Currency).Subtract(r.Amount)))],
            [.. claim.Payments.OrderByDescending(p => p.Number).Select(p => ToPayment(claim, p, viewer, extras))],
            extras.LastChange);
    }

    private static CostTypeFiguresRecord Figures(CostTypeBalance b) =>
        new(b.Reserve, b.Paid, b.Waiting, b.Outstanding, b.AvailableToPay, b.Incurred, b.Floor);

    private static ClosureRecord? ToClosure(Claim claim, ClaimSummaryExtras extras)
    {
        if (claim.Status != ClaimStatus.Closed || claim.Closure is null)
        {
            return null;
        }

        var closedAt = extras.ClosedAt
            ?? throw new InvalidOperationException("A closed claim has no Closed audit event.");
        var c = claim.Closure;
        return new ClosureRecord(c.Outcome, c.DeclineReason, c.CustomerExplanation, c.ReasonText, extras.DuplicateOfClaimNumber, closedAt);
    }

    private static PaymentSummaryRecord ToPayment(Claim claim, Payment p, Actor viewer, ClaimSummaryExtras extras)
    {
        var retryOf = p.RetryOfPaymentId is { } retryOfId ? claim.Payments.Single(x => x.Id == retryOfId).Number : (int?)null;
        var retriedBy = claim.Payments.FirstOrDefault(x => x.RetryOfPaymentId == p.Id)?.Number;
        var name = p.PayeeType == PayeeType.Claimant
            ? claim.Claimant.Name
            : extras.PayeeNames.TryGetValue(p.PayeeId, out var found)
                ? found
                : throw new InvalidOperationException("The payee of a payment was not found.");

        return new PaymentSummaryRecord(
            p.Number,
            p.CostType,
            p.PayeeType,
            p.PayeeId,
            name,
            p.IsWaiting() ? PayeeMask.Digits(p.PayeeId) : null,
            p.ExpenseLabel?.ToString(),
            p.Gross,
            p.ExcessApplied,
            p.Net,
            p.Status,
            p.IsAwaitingApproval(),
            p.RequestedAt,
            p.ConfirmedAt,
            p.Reference,
            retryOf,
            retriedBy,
            [.. AllowedActionsPolicy.ForPayment(claim, p, viewer).Order()],
            AllowedActionsPolicy.RetryUnavailableReason(claim, p));
    }
}
