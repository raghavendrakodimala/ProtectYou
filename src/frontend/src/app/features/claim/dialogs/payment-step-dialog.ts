import { Directive, computed, inject, signal } from '@angular/core';
import { MAT_DIALOG_DATA } from '@angular/material/dialog';
import { ClaimAction, Money, PaymentAction, PaymentSummary } from '../../../core/models/api.models';
import { DialogFieldError } from '../../../shared/error-summary/dialog-error-summary.component';
import { ClaimDialogData, SingleStepClaimDialog } from './claim-command-dialog';

/**
 * D-11…D-13 data (R5-2; T9.14 review R1 response, "T9.17"): the opener's injector, which resolves the
 * opener's own `ClaimStore` (the transfer page's instance, or the claim page's for the Payments section),
 * and the payment, by number.
 */
export interface PaymentStepDialogData extends ClaimDialogData {
  readonly paymentNumber: number;
}

/**
 * The payment-specific members of the payment-step dialogs D-11 Send, D-12 Cancel and D-13 Simulate bank
 * rejection, on the one claim dialog base (T9.14 review R1 response, "T9.17"; code audit T9.17 items 2, 3,
 * 9, 11; built by T9.17a). Everything else (refusals, D-22 stale panel, unknown outcome and the reload when
 * closed while it is unknown, busy state, the versioned send) is `ClaimCommandDialog`.
 *
 * - The payment is read from the store by number (`payment`).
 * - "Step still allowed" is the payment's own `allowedActions` (`paymentAction()`), not the claim's: after
 *   "Reload claim" or an `INVALID_TRANSITION` refusal, `noLongerAvailable` is true when the updated payment
 *   no longer offers the step (§3.3).
 * - The dialog's only step is the confirm step, so the instruction starts when it opens (batch L).
 * - A success is the base `finish()`: it applies the returned claim, shows the snackbar (5 s, polite) with
 *   each dialog's `successMessage` and closes with the summary (`ClaimDialogResult`). The snackbar is the
 *   only success announcement (ui-spec §3.3; code audit T9.17a item 1; T9.17b).
 */
@Directive()
export abstract class PaymentStepDialog extends SingleStepClaimDialog {
  protected readonly data = inject<PaymentStepDialogData>(MAT_DIALOG_DATA);

  /** Set by "Reload claim" or an `INVALID_TRANSITION` refusal: the step is checked against the payment. */
  private readonly stepCheck = signal(false);

  /** The payment this dialog acts on, from the store. */
  protected readonly payment = computed<PaymentSummary | undefined>(() =>
    this.store.payments().find((p) => p.paymentNumber === this.data.paymentNumber));

  /** The server still offers this step on the payment (its `allowedActions`). */
  private readonly stepAllowed = computed(() => this.payment()?.allowedActions.includes(this.paymentAction()) ?? false);

  /** After "Reload claim" or an `INVALID_TRANSITION` refusal, the payment no longer offers this step (§3.3). */
  protected override readonly noLongerAvailable = computed(() =>
    this.stepCheck() && this.store.summary() !== undefined && !this.stepAllowed());

  constructor() {
    super();
    // The confirm step is the dialog's only step: the instruction starts when it opens (batch L).
    this.submission.startInstruction();
  }

  /** The payment action this dialog performs (checked against the payment's `allowedActions`). */
  protected abstract paymentAction(): PaymentAction;

  /**
   * The claim-level action behind every payment step (FR-63: the assignee on an open claim). The "still
   * allowed" check reads the payment's own `allowedActions` instead (`noLongerAvailable` above).
   */
  protected action(): ClaimAction {
    return 'OpenTransferPage';
  }

  /** D-11 and D-13 have no field; D-12 overrides these with its reason. */
  protected fieldErrors(): readonly DialogFieldError[] {
    return [];
  }

  protected fieldsValid(): boolean {
    return true;
  }

  protected override reloadClaim(): void {
    this.stepCheck.set(true);
    super.reloadClaim();
  }

  protected override onAllowedActions(actions: readonly ClaimAction[]): void {
    this.stepCheck.set(true);
    super.onAllowedActions(actions);
  }

  /** An amount with its currency's minor units from E03; empty until E03 has loaded. */
  protected amount(value: Money): string {
    return this.money(value) ?? '';
  }
}
