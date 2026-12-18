using ProtectYou.Application.Caseload;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Claims.Flags;
using ProtectYou.Domain.Policy;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Application.Claims;

/// <summary>
/// The read record of E11 and of every versioned command response (CP-7): <c>ClaimSummaryDto</c> without the suffix, the
/// same members in the same order, with the Domain types of the G-2 read-record rule. The nested records carry the
/// suffix <c>Record</c> where the DTO's name would clash with a Domain type (<c>Policy</c>, <c>Claimant</c>) or is a
/// plain noun; the design does not name them (raised to <c>lead-engineer</c>).
/// </summary>
/// <param name="ClaimNumber">The claim number.</param>
/// <param name="Version">The claim version (the <c>ETag</c>).</param>
/// <param name="BusinessToday">The business date of the read (HLD-6.5).</param>
/// <param name="Status">The status.</param>
/// <param name="Outcome">The closure outcome, when closed.</param>
/// <param name="Closure">The closure, when closed.</param>
/// <param name="Assignee">The assignee, when assigned.</param>
/// <param name="FollowUpDate">The follow-up date.</param>
/// <param name="ReopenCount">How many times the claim was reopened.</param>
/// <param name="ReportedAt">When the claim was reported.</param>
/// <param name="AgeDays">The claim age in days (DOM-37).</param>
/// <param name="Loss">The loss event.</param>
/// <param name="Policy">The policy facts.</param>
/// <param name="Claimant">The claimant.</param>
/// <param name="RiskObject">The risk object.</param>
/// <param name="Financials">The money position.</param>
/// <param name="SectionCounts">LD-21.</param>
/// <param name="Flags">The needs-attention flags, in enum order.</param>
/// <param name="CoverageAlert">Whether the coverage alert is active.</param>
/// <param name="CoverageOverridden">H55 (B3a).</param>
/// <param name="ExcessNotYetDeducted">The H51 warning (LD-22).</param>
/// <param name="SurveyorAdvisory">S4: a surveyor is advised on this India motor claim (DOM-102); informational only.</param>
/// <param name="AllowedActions">What the viewer may do.</param>
/// <param name="ReleaseOnClose">The positive amounts a close would release (R7.5-1).</param>
/// <param name="Payments">The payments, newest first (T9.12).</param>
/// <param name="LastChange">The latest audit event.</param>
public sealed record ClaimSummary(
    ClaimNumber ClaimNumber,
    int Version,
    DateOnly BusinessToday,
    ClaimStatus Status,
    ClosureOutcome? Outcome,
    ClosureRecord? Closure,
    UserRef? Assignee,
    DateOnly? FollowUpDate,
    int ReopenCount,
    DateTimeOffset ReportedAt,
    int AgeDays,
    LossRecord Loss,
    PolicyRecord Policy,
    ClaimantRecord Claimant,
    RiskObjectRecord RiskObject,
    FinancialsRecord Financials,
    SectionCounts SectionCounts,
    IReadOnlyList<NeedsAttentionFlag> Flags,
    bool CoverageAlert,
    bool CoverageOverridden,
    Money? ExcessNotYetDeducted,
    bool SurveyorAdvisory,
    IReadOnlyList<ClaimAction> AllowedActions,
    IReadOnlyList<MoneyRelease> ReleaseOnClose,
    IReadOnlyList<PaymentSummaryRecord> Payments,
    LastChange? LastChange);

/// <summary><c>ClosureDto</c> as a read record.</summary>
/// <param name="Outcome">The outcome.</param>
/// <param name="DeclineReason">The configured decline reason code.</param>
/// <param name="CustomerExplanation">The explanation for the customer.</param>
/// <param name="Text">The closing text.</param>
/// <param name="DuplicateOfClaimNumber">The original claim's number of a Duplicate.</param>
/// <param name="ClosedAt">H55 (B1a): <c>occurred_at</c> of the latest <c>Closed</c> event.</param>
public sealed record ClosureRecord(
    ClosureOutcome Outcome,
    string? DeclineReason,
    string? CustomerExplanation,
    string? Text,
    ClaimNumber? DuplicateOfClaimNumber,
    DateTimeOffset ClosedAt);

/// <summary><c>LossDto</c> as a read record.</summary>
/// <param name="Description">What happened.</param>
/// <param name="DateOfLoss">The date of loss.</param>
/// <param name="Location">Where.</param>
public sealed record LossRecord(string Description, DateOnly DateOfLoss, string Location);

/// <summary><c>PolicyDto</c> as a read record.</summary>
/// <param name="PolicyNumber">The policy number.</param>
/// <param name="Line">The line of business.</param>
/// <param name="Market">The market.</param>
/// <param name="Currency">The currency.</param>
/// <param name="InceptionDate">Cover starts.</param>
/// <param name="ExpiryDate">Cover ends.</param>
/// <param name="CancellationDate">Cancelled on, when cancelled.</param>
/// <param name="Excess">The policy excess.</param>
/// <param name="RemainingExcess">The excess still to come off the next Indemnity payment.</param>
/// <param name="SumInsured">The sum insured.</param>
/// <param name="PolicyholderName">The policyholder.</param>
public sealed record PolicyRecord(
    string PolicyNumber,
    LineOfBusiness Line,
    MarketCode Market,
    Currency Currency,
    DateOnly InceptionDate,
    DateOnly ExpiryDate,
    DateOnly? CancellationDate,
    Money Excess,
    Money RemainingExcess,
    Money? SumInsured,
    string PolicyholderName);

/// <summary><c>ClaimantDto</c> as a read record (T9.16 D-10: <c>Id</c> is <c>claimants.id</c>).</summary>
/// <param name="Id">The claimant id.</param>
/// <param name="Name">The name.</param>
/// <param name="Phone">The phone number.</param>
/// <param name="Email">The e-mail address.</param>
/// <param name="Address">The address.</param>
public sealed record ClaimantRecord(Guid Id, string Name, string Phone, string Email, string Address);

/// <summary><c>FinancialsDto</c> as a read record.</summary>
/// <param name="Indemnity">Indemnity figures.</param>
/// <param name="Expense">Expense figures.</param>
/// <param name="Total">Total figures.</param>
public sealed record FinancialsRecord(CostTypeFiguresRecord Indemnity, CostTypeFiguresRecord Expense, CostTypeFiguresRecord Total);

/// <summary><c>CostTypeFiguresDto</c> as a read record.</summary>
/// <param name="Reserve">The reserve.</param>
/// <param name="Paid">Paid.</param>
/// <param name="Waiting">Waiting payments.</param>
/// <param name="Outstanding">Outstanding.</param>
/// <param name="AvailableToPay">Available to pay.</param>
/// <param name="Incurred">Incurred.</param>
/// <param name="Floor">The lowest reserve allowed.</param>
public sealed record CostTypeFiguresRecord(Money Reserve, Money Paid, Money Waiting, Money Outstanding, Money AvailableToPay, Money Incurred, Money Floor);

/// <summary><c>MoneyReleaseDto</c> as a read record; the amount is positive (R7.5-1).</summary>
/// <param name="CostType">The cost type.</param>
/// <param name="Amount">The amount released.</param>
public sealed record MoneyRelease(CostType CostType, Money Amount);
