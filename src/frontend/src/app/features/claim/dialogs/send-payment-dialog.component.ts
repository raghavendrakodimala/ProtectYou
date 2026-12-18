import { ChangeDetectionStrategy, Component, computed } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MatDialog, MatDialogActions, MatDialogContent, MatDialogRef, MatDialogTitle } from '@angular/material/dialog';
import { MatProgressSpinner } from '@angular/material/progress-spinner';
import { apiPaths } from '../../../core/api/api-paths';
import { CommandSubmission } from '../../../core/command/command-submission';
import { ClaimSummary, PaymentAction } from '../../../core/models/api.models';
import { RefusalAlertComponent } from '../../../shared/refusal-alert/refusal-alert.component';
import { StaleChangePanelComponent } from '../../../shared/stale-change-panel/stale-change-panel.component';
import { UnknownOutcomeComponent } from '../../../shared/unknown-outcome/unknown-outcome.component';
import { ClaimDialogResult, DIALOG_MAX_WIDTH, DIALOG_WIDTH } from './claim-command-dialog';
import { PaymentStepDialog, PaymentStepDialogData } from './payment-step-dialog';

/** D-11 data (R5-2): see `PaymentStepDialogData`. */
export type SendPaymentDialogData = PaymentStepDialogData;

/**
 * D-11 Send payment (confirm) (design: Angular "Components" `SendPaymentDialogComponent`, E34; "Screen
 * text"; ui-spec D-11, S-09 "In flight / unknown", §3.3; US-38; FR-64, FR-69, FR-70; AC-38.2, AC-49.7).
 *
 * - Confirms payee, masked account label (the server's `payeeMaskedLabel`, as sent), and the server's
 *   gross, excess applied and net. Vendor payee: "No letter is produced for vendor payments."
 * - "Send payment" posts E34 with `If-Match` and the instruction's idempotency key (`CommandSubmission`,
 *   one per dialog). While in flight it reads "Sending…" with the spinner and both buttons are disabled
 *   (M-07). A refusal shows the server's `detail` in place; a 412 shows the stale-change panel with the
 *   server's text (the own-Send variant included, DQ-5). An unknown outcome shows the shared display
 *   with "Check status" only, never a new send.
 * - On success the returned claim is applied to the store, the snackbar reads "Payment #{n} sent.", and
 *   the dialog closes with the summary (ui-spec §3.3; T9.17b). Everything not payment-specific is `ClaimCommandDialog` (T9.17a).
 */
@Component({
  selector: 'app-send-payment-dialog',
  standalone: true,
  imports: [
    MatButton, MatDialogActions, MatDialogContent, MatDialogTitle, MatProgressSpinner, RefusalAlertComponent,
    StaleChangePanelComponent, UnknownOutcomeComponent,
  ],
  providers: [CommandSubmission],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h2 mat-dialog-title id="py-send-payment-title">{{ m.t('claim.dialogs.sendPayment.title', { number: data.paymentNumber }) }}</h2>
    <mat-dialog-content [attr.aria-busy]="submission.isBusy() ? 'true' : null">
      @if (staleRefusal(); as refusal) {
        <app-stale-change-panel
          [refusal]="refusal"
          [noLongerAvailable]="noLongerAvailable()"
          [focusOnShow]="true"
          (reload)="reloadClaim()"
        />
      }
      <app-refusal-alert [refusal]="otherRefusal()" [focusOnShow]="true" (allowedActionsChange)="onAllowedActions($event)" />
      @if (payment(); as payment) {
        <p class="py-send-payment__question">{{ question() }}</p>
        <p class="py-send-payment__figures">{{ figures() }}</p>
        <p class="py-send-payment__note">
          {{ m.t('claim.dialogs.sendPayment.noRealMoney') }}
          @if (payment.payeeType === 'Vendor') {
            {{ m.t('claim.dialogs.sendPayment.noLetterVendor') }}
          } @else {
            {{ m.t('claim.dialogs.sendPayment.adviceRecorded', { payee: payment.payeeName }) }}
          }
        </p>
      }
      <app-unknown-outcome [submission]="submission" (checked)="finish($event)" />
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button type="button" class="py-send-payment__cancel" [disabled]="submission.isBusy()" (click)="dialogRef.close()">
        {{ m.t('common.cancel') }}
      </button>
      @if (!noLongerAvailable() && !submission.canRetry()) {
        <button
          mat-flat-button
          type="button"
          class="py-send-payment__confirm"
          [disabled]="!canSubmit() || !payment()"
          [attr.aria-busy]="submission.isBusy() ? 'true' : null"
          (click)="confirm()"
        >
          @if (submission.isBusy()) {
            <mat-progress-spinner mode="indeterminate" diameter="18" aria-hidden="true" />
            {{ m.t('claim.dialogs.sendPayment.busy') }}
          } @else {
            {{ m.t('claim.dialogs.sendPayment.confirm') }}
          }
        </button>
      }
    </mat-dialog-actions>
  `,
  styles: `
    :host {
      display: block;
    }

    mat-dialog-content {
      display: flex;
      flex-direction: column;
      gap: 12px;
    }

    mat-dialog-content p {
      margin: 0;
    }

    .py-send-payment__question {
      font: var(--mat-sys-body-large);
      overflow-wrap: anywhere;
    }

    .py-send-payment__figures {
      font-variant-numeric: tabular-nums;
    }

    mat-progress-spinner {
      display: inline-block;
      margin-inline-end: 8px;
      vertical-align: middle;
    }
  `,
})
export class SendPaymentDialogComponent extends PaymentStepDialog {
  /** Opens D-11 with its configuration (T9.12 review R5-2); the opener's injector resolves its store. */
  static open(
    dialog: MatDialog, data: SendPaymentDialogData,
  ): MatDialogRef<SendPaymentDialogComponent, ClaimDialogResult> {
    return dialog.open<SendPaymentDialogComponent, SendPaymentDialogData, ClaimDialogResult>(SendPaymentDialogComponent, {
      data,
      injector: data.injector,
      width: DIALOG_WIDTH,
      maxWidth: DIALOG_MAX_WIDTH,
      ariaLabelledBy: 'py-send-payment-title',
    });
  }

  protected readonly question = computed(() => {
    const payment = this.payment();
    if (!payment) return '';
    const amount = this.amount(payment.net);
    return payment.payeeMaskedLabel
      ? this.m.t('claim.dialogs.sendPayment.question', { amount, payee: payment.payeeName, account: payment.payeeMaskedLabel })
      : this.m.t('claim.dialogs.sendPayment.questionNoAccount', { amount, payee: payment.payeeName });
  });

  protected readonly figures = computed(() => {
    const payment = this.payment();
    if (!payment) return '';
    return this.m.t('claim.dialogs.sendPayment.figures', {
      gross: this.amount(payment.gross),
      excess: this.amount(payment.excessApplied),
      net: this.amount(payment.net),
    });
  });

  protected paymentAction(): PaymentAction {
    return 'Send';
  }

  protected request(claimNumber: string): { url: string; body: null } {
    return { url: apiPaths.paymentSend(claimNumber, this.data.paymentNumber), body: null };
  }

  /** The success snackbar (ui-spec §3.3, D-11; T9.17b). */
  protected override successMessage(summary: ClaimSummary): string {
    void summary;
    return this.m.t('announce.paymentSent', { paymentNumber: this.data.paymentNumber });
  }
}
