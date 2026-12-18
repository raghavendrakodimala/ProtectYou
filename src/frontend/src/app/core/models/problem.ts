/**
 * Refusals (design: HLD-5.6, LLD-2.7 "Domain error catalogue and HTTP mapping"; Angular
 * "Refusal handling"). `problemInterceptor` turns an `application/problem+json` response into
 * a `Refusal`; the SPA shows `detail` verbatim (NFR-03) and never writes refusal text itself.
 */

/** Stable error codes of the MVP catalogue (LLD-2.7). S1/S2 add their codes in their stretch tasks. */
export type RefusalCode =
  | 'VALIDATION_FAILED'
  | 'IDEMPOTENCY_KEY_REQUIRED'
  | 'UNAUTHENTICATED'
  | 'SIGN_IN_FAILED'
  | 'ROLE_NOT_PERMITTED'
  | 'NOT_ASSIGNEE'
  | 'ROUTE_NOT_FOUND'
  | 'CLAIM_NOT_FOUND'
  | 'PAYMENT_NOT_FOUND'
  | 'DOCUMENT_NOT_FOUND'
  | 'LETTER_NOT_FOUND'
  | 'INVALID_TRANSITION'
  | 'CLAIM_CLOSED'
  | 'PAYMENT_PENDING'
  | 'INDEMNITY_BEFORE_APPROVAL'
  | 'TAKE_OVER_NOT_ALLOWED'
  | 'PAYMENT_INVALID_TRANSITION'
  | 'STALE_VERSION'
  | 'DOCUMENT_TOO_LARGE'
  | 'REQUEST_TOO_LARGE'
  | 'DOCUMENT_TYPE_NOT_ALLOWED'
  | 'COVERAGE_OVERRIDE_REQUIRED'
  | 'INDEMNITY_OUTSTANDING_REQUIRED'
  | 'PAYMENT_EXCEEDS_OUTSTANDING'
  | 'PAYMENT_AMOUNT_NOT_POSITIVE'
  | 'PAYMENT_WITHIN_EXCESS'
  | 'PAYEE_NOT_ALLOWED'
  | 'AMOUNT_INVALID'
  | 'RESERVE_BELOW_FLOOR'
  | 'OUTSIDE_POLICY_PERIOD_NOT_ALLOWED'
  | 'DECLINE_REASON_NOT_ALLOWED_IN_MARKET'
  | 'DECLINE_DETAILS_REQUIRED'
  | 'OUTCOME_MISMATCH'
  | 'DUPLICATE_ORIGINAL_INVALID'
  | 'REASON_LENGTH_INVALID'
  | 'FOLLOW_UP_DATE_IN_PAST'
  | 'TEXT_LENGTH_INVALID'
  | 'RECIPIENT_NOT_ALLOWED'
  | 'MESSAGE_DOCUMENT_LIMIT_EXCEEDED'
  | 'RETRY_TARGET_INVALID'
  | 'CLAIM_NUMBER_CONFIRMATION_REQUIRED'
  | 'IDEMPOTENCY_KEY_REUSED'
  | 'IF_MATCH_REQUIRED'
  | 'INTERNAL_ERROR'
  // H54 (LLD-H54 "Catalogue additions"): 429 and 504.
  | 'RATE_LIMITED'
  | 'REQUEST_TIMEOUT';
// S1/S2 add 'MANAGER_ONLY'; S2 adds 'NOT_PERMITTED_TO_APPROVE' | 'APPROVAL_REQUIRED'
// | 'PAYMENT_NOT_AWAITING_APPROVAL' | 'REJECT_REASON_REQUIRED'

/** A refusal as the SPA holds it (design: Angular "TypeScript interfaces"). */
export interface Refusal { code: string; status: number; detail: string; traceId: string;
  extensions: Record<string, unknown>; }

/** True for the `STALE_VERSION` refusal (D-22: the claim changed since it was read). */
export function isStaleRefusal(refusal: Refusal | null | undefined): boolean {
  return refusal?.code === 'STALE_VERSION';
}
