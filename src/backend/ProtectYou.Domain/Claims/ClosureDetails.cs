using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Domain.Claims;

/// <summary>
/// How a closed claim was closed (LLD-2.2; INV-15, INV-16). Persistence shape (T1.02, LD-15); created only through the
/// factories, which apply the close-detail rules of each outcome (T2.10). The factories set the private setters, so
/// the EF materialization constructor stays the only constructor.
/// </summary>
public sealed record ClosureDetails
{
    /// <summary>The wire field of a Declined close's customer explanation (E28, E-G1).</summary>
    private const string CustomerExplanationField = "customerExplanation";

    /// <summary>The wire field of a Withdrawn or Duplicate close's text (E28, E-G1).</summary>
    private const string TextField = "text";

    /// <summary>For EF Core materialization only (LD-15).</summary>
    private ClosureDetails()
    {
    }

    /// <summary>Closure outcome.</summary>
    public ClosureOutcome Outcome { get; private set; }

    /// <summary>Decline reason code from configuration (Declined only).</summary>
    public string? DeclineReason { get; private set; }

    /// <summary>Explanation given to the customer (Declined only).</summary>
    public string? CustomerExplanation { get; private set; }

    /// <summary>Closure text (Withdrawn and Duplicate).</summary>
    public string? ReasonText { get; private set; }

    /// <summary>The original claim (Duplicate only).</summary>
    public Guid? DuplicateOfClaimId { get; private set; }

    /// <summary>
    /// The details of a Settled close (FR-29): no input. Whether Settled is allowed (status <c>Approved</c>, net
    /// Confirmed Indemnity paid above zero) is the claim's rule (INV-13).
    /// </summary>
    /// <returns>The details.</returns>
    public static ClosureDetails CreateSettled() => new() { Outcome = ClosureOutcome.Settled };

    /// <summary>
    /// The details of a Declined close (INV-15; FR-30, AC-21.2…21.6, AC-27.1), checked in this order: a reason code and
    /// a customer explanation are both given and the code is one of the configured decline reasons
    /// (<c>DECLINE_DETAILS_REQUIRED</c>; a missing explanation gets this code, not the length one) → the reason is not
    /// excluded for the claim's market (<c>DECLINE_REASON_NOT_ALLOWED_IN_MARKET</c>, for example
    /// <c>InformationNotProvided</c> on IN, H42) → a reason that requires a coverage alert is used only while the alert
    /// is active (<c>OUTSIDE_POLICY_PERIOD_NOT_ALLOWED</c>) → the explanation has the configured reason length
    /// (<c>REASON_LENGTH_INVALID</c>, field <c>customerExplanation</c>). The market and alert rules are configuration
    /// (LLD-4 <c>DeclineReasons[]</c>), not code.
    /// </summary>
    /// <param name="reason">The decline reason code; null or white space counts as missing.</param>
    /// <param name="explanation">The explanation for the customer; null or white space counts as missing.</param>
    /// <param name="alertActive">Whether the claim's coverage alert is active.</param>
    /// <param name="market">The claim's market.</param>
    /// <param name="d">The business defaults (decline reasons and the reason length rule).</param>
    /// <returns>The details, or the refusal.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="market"/> or <paramref name="d"/> is null.</exception>
    public static Result<ClosureDetails> CreateDeclined(
        string? reason,
        string? explanation,
        bool alertActive,
        MarketCode market,
        BusinessDefaultsSnapshot d)
    {
        ArgumentNullException.ThrowIfNull(market);
        ArgumentNullException.ThrowIfNull(d);

        var definition = string.IsNullOrWhiteSpace(reason)
            ? null
            : d.DeclineReasons.FirstOrDefault(r => string.Equals(r.Code, reason, StringComparison.Ordinal));
        if (definition is null || string.IsNullOrWhiteSpace(explanation))
        {
            return Result<ClosureDetails>.Failure(DomainErrors.DeclineDetailsRequired());
        }

        if (definition.ExcludedMarkets.Contains(market))
        {
            return Result<ClosureDetails>.Failure(DomainErrors.DeclineReasonNotAllowedInMarket());
        }

        if (definition.RequiresCoverageAlert && !alertActive)
        {
            return Result<ClosureDetails>.Failure(DomainErrors.OutsidePolicyPeriodNotAllowed());
        }

        var text = SharedKernel.ReasonText.Create(explanation, d.Reason, CustomerExplanationField);
        if (!text.IsSuccess)
        {
            return Result<ClosureDetails>.Failure(text.Error);
        }

        return Result<ClosureDetails>.Success(new ClosureDetails
        {
            Outcome = ClosureOutcome.Declined,
            DeclineReason = definition.Code,
            CustomerExplanation = text.Value.Value,
        });
    }

    /// <summary>
    /// The details of a Withdrawn close (INV-16; FR-31, AC-22.1, AC-27.1): text of the configured reason length
    /// (<c>REASON_LENGTH_INVALID</c>, field <c>text</c>).
    /// </summary>
    /// <param name="text">The closure text; null counts as missing.</param>
    /// <param name="rule">The configured reason length rule.</param>
    /// <returns>The details, or the refusal.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="rule"/> is null.</exception>
    public static Result<ClosureDetails> CreateWithdrawn(string? text, LengthRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);

        var reasonText = SharedKernel.ReasonText.Create(text, rule, TextField);
        return reasonText.IsSuccess
            ? Result<ClosureDetails>.Success(new ClosureDetails
            {
                Outcome = ClosureOutcome.Withdrawn,
                ReasonText = reasonText.Value.Value,
            })
            : Result<ClosureDetails>.Failure(reasonText.Error);
    }

    /// <summary>
    /// The details of a Duplicate close (INV-16; FR-32, AC-22.2…22.4, AC-27.1), checked in LLD-2.5 step 5 order: text
    /// of the configured reason length (<c>REASON_LENGTH_INVALID</c>, field <c>text</c>) → an original that exists, is
    /// another claim, is on the same policy and is not currently closed as Duplicate
    /// (<c>DUPLICATE_ORIGINAL_INVALID</c>). An open original, or one closed with another outcome, is valid. Application
    /// locks the original's row and re-checks its outcome before commit (SQ-05 note).
    /// </summary>
    /// <param name="original">The original as loaded by Application, or null when no claim has the entered number.</param>
    /// <param name="self">The id of the claim being closed.</param>
    /// <param name="policyId">The policy id of the claim being closed.</param>
    /// <param name="text">The closure text; null counts as missing.</param>
    /// <param name="rule">The configured reason length rule.</param>
    /// <returns>The details, or the refusal.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="rule"/> is null.</exception>
    public static Result<ClosureDetails> CreateDuplicate(
        DuplicateCandidate? original,
        Guid self,
        Guid policyId,
        string? text,
        LengthRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);

        var reasonText = SharedKernel.ReasonText.Create(text, rule, TextField);
        if (!reasonText.IsSuccess)
        {
            return Result<ClosureDetails>.Failure(reasonText.Error);
        }

        if (original is null
            || original.ClaimId == self
            || original.PolicyId != policyId
            || original.CurrentOutcome == ClosureOutcome.Duplicate)
        {
            return Result<ClosureDetails>.Failure(DomainErrors.DuplicateOriginalInvalid());
        }

        return Result<ClosureDetails>.Success(new ClosureDetails
        {
            Outcome = ClosureOutcome.Duplicate,
            ReasonText = reasonText.Value.Value,
            DuplicateOfClaimId = original.ClaimId,
        });
    }
}
