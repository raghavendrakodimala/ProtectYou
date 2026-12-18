import { EnumFamily, MessageKey } from '../../../core/i18n/message-key';

/**
 * History summary tokens (design: LLD-2.10 "Summary tokens", R7.3-1, R7.3-2; Angular "Screen text").
 *
 * The closed list of tokens the server writes into `AuditEventDto.changes[].field` and the keys of
 * `AuditEventDto.facts`, each with the kind that decides how `HistorySectionComponent` renders it.
 * Labels are `claim.sections.history.field.<token>`; codes are `claim.sections.history.code.<token>.<code>`.
 * Every key is written in full as a literal, never concatenated (E-T0.10(b)), so the "every leaf used"
 * check of `check-message-keys.mjs` sees it. A token not in this table is shown raw (with a dev warning).
 *
 */
export type HistoryToken =
  | { readonly kind: 'status'; readonly label: MessageKey }
  | { readonly kind: 'staff'; readonly label: MessageKey }
  | { readonly kind: 'date'; readonly label: MessageKey }
  | { readonly kind: 'money'; readonly label: MessageKey }
  | { readonly kind: 'signedMoney'; readonly label: MessageKey }
  | { readonly kind: 'boolean'; readonly label: MessageKey }
  | { readonly kind: 'enum'; readonly label: MessageKey; readonly family: EnumFamily }
  | { readonly kind: 'declineReason'; readonly label: MessageKey }
  | { readonly kind: 'documentType'; readonly label: MessageKey }
  | { readonly kind: 'code'; readonly label: MessageKey; readonly codes: Readonly<Record<string, MessageKey>> }
  | { readonly kind: 'claimNumber'; readonly label: MessageKey }
  | { readonly kind: 'paymentNumber'; readonly label: MessageKey }
  | { readonly kind: 'reference'; readonly label: MessageKey }
  | { readonly kind: 'count'; readonly label: MessageKey }
  | { readonly kind: 'bytes'; readonly label: MessageKey }
  | { readonly kind: 'name'; readonly label: MessageKey }
  | { readonly kind: 'idList'; readonly label: MessageKey }
  | { readonly kind: 'hidden' };

export type HistoryTokenKind = HistoryToken['kind'];

/** Every token of LLD-2.10 except `release.<n>.<part>` (see `RELEASE_TOKENS`). */
export const HISTORY_TOKENS: Readonly<Record<string, HistoryToken>> = {
  // Changes (before → after)
  status: { kind: 'status', label: 'claim.sections.history.field.status' },
  assignee: { kind: 'staff', label: 'claim.sections.history.field.assignee' },
  followUpDate: { kind: 'date', label: 'claim.sections.history.field.followUpDate' },
  total: { kind: 'money', label: 'claim.sections.history.field.total' },
  // The reserve change reads as in Financials: `+GBP 500.00` / `−GBP 500.00` (formatSignedMoney).
  delta: { kind: 'signedMoney', label: 'claim.sections.history.field.delta' },
  gross: { kind: 'money', label: 'claim.sections.history.field.gross' },
  excess: { kind: 'money', label: 'claim.sections.history.field.excess' },
  net: { kind: 'money', label: 'claim.sections.history.field.net' },
  // Facts (one value)
  coverageAlert: { kind: 'boolean', label: 'claim.sections.history.field.coverageAlert' },
  outcome: { kind: 'enum', family: 'closureOutcome', label: 'claim.sections.history.field.outcome' },
  previousOutcome: { kind: 'enum', family: 'closureOutcome', label: 'claim.sections.history.field.previousOutcome' },
  costType: { kind: 'enum', family: 'costType', label: 'claim.sections.history.field.costType' },
  reserveMovementKind: {
    kind: 'enum', family: 'reserveMovementKind', label: 'claim.sections.history.field.reserveMovementKind',
  },
  payeeType: { kind: 'enum', family: 'payeeType', label: 'claim.sections.history.field.payeeType' },
  paymentStatus: { kind: 'enum', family: 'paymentStatus', label: 'claim.sections.history.field.paymentStatus' },
  triggerEventType: { kind: 'enum', family: 'auditEventType', label: 'claim.sections.history.field.triggerEventType' },
  letterTemplateKey: {
    kind: 'enum', family: 'letterTemplateKey', label: 'claim.sections.history.field.letterTemplateKey',
  },
  recipientType: { kind: 'enum', family: 'recipientType', label: 'claim.sections.history.field.recipientType' },
  declineReason: { kind: 'declineReason', label: 'claim.sections.history.field.declineReason' },
  documentType: { kind: 'documentType', label: 'claim.sections.history.field.documentType' },
  failureReason: {
    kind: 'code',
    label: 'claim.sections.history.field.failureReason',
    codes: { SimulatedRejection: 'claim.sections.history.code.failureReason.SimulatedRejection' },
  },
  originalClaimNumber: { kind: 'claimNumber', label: 'claim.sections.history.field.originalClaimNumber' },
  duplicateClaimNumber: { kind: 'claimNumber', label: 'claim.sections.history.field.duplicateClaimNumber' },
  paymentNumber: { kind: 'paymentNumber', label: 'claim.sections.history.field.paymentNumber' },
  retryOfNumber: { kind: 'paymentNumber', label: 'claim.sections.history.field.retryOfNumber' },
  reference: { kind: 'reference', label: 'claim.sections.history.field.reference' },
  reopenCount: { kind: 'count', label: 'claim.sections.history.field.reopenCount' },
  sizeBytes: { kind: 'bytes', label: 'claim.sections.history.field.sizeBytes' },
  repairerId: { kind: 'name', label: 'claim.sections.history.field.repairerId' },
  attachmentDocumentIds: { kind: 'idList', label: 'claim.sections.history.field.attachmentDocumentIds' },
  // Stretch 2 (payment approval)
  threshold: { kind: 'money', label: 'claim.sections.history.field.threshold' },
  amountAtDecision: { kind: 'money', label: 'claim.sections.history.field.amountAtDecision' },
  requiresApproval: { kind: 'boolean', label: 'claim.sections.history.field.requiresApproval' },
  trigger: {
    kind: 'code',
    label: 'claim.sections.history.field.trigger',
    codes: {
      PaymentAmount: 'claim.sections.history.code.trigger.PaymentAmount',
      ClaimTotal: 'claim.sections.history.code.trigger.ClaimTotal',
    },
  },
  approver: { kind: 'staff', label: 'claim.sections.history.field.approver' },
};

/**
 * The parts of `release.<n>.<part>` (Closed; `AuditFields.Release(n, part)`): the label key is
 * `claim.sections.history.field.release.<part>` with the argument `{n}`; `movementId` is not shown.
 */
export const RELEASE_TOKENS: Readonly<Record<string, HistoryToken>> = {
  amount: { kind: 'money', label: 'claim.sections.history.field.release.amount' },
  costType: { kind: 'enum', family: 'costType', label: 'claim.sections.history.field.release.costType' },
  movementId: { kind: 'hidden' },
};

const RELEASE_TOKEN = /^release\.([1-9][0-9]*)\.([A-Za-z]+)$/;

/** A token resolved against the tables; `release` is the `n` of a `release.<n>.<part>` token. */
export interface ResolvedHistoryToken {
  readonly token: HistoryToken;
  readonly release: number | null;
}

/** Resolves a token, or `null` when it is not in the closed list (the caller shows it raw). */
export function resolveHistoryToken(field: string): ResolvedHistoryToken | null {
  if (Object.hasOwn(HISTORY_TOKENS, field)) return { token: HISTORY_TOKENS[field], release: null };
  const match = RELEASE_TOKEN.exec(field);
  if (match && Object.hasOwn(RELEASE_TOKENS, match[2])) {
    return { token: RELEASE_TOKENS[match[2]], release: Number(match[1]) };
  }
  return null;
}
