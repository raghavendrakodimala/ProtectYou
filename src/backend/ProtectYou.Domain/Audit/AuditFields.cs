using System.Collections.Frozen;
using System.Globalization;
using System.Text.RegularExpressions;

namespace ProtectYou.Domain.Audit;

/// <summary>
/// The closed list of audit summary tokens (LLD-2.10 "Summary tokens", R7.3-1, R7.3-2; INV-41). Tokens are
/// <c>camelCase</c> codes; <c>release.&lt;n&gt;.&lt;part&gt;</c> is built by <see cref="Release"/>. The Stretch 2 tokens
/// (<c>threshold</c>, <c>amountAtDecision</c>, <c>requiresApproval</c>, <c>trigger</c>, <c>approver</c>) arrive with
/// their stretch task (LD-18). <see cref="AuditSummaryBuilder"/> rejects any other token.
/// </summary>
public static partial class AuditFields
{
    // Changes (AuditChange, before → after).

    /// <summary>Claim status (Change, <c>ClaimStatus</c> name).</summary>
    public const string Status = "status";

    /// <summary>Assigned adjuster (Change, staff <see cref="Guid"/>).</summary>
    public const string Assignee = "assignee";

    /// <summary>Follow-up date (Change, <c>yyyy-MM-dd</c>).</summary>
    public const string FollowUpDate = "followUpDate";

    /// <summary>Reserve total of a cost type (Change, money; <c>ReserveSet</c>).</summary>
    public const string Total = "total";

    /// <summary>Reserve movement amount (Change, money; <c>ReserveSet</c>).</summary>
    public const string Delta = "delta";

    /// <summary>Payment gross (Change, money; <c>PaymentRequested</c>).</summary>
    public const string Gross = "gross";

    /// <summary>Excess applied to a payment (Change, money; <c>PaymentRequested</c>).</summary>
    public const string Excess = "excess";

    /// <summary>Payment net (Change, money; <c>PaymentRequested</c>, <c>PaymentSent</c>).</summary>
    public const string Net = "net";

    /// <summary>Stretch 2: the approval threshold in force at the decision (Change, money; <c>PaymentAuthorised</c>, <c>PaymentRejected</c>).</summary>
    public const string Threshold = "threshold";

    /// <summary>Stretch 2: the payment's net amount at the decision (Change, money; <c>PaymentAuthorised</c>, <c>PaymentRejected</c>).</summary>
    public const string AmountAtDecision = "amountAtDecision";

    // Facts (AuditSummary.Facts, one value per token).

    /// <summary>Whether the coverage alert was active (Fact, <c>true</c>/<c>false</c>; <c>Approved</c>).</summary>
    public const string CoverageAlert = "coverageAlert";

    /// <summary>Closure outcome (Fact, <c>ClosureOutcome</c> name).</summary>
    public const string Outcome = "outcome";

    /// <summary>Previous closure outcome (Fact, <c>ClosureOutcome</c> name; <c>Reopened</c>).</summary>
    public const string PreviousOutcome = "previousOutcome";

    /// <summary>Cost type (Fact, <c>CostType</c> name).</summary>
    public const string CostType = "costType";

    /// <summary>Reserve movement kind (Fact, <c>ReserveMovementKind</c> name).</summary>
    public const string ReserveMovementKind = "reserveMovementKind";

    /// <summary>Payee type (Fact, <c>PayeeType</c> name).</summary>
    public const string PayeeType = "payeeType";

    /// <summary>Payment status (Fact, <c>PaymentStatus</c> name).</summary>
    public const string PaymentStatus = "paymentStatus";

    /// <summary>Audit event type that triggered a letter (Fact, <c>AuditEventType</c> name; <c>NotificationFailed</c>, R7.4-1).</summary>
    public const string TriggerEventType = "triggerEventType";

    /// <summary>Letter template key (Fact, <c>LetterTemplateKey</c> name; <c>NotificationFailed</c>, R7.4-1).</summary>
    public const string LetterTemplateKey = "letterTemplateKey";

    /// <summary>Letter recipient type (Fact, <c>RecipientType</c> name; <c>NotificationFailed</c>, R7.4-1).</summary>
    public const string RecipientType = "recipientType";

    /// <summary>Decline reason (Fact, configured reference code).</summary>
    public const string DeclineReason = "declineReason";

    /// <summary>Document type (Fact, configured reference code).</summary>
    public const string DocumentType = "documentType";

    /// <summary>Payment failure reason (Fact, code, for example <c>SimulatedRejection</c>).</summary>
    public const string FailureReason = "failureReason";

    /// <summary>Original claim number of a duplicate (Fact, claim number; <c>Closed</c>).</summary>
    public const string OriginalClaimNumber = "originalClaimNumber";

    /// <summary>Duplicate claim number (Fact, claim number; <c>DuplicateRecorded</c>).</summary>
    public const string DuplicateClaimNumber = "duplicateClaimNumber";

    /// <summary>Payment number (Fact, payment number).</summary>
    public const string PaymentNumber = "paymentNumber";

    /// <summary>Number of the payment a retry replaces (Fact, payment number).</summary>
    public const string RetryOfNumber = "retryOfNumber";

    /// <summary>Payment reference (Fact, reference).</summary>
    public const string Reference = "reference";

    /// <summary>Reopen count (Fact, integer).</summary>
    public const string ReopenCount = "reopenCount";

    /// <summary>Document size in bytes (Fact, integer).</summary>
    public const string SizeBytes = "sizeBytes";

    /// <summary>Repairer id (Fact, <see cref="Guid"/>).</summary>
    public const string RepairerId = "repairerId";

    /// <summary>Attached document ids (Fact, <see cref="Guid"/>s joined by <c>,</c>).</summary>
    public const string AttachmentDocumentIds = "attachmentDocumentIds";

    /// <summary>Stretch 2: whether the payment needed approval (Fact, <c>true</c>/<c>false</c>; <c>PaymentRequested</c>).</summary>
    public const string RequiresApproval = "requiresApproval";

    /// <summary>Stretch 2: which approval check triggered (Fact, <c>ApprovalTrigger</c> name; <c>PaymentRequested</c>).</summary>
    public const string Trigger = "trigger";

    /// <summary>Stretch 2: the approving Claims Manager (Fact, staff <see cref="Guid"/>; <c>PaymentAuthorised</c>, <c>PaymentRejected</c>).</summary>
    public const string Approver = "approver";

    // Parts of release.<n>.<part> (Closed).

    /// <summary>Release part: the positive amount released (Change, money; Before null, R7.5-1).</summary>
    public const string ReleasePartAmount = "amount";

    /// <summary>Release part: the cost type released (Fact, <c>CostType</c> name).</summary>
    public const string ReleasePartCostType = "costType";

    /// <summary>Release part: the release reserve movement id (Fact, <see cref="Guid"/>).</summary>
    public const string ReleasePartMovementId = "movementId";

    private const string ReleasePrefix = "release";

    private static readonly FrozenDictionary<string, AuditTokenKind> FixedTokens = new Dictionary<string, AuditTokenKind>
    {
        [Status] = AuditTokenKind.Status,
        [Assignee] = AuditTokenKind.Assignee,
        [FollowUpDate] = AuditTokenKind.Date,
        [Total] = AuditTokenKind.Money,
        [Delta] = AuditTokenKind.Money,
        [Gross] = AuditTokenKind.Money,
        [Excess] = AuditTokenKind.Money,
        [Net] = AuditTokenKind.Money,
        [Threshold] = AuditTokenKind.Money,
        [AmountAtDecision] = AuditTokenKind.Money,
        [CoverageAlert] = AuditTokenKind.Fact,
        [Outcome] = AuditTokenKind.Fact,
        [PreviousOutcome] = AuditTokenKind.Fact,
        [CostType] = AuditTokenKind.Fact,
        [ReserveMovementKind] = AuditTokenKind.Fact,
        [PayeeType] = AuditTokenKind.Fact,
        [PaymentStatus] = AuditTokenKind.Fact,
        [TriggerEventType] = AuditTokenKind.Fact,
        [LetterTemplateKey] = AuditTokenKind.Fact,
        [RecipientType] = AuditTokenKind.Fact,
        [DeclineReason] = AuditTokenKind.Fact,
        [DocumentType] = AuditTokenKind.Fact,
        [FailureReason] = AuditTokenKind.Fact,
        [OriginalClaimNumber] = AuditTokenKind.Fact,
        [DuplicateClaimNumber] = AuditTokenKind.Fact,
        [PaymentNumber] = AuditTokenKind.Fact,
        [RetryOfNumber] = AuditTokenKind.Fact,
        [Reference] = AuditTokenKind.Fact,
        [ReopenCount] = AuditTokenKind.Fact,
        [SizeBytes] = AuditTokenKind.Fact,
        [RepairerId] = AuditTokenKind.Fact,
        [AttachmentDocumentIds] = AuditTokenKind.Fact,
        [RequiresApproval] = AuditTokenKind.Fact,
        [Trigger] = AuditTokenKind.Fact,
        [Approver] = AuditTokenKind.Fact,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private static readonly FrozenDictionary<string, AuditTokenKind> ReleaseParts = new Dictionary<string, AuditTokenKind>
    {
        [ReleasePartAmount] = AuditTokenKind.Money,
        [ReleasePartCostType] = AuditTokenKind.Fact,
        [ReleasePartMovementId] = AuditTokenKind.Fact,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>
    /// The token of one part of the <paramref name="n"/>-th release of a close: <c>release.&lt;n&gt;.&lt;part&gt;</c>,
    /// <paramref name="n"/> from 1 in release order (LLD-2.10).
    /// </summary>
    /// <param name="n">The release's position, from 1.</param>
    /// <param name="part">One of <see cref="ReleasePartAmount"/>, <see cref="ReleasePartCostType"/>, <see cref="ReleasePartMovementId"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="n"/> is below 1.</exception>
    /// <exception cref="ArgumentException"><paramref name="part"/> is not a release part.</exception>
    public static string Release(int n, string part)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(n, 1);
        ArgumentNullException.ThrowIfNull(part);
        if (!ReleaseParts.ContainsKey(part))
        {
            throw new ArgumentException($"'{part}' is not a release part.", nameof(part));
        }

        return string.Create(CultureInfo.InvariantCulture, $"{ReleasePrefix}.{n}.{part}");
    }

    /// <summary>The kind of a token, or <see langword="null"/> when the token is not in the closed list.</summary>
    internal static AuditTokenKind? KindOf(string token)
    {
        if (FixedTokens.TryGetValue(token, out var kind))
        {
            return kind;
        }

        var match = ReleasePattern().Match(token);
        return match.Success
            && int.TryParse(match.Groups["n"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out _)
            && ReleaseParts.TryGetValue(match.Groups["part"].Value, out var partKind)
                ? partKind
                : null;
    }

    /// <summary>Whether the token is the amount part of a release (R7.5-1).</summary>
    internal static bool IsReleaseAmount(string token) =>
        token.StartsWith(ReleasePrefix + ".", StringComparison.Ordinal)
        && token.EndsWith("." + ReleasePartAmount, StringComparison.Ordinal);

    /// <summary><c>release.&lt;n&gt;.&lt;part&gt;</c> with <c>n</c> from 1, no leading zero.</summary>
    [GeneratedRegex(@"^release\.(?<n>[1-9][0-9]{0,9})\.(?<part>[A-Za-z]+)\z", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture)]
    private static partial Regex ReleasePattern();
}
