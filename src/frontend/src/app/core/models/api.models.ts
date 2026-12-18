/**
 * TypeScript mirror of the MVP wire records (design: ".NET 11 API Contracts" "DTOs" and
 * Angular "TypeScript interfaces"; HLD-6.13, LD-18). One interface per C# `*Dto` record,
 * named without the `Dto` suffix (exceptions: `Session` mirrors `SignInResponse`,
 * `Page<T>` mirrors `PageDto<T>`); inline object types stand for `FinancialsDto`,
 * `SectionCountsDto`, `MoneyReleaseDto`, `LastChangeDto` and `DocumentTypeDto`.
 *
 * Wire formats: money is `Money` with a decimal-string `amount` (never a number, HLD-6.7);
 * `DateOnly` is a `YYYY-MM-DD` string; instants are ISO-8601 UTC strings ending in `Z`;
 * `Guid` is a string. Enum values travel as their names.
 *
 * Stretch members (S1…S4) are absent and appear only as comments, exactly as in the C#
 * records; they are added by their stretch task (LD-18).
 */

// Unions (wire values, trimmed to the MVP). Each one is an `enum.<family>` in the catalogue.

export type Role = 'Adjuster' | 'Manager';
export type ClaimStatus = 'Lodged' | 'InAssessment' | 'AwaitingInformation' | 'Approved' | 'Closed';
export type ClosureOutcome = 'Settled' | 'Declined' | 'Withdrawn' | 'Duplicate';
export type CostType = 'Indemnity' | 'Expense';
export type PaymentStatus = 'Requested' | 'Confirmed' | 'Failed' | 'Cancelled' | 'Authorised' | 'Rejected'; // S2
export type PayeeType = 'Claimant' | 'Repairer' | 'Vendor';
export type NeedsAttentionFlag = 'FollowUpOverdue' | 'ReplyOwed' | 'PickUpOverdue' | 'CoverageAlert'
  | 'NoReserveSet' | 'NoFollowUpDate' | 'PaymentNeedsAction';
export type ClaimAction = 'PickUp' | 'AskForInformation' | 'RecordInformationReceived' | 'Approve'
  | 'BackToAssessment' | 'CloseSettled' | 'CloseDeclined' | 'CloseWithdrawn' | 'CloseDuplicate' | 'Reopen'
  | 'TakeOver' | 'SetReserve' | 'SetFollowUpDate' | 'RequestIndemnityPayment' | 'RequestExpensePayment'
  | 'OpenTransferPage' | 'AddFileNote' | 'SendRepairerMessage' | 'LogRepairerReply' | 'AttachDocument'
  | 'EmailClaimant'; // S3
export type PaymentAction = 'Send' | 'SimulateBankRejection' | 'Cancel' | 'Retry' | 'RecordAsMadeInError'
  | 'Approve' | 'Reject'; // S2
export type AuditEventType = 'PickedUp' | 'InformationRequested' | 'InformationReceived' | 'Approved'
  | 'BackToAssessment' | 'Closed' | 'DuplicateRecorded' | 'Reopened' | 'TakenOver' | 'FollowUpDateSet'
  | 'ReserveSet' | 'PaymentRequested' | 'PaymentSent' | 'PaymentFailed' | 'PaymentCancelled'
  | 'FileNoteAdded' | 'RepairerMessageSent' | 'RepairerReplyLogged' | 'DocumentAttached'
  | 'NotificationFailed'
  | 'PaymentAuthorised' | 'PaymentRejected' | 'ClaimantEmailSent'; // S2; S3
export type ExpenseLabel = 'Surveyor' | 'Legal' | 'Other';
export type VendorType = 'Surveyor' | 'Assessor' | 'Legal';
export type RepairerType = 'MotorRepairer' | 'PropertyContractor';
export type RiskObjectKind = 'Vehicle' | 'Property';
export type Line = 'Motor' | 'Property';
export type RecipientType = 'Claimant' | 'Repairer';
export type MessageDirection = 'Outbound' | 'Inbound';
export type ReserveMovementKind = 'Initial' | 'Adjustment' | 'Release';
export type LetterTemplateKey = 'Approved' | 'Declined' | 'PaymentAdviceClaimant' | 'PaymentAdviceRepairer';
export type LetterChannel = 'EmailSimulated';
export type LetterStatus = 'SentSimulated';

// Common

export interface Money { amount: string; currency: string; }
export interface UserRef { id: string; displayName: string; }
export interface Page<T> { items: T[]; page: number; pageSize: number; totalCount: number; asOf: string;
  totals: CurrencyTotal[] | null; }
export interface CurrencyTotal { currency: string; outstanding: Money; indemnityOutstanding: Money | null;
  expenseOutstanding: Money | null; }

// Identity (E01, E02)

export interface SignInRequest { username: string; password: string; }
export interface Session { accessToken: string; expiresAt: string; user: User; }
export interface User { id: string; username: string; displayName: string; role: Role; }

// Reference (E03-E05)

export interface ReferenceData { businessToday: string; currencies: Currency[]; markets: Market[];
  declineReasons: DeclineReason[]; documentTypes: { code: string; label: string }[]; adjusters: UserRef[];
  reason: LengthRule; noteText: LengthRule; messageText: LengthRule; maxDocumentBytes: number;
  maxDocumentsPerMessage: number; allowedContentTypes: string[]; }
export interface Currency { code: string; minorUnits: number; }
export interface Market { code: string; currency: string; complaintsBody: string; }
export interface DeclineReason { code: string; label: string; excludedMarkets: string[];
  requiresCoverageAlert: boolean; }
export interface LengthRule { min: number; max: number; }
export interface Repairer { id: string; name: string; type: RepairerType; market: string; }
export interface Vendor { id: string; name: string; type: VendorType; market: string; }

// Lists (E06-E10)

export interface CaseloadQuery { status: ClaimStatus | null; market: string | null; page: number; pageSize: number; }
export interface OpenClaimsQuery { status: ClaimStatus | null; market: string | null; assigneeId: string | null;
  page: number; pageSize: number; }
export interface ClosedClaimsQuery { market: string | null; page: number; pageSize: number; }
export interface CaseloadRow { claimNumber: string; claimantName: string; status: ClaimStatus; market: string;
  line: Line; flags: NeedsAttentionFlag[]; ageDays: number; followUpDate: string | null;
  outstanding: Money; }
export interface OpenClaimRow extends Omit<CaseloadRow, 'outstanding'> { assignee: UserRef | null;
  indemnityOutstanding: Money; expenseOutstanding: Money; }
export interface ClosedClaimRow { claimNumber: string; claimantName: string; market: string; line: Line;
  outcome: ClosureOutcome; declineReason: string | null; closedAt: string; indemnityPaid: Money; expensePaid: Money;
  flags: NeedsAttentionFlag[]; }
/** E09 query (`OpenSummaryQuery`, code audit T9.10 B-2): the E08 filters; an absent field means "All". */
export interface OpenSummaryQuery { status?: ClaimStatus; market?: string; assigneeId?: string; }
export interface OpenSummary { asOf: string; exposure: CurrencyExposure[]; countsByStatus: Record<string, number>;
  countsByFlag: Record<string, number>; unassignedLodged: number; openCount: number; }
export interface CurrencyExposure { currency: string; lines: ExposureLine[];
  indemnityOutstanding: Money; expenseOutstanding: Money; totalOutstanding: Money;
  indemnityIncurred: Money; expenseIncurred: Money; totalIncurred: Money; }
export interface ExposureLine { market: string; line: Line; indemnityOutstanding: Money; expenseOutstanding: Money;
  totalOutstanding: Money; indemnityIncurred: Money; expenseIncurred: Money; totalIncurred: Money; }

// Claim summary (E11 and every versioned command response)

export interface CostTypeFigures { reserve: Money; paid: Money; waiting: Money; outstanding: Money;
  availableToPay: Money; incurred: Money; floor: Money; }
export interface PaymentSummary { paymentNumber: number; costType: CostType; payeeType: PayeeType; payeeId: string;
  payeeName: string; payeeMaskedLabel: string | null; expenseLabel: ExpenseLabel | null; gross: Money;
  excessApplied: Money; net: Money; status: PaymentStatus; awaitingApproval: boolean; /* S2 */ requestedAt: string;
  confirmedAt: string | null; reference: string | null; retryOfPaymentNumber: number | null;
  retriedByPaymentNumber: number | null; allowedActions: PaymentAction[]; retryUnavailableReason: string | null; }
export interface ClaimSummary { claimNumber: string; version: number; businessToday: string; status: ClaimStatus;
  outcome: ClosureOutcome | null; closure: Closure | null; assignee: UserRef | null; followUpDate: string | null;
  reopenCount: number; reportedAt: string; ageDays: number; loss: Loss; policy: Policy; claimant: Claimant;
  riskObject: RiskObject; financials: { indemnity: CostTypeFigures; expense: CostTypeFigures; total: CostTypeFigures };
  sectionCounts: { payments: number; documents: number; messages: number; fileNotes: number; letters: number };
  flags: NeedsAttentionFlag[]; coverageAlert: boolean; coverageOverridden: boolean; /* H55 (B3a) */
  excessNotYetDeducted: Money | null; surveyorAdvisory: boolean; /* S4 (DOM-102) */
  allowedActions: ClaimAction[];
  releaseOnClose: { costType: CostType; amount: Money }[]; payments: PaymentSummary[];
  lastChange: { by: UserRef | null; at: string; eventType: AuditEventType } | null; }
export interface Closure { outcome: ClosureOutcome; declineReason: string | null; customerExplanation: string | null;
  text: string | null; duplicateOfClaimNumber: string | null;
  closedAt: string; /* H55 (B1a) */ }
export interface Loss { description: string; dateOfLoss: string; location: string; }
export interface Policy { policyNumber: string; line: Line; market: string; currency: string; inceptionDate: string;
  expiryDate: string; cancellationDate: string | null; excess: Money; remainingExcess: Money;
  sumInsured: Money | null; policyholderName: string; }
export interface Claimant { id: string; name: string; phone: string; email: string; address: string; }
export interface RiskObject { kind: RiskObjectKind; registration: string | null; make: string | null;
  model: string | null; address: string | null; }

// History and detail lists (E12-E20)

export interface HistoryPage { items: AuditEvent[]; nextCursor: string | null; }
export interface AuditEvent { id: string; eventType: AuditEventType; actor: UserRef | null; occurredAt: string;
  changes: AuditChange[]; facts: Record<string, string>; reason: string | null; link: Link | null;
  relatedEventId: string | null; }
export interface AuditChange { field: string; before: string | null; after: string | null; }
export interface Link { entityType: string; entityRef: string; }
export interface ReserveMovement { id: string; costType: CostType; kind: ReserveMovementKind; delta: Money;
  resultingTotal: Money; reason: string | null; actor: UserRef; occurredAt: string; }
export interface PaymentDetail { payment: PaymentSummary; failureReason: string | null; cancelReason: string | null;
  history: PaymentStateChange[]; }
export interface PaymentStateChange { from: PaymentStatus | null; to: PaymentStatus; actor: UserRef; occurredAt: string;
  reason: string | null; reference: string | null; }
export interface Document { id: string; documentType: string; originalFileName: string; sizeBytes: number;
  contentType: string; uploadedBy: UserRef; uploadedAt: string; }
export interface MessageThread { recipientType: RecipientType; repairer: Repairer | null; awaitingReply: boolean; messages: Message[]; }
export interface Message { id: string; direction: MessageDirection; subject: string | null; text: string; recordedBy: UserRef;
  occurredAt: string; attachments: Document[]; }
export interface FileNote { id: string; text: string; author: UserRef; createdAt: string; }
export interface LetterSummary { id: string; templateKey: LetterTemplateKey; recipientType: RecipientType;
  recipientName: string; subject: string; createdAt: string; triggerAuditEventId: string; }
export interface Letter { id: string; templateKey: LetterTemplateKey; recipientType: RecipientType;
  recipientName: string; channel: LetterChannel; subject: string; body: string; status: LetterStatus;
  createdAt: string; triggerAuditEventId: string; }

// Payment approval, Stretch 2 (E42-E44)

export type ApprovalTrigger = 'PaymentAmount' | 'ClaimTotal';
export interface ApprovalRow { claimNumber: string; paymentNumber: number; market: string; costType: CostType;
  payeeName: string; net: Money; trigger: ApprovalTrigger; threshold: Money; requestedBy: UserRef;
  requestedAt: string; claimVersion: number; }

// Commands (E21-E40)

export interface ReasonRequest { reason: string | null; }
export interface AskForInformationRequest { reason: string | null; followUpDate: string | null; }
export interface ApproveRequest { coverageOverrideReason: string | null; }
export interface CloseRequest { outcome: ClosureOutcome; declineReason: string | null;
  customerExplanation: string | null; text: string | null; originalClaimNumber: string | null; }
export interface FollowUpDateRequest { followUpDate: string | null; }
export interface ReservePreviewRequest { costType: CostType; newTotal: string; }
export interface SetReserveRequest { costType: CostType; newTotal: string; reason: string | null; }
export interface ReservePreview { kind: ReserveMovementKind | null; delta: Money | null; newTotal: Money; floor: Money;
  noChange: boolean; }
export interface PaymentRequest { costType: CostType; payeeType: PayeeType; payeeId: string;
  expenseLabel: ExpenseLabel | null; grossAmount: string; retryOfPaymentNumber: number | null; }
export interface PaymentPreview { gross: Money; excessApplied: Money; net: Money; remainingExcessAfter: Money;
  availableToPayAfter: Money; requiresApproval: boolean; approvalThreshold: Money | null; /* S2 */ }
export interface FileNoteRequest { text: string | null; }
/** E45 request (S3). */
export interface ClaimantEmailRequest { subject: string | null; text: string | null; }
export interface AppendResponse<T> { item: T; flags: NeedsAttentionFlag[]; }

// Stretch S1 manager dashboard (E41; design: API DTOs "S1 dashboard"; FR-133…FR-138). Added by TS1.03; one to one with the
// C# records. `usesPeriod` is always true on the period figures (H46), so the SPA marks them without its own list.

/** E41 query (`DashboardQuery`): an absent field means "All"; the period (reported date) defaults to the current month. */
export interface DashboardQuery { market?: string; line?: Line; adjusterId?: string; periodFrom?: string; periodTo?: string; }
export interface Dashboard { asOf: string; filters: DashboardFilters; workload: Workload; ageing: Ageing;
  serviceLevels: ServiceLevels; quality: Quality; money: MoneyTile[]; }
export interface DashboardFilters { market: string | null; line: Line | null; adjuster: UserRef | null;
  periodFrom: string; periodTo: string; }
export interface Workload { openTotal: number; openByStatus: StatusCount[]; unassignedLodged: number; flagCounts: FlagCount[];
  perAdjuster: AdjusterLoad[]; }
export interface StatusCount { status: ClaimStatus; count: number; }
export interface FlagCount { flag: NeedsAttentionFlag; count: number; }
export interface AdjusterLoad { adjuster: UserRef; open: number; flagged: number; }
export interface Ageing { buckets: AgeBucket[]; oldest: OldestClaim | null; }
export interface AgeBucket { fromDays: number; toDays: number | null; count: number; }
export interface OldestClaim { claimNumber: string; ageDays: number; }
export interface ServiceLevels { pickUpWithin48h: Rate; pastPickUpDeadline: number; followUpsOverdue: number;
  inOpenBeyondSettlementDays: InApproximate | null; }
export interface InApproximate { count: number; settlementDays: number; }
export interface Rate { numerator: number; denominator: number; ratePercent: number | null; usesPeriod: boolean; }
export interface Quality { reopenRate: Rate; reopens: ReopenEntry[]; reopenTotal: number; outcomeMix: OutcomeMix;
  averageDaysToClose: AverageDays; }
export interface ReopenEntry { claimNumber: string; reopenedAt: string; reason: string; }
export interface OutcomeMix { settled: number; declined: number; withdrawn: number; duplicate: number; usesPeriod: boolean; }
export interface AverageDays { days: number | null; count: number; usesPeriod: boolean; }
export interface MoneyTile { currency: string; outstanding: Money; paid: Money; incurred: Money; lines: MoneyLine[];
  lineTotals: MoneyLineTotal[]; waitingCount: number; waitingAmount: Money;
  failed: FailedInPeriod; }
export interface MoneyLine { market: string; line: Line; costType: CostType; outstanding: Money; paid: Money; incurred: Money; }
export interface MoneyLineTotal { market: string; line: Line; outstanding: Money; paid: Money; incurred: Money; }
export interface FailedInPeriod { count: number; usesPeriod: boolean; }
