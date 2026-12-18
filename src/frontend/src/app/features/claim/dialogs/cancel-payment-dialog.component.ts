import { ChangeDetectionStrategy, Component, computed, signal, viewChild } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MatDialog, MatDialogActions, MatDialogContent, MatDialogRef, MatDialogTitle } from '@angular/material/dialog';
import { MatProgressSpinner } from '@angular/material/progress-spinner';
import { apiPaths } from '../../../core/api/api-paths';
import { CommandSubmission } from '../../../core/command/command-submission';
import { ClaimSummary, PaymentAction, ReasonRequest } from '../../../core/models/api.models';
import { DialogErrorSummaryComponent, DialogFieldError } from '../../../shared/error-summary/dialog-error-summary.component';
import { ReasonFieldComponent } from '../../../shared/reason-field/reason-field.component';
import { RefusalAlertComponent } from '../../../shared/refusal-alert/refusal-alert.component';
import { StaleChangePanelComponent } from '../../../shared/stale-change-panel/stale-change-panel.component';
import { UnknownOutcomeComponent } from '../../../shared/unknown-outcome/unknown-outcome.component';
import { ClaimDialogResult, DIALOG_MAX_WIDTH, DIALOG_WIDTH } from './claim-command-dialog';
import { PaymentStepDialog, PaymentStepDialogData } from './payment-step-dialog';

/** D-12 data (R5-2): see `PaymentStepDialogData`. */
export type CancelPaymentDialogData = PaymentStepDialogData;

/** The reason textarea's id, for the error summary link. */
const REASON_FIELD_ID = 'py-cancel-payment-reason';

/**
 * D-12 Cancel payment (design: Angular "Components" `CancelPaymentDialogComponent`, E36 `ReasonRequest`;
 * "Screen text"; ui-spec D-12, §9.7 "Error summary"; US-40, US-67; FR-66; AC-40.1).
 *
 * - Reason (length from E03 through `ReasonFieldComponent`) and the summary "Cancelling frees net … and
 *   gives back excess …", both amounts the server's (`net`, `excessApplied`), no arithmetic.
 * - "Cancel payment" posts E36 with `If-Match` and the instruction's key; the dismiss button reads "Keep
 *   payment". With an invalid reason nothing is sent: the shared error summary (`DialogErrorSummaryComponent`,
 *   code audit T9.17 item 11) takes focus and links the field.
 * - Refusals in place (412: stale-change panel), unknown outcome with "Check status" only; on success the
 *   returned claim is applied, the snackbar reads "Payment #{n} cancelled." and the dialog closes with the
 *   summary (ui-spec §3.3, D-12; T9.17b). Everything not payment-specific is
 *   `ClaimCommandDialog` (T9.17a).
 */
@Component({
  selector: 'app-cancel-payment-dialog',
  standalone: true,
  imports: [
    DialogErrorSummaryComponent, MatButton, MatDialogActions, MatDialogContent, MatDialogTitle, MatProgressSpinner,
    ReasonFieldComponent,
    RefusalAlertComponent, StaleChangePanelComponent, UnknownOutcomeComponent,
  ],
  providers: [CommandSubmission],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h2 mat-dialog-title id="py-cancel-payment-title">{{ m.t('claim.dialogs.cancelPayment.title', { number: data.paymentNumber }) }}</h2>
    <mat-dialog-content [attr.aria-busy]="submission.isBusy() ? 'true' : null">
      <app-dialog-error-summary [errors]="summaryErrors()" [attempt]="summaryAttempt()" />
      @if (staleRefusal(); as refusal) {
        <app-stale-change-panel
          [refusal]="refusal"
          [noLongerAvailable]="noLongerAvailable()"
          [focusOnShow]="true"
          (reload)="reloadClaim()"
        />
      }
      <app-refusal-alert [refusal]="otherRefusal()" [focusOnShow]="true" (allowedActionsChange)="onAllowedActions($event)" />
      @if (summaryText(); as summaryText) {
        <p class="py-cancel-payment__summary">{{ summaryText }}</p>
      }
      <app-reason-field
        [(value)]="reason"
        label="claim.dialogs.cancelPayment.reason"
        [submitted]="submitted()"
        [fieldId]="reasonFieldId"
      />
      <app-unknown-outcome [submission]="submission" (checked)="finish($event)" />
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button type="button" class="py-cancel-payment__keep" [disabled]="submission.isBusy()" (click)="dialogRef.close()">
        {{ m.t('claim.dialogs.cancelPayment.keep') }}
      </button>
      @if (!noLongerAvailable() && !submission.canRetry()) {
        <button
          mat-flat-button
          type="button"
          class="py-cancel-payment__confirm"
          [disabled]="!canSubmit() || !payment()"
          [attr.aria-busy]="submission.isBusy() ? 'true' : null"
          (click)="confirm()"
        >
          @if (submission.isBusy()) {
            <mat-progress-spinner mode="indeterminate" diameter="18" aria-hidden="true" />
            {{ m.t('claim.dialogs.cancelPayment.busy') }}
          } @else {
            {{ m.t('claim.dialogs.cancelPayment.confirm') }}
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

    mat-progress-spinner {
      display: inline-block;
      margin-inline-end: 8px;
      vertical-align: middle;
    }
  `,
})
export class CancelPaymentDialogComponent extends PaymentStepDialog {
  protected readonly reasonFieldId = REASON_FIELD_ID;
  protected readonly reason = signal('');
  private readonly reasonField = viewChild.required(ReasonFieldComponent);

  /** Opens D-12 with its configuration (T9.12 review R5-2); the opener's injector resolves its store. */
  static open(
    dialog: MatDialog, data: CancelPaymentDialogData,
  ): MatDialogRef<CancelPaymentDialogComponent, ClaimDialogResult> {
    return dialog.open<CancelPaymentDialogComponent, CancelPaymentDialogData, ClaimDialogResult>(
      CancelPaymentDialogComponent, {
        data,
        injector: data.injector,
        width: DIALOG_WIDTH,
        maxWidth: DIALOG_MAX_WIDTH,
        ariaLabelledBy: 'py-cancel-payment-title',
      });
  }

  protected readonly summaryText = computed(() => {
    const payment = this.payment();
    if (!payment) return null;
    return this.m.t('claim.dialogs.cancelPayment.summary', {
      net: this.amount(payment.net),
      excess: this.amount(payment.excessApplied),
    });
  });

  protected paymentAction(): PaymentAction {
    return 'Cancel';
  }

  protected override fieldErrors(): readonly DialogFieldError[] {
    const reason = this.reasonField();
    const error = reason.error();
    return error === null ? [] : [{ id: reason.fieldId(), text: error, focus: () => reason.focus() }];
  }

  protected override fieldsValid(): boolean {
    return this.reasonField().valid();
  }

  /** The success snackbar (ui-spec §3.3, D-12; T9.17b). */
  protected override successMessage(summary: ClaimSummary): string {
    void summary;
    return this.m.t('announce.paymentCancelled', { paymentNumber: this.data.paymentNumber });
  }

  protected request(claimNumber: string): { url: string; body: ReasonRequest } {
    return { url: apiPaths.paymentCancel(claimNumber, this.data.paymentNumber), body: { reason: this.reason() } };
  }
}
