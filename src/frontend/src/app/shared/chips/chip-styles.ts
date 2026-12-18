import { ClaimStatus, NeedsAttentionFlag, PaymentStatus } from '../../core/models/api.models';

/**
 * Icons and tones of the chips (ui-spec §8.1, §8.2, §8.6.3). An icon is a Material Symbols ligature
 * name, not user text: it is always rendered with `aria-hidden="true"` beside the visible text
 * (R7.1-3). The text itself comes from `MessageService.enumLabel` (H52).
 */

/** A status tone of §8.6.3 (`--py-status-<tone>-*`). */
export type ChipTone = 'neutral' | 'blue' | 'purple' | 'green' | 'dark' | 'red';

export interface ChipStyle {
  readonly icon: string;
  readonly tone: ChipTone;
}

/** ui-spec §8.1 claim statuses. */
export const CLAIM_STATUS_CHIPS: { readonly [S in ClaimStatus]: ChipStyle } = {
  Lodged: { icon: 'inbox', tone: 'neutral' },
  InAssessment: { icon: 'manage_search', tone: 'blue' },
  AwaitingInformation: { icon: 'hourglass_top', tone: 'purple' },
  Approved: { icon: 'task_alt', tone: 'green' },
  Closed: { icon: 'lock', tone: 'dark' },
};

/** ui-spec §8.1 payment statuses (MVP members; S2 adds its own with its task). */
export const PAYMENT_STATUS_CHIPS: { readonly [S in PaymentStatus]: ChipStyle } = {
  Requested: { icon: 'schedule', tone: 'blue' },
  Confirmed: { icon: 'check_circle', tone: 'green' },
  Failed: { icon: 'error', tone: 'red' },
  Cancelled: { icon: 'block', tone: 'neutral' },
  // S2: Authorised is "Approved by Claims Manager"; Rejected is final.
  Authorised: { icon: 'verified', tone: 'green' },
  Rejected: { icon: 'cancel', tone: 'red' },
};

/** Stretch 2: a `Requested` payment awaiting the Claims Manager (ui-spec §8.1, "Awaiting approval"). */
export const AWAITING_APPROVAL_CHIP: ChipStyle = { icon: 'hourglass_top', tone: 'purple' };

/** ui-spec §8.2 flag icons; all flags share one neutral tone (OQ-UI-08). */
export const FLAG_ICONS: { readonly [F in NeedsAttentionFlag]: string } = {
  PickUpOverdue: 'alarm',
  CoverageAlert: 'gpp_maybe',
  PaymentNeedsAction: 'payments',
  FollowUpOverdue: 'event_busy',
  NoReserveSet: 'account_balance_wallet',
  NoFollowUpDate: 'event',
  ReplyOwed: 'mark_email_unread',
};

/** The fixed chip order of ui-spec §8.2 (the table order), so the eye learns positions. */
export const FLAG_ORDER: readonly NeedsAttentionFlag[] = [
  'PickUpOverdue',
  'CoverageAlert',
  'PaymentNeedsAction',
  'FollowUpOverdue',
  'NoReserveSet',
  'NoFollowUpDate',
  'ReplyOwed',
];
