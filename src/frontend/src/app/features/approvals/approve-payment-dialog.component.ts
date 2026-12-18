import { ChangeDetectionStrategy, Component } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MatDialog, MatDialogActions, MatDialogContent, MatDialogRef, MatDialogTitle } from '@angular/material/dialog';
import { MatProgressSpinner } from '@angular/material/progress-spinner';
import { apiPaths } from '../../core/api/api-paths';
import { CommandSubmission } from '../../core/command/command-submission';
import { RefusalAlertComponent } from '../../shared/refusal-alert/refusal-alert.component';
import { StaleChangePanelComponent } from '../../shared/stale-change-panel/stale-change-panel.component';
import { UnknownOutcomeComponent } from '../../shared/unknown-outcome/unknown-outcome.component';
import {
  ApprovalDecisionDialog, ApprovalDecisionDialogData, ApprovalDecisionResult,
} from './approval-decision-dialog';
import { DIALOG_MAX_WIDTH, DIALOG_WIDTH } from '../claim/dialogs/claim-command-dialog';

/**
 * D-20 Approve payment (design: `ApprovePaymentDialogComponent`, E43; ui-spec D-20, F-09; US-66; FR-140).
 * Names the payment, its net, the payee and the threshold in force (when the opener knows it); "Approve
 * payment" posts E43 with `If-Match` and the instruction's key, "Keep waiting" closes. Everything else is
 * `ApprovalDecisionDialog`.
 */
@Component({
  selector: 'app-approve-payment-dialog',
  standalone: true,
  imports: [
    MatButton, MatDialogActions, MatDialogContent, MatDialogTitle, MatProgressSpinner, RefusalAlertComponent,
    StaleChangePanelComponent, UnknownOutcomeComponent,
  ],
  providers: [CommandSubmission],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h2 mat-dialog-title id="py-approve-payment-title">
      {{ m.t('approvals.dialog.approve.title', { number: data.paymentNumber }) }}
    </h2>
    <mat-dialog-content [attr.aria-busy]="submission.isBusy() ? 'true' : null">
      @if (staleRefusal(); as refusal) {
        <app-stale-change-panel [refusal]="refusal" [focusOnShow]="true" (reload)="reload()" />
      }
      <app-refusal-alert [refusal]="otherRefusal()" [focusOnShow]="true" />
      <p class="py-approve-payment__summary">{{ summaryText() }}</p>
      <app-unknown-outcome [submission]="submission" (checked)="finish($event)" />
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button type="button" class="py-approve-payment__keep" [disabled]="submission.isBusy()" (click)="close()">
        {{ m.t('approvals.dialog.approve.keep') }}
      </button>
      @if (!submission.canRetry()) {
        <button
          mat-flat-button
          type="button"
          class="py-approve-payment__confirm"
          [disabled]="!canSubmit()"
          [attr.aria-busy]="submission.isBusy() ? 'true' : null"
          (click)="send()"
        >
          @if (submission.isBusy()) {
            <mat-progress-spinner mode="indeterminate" diameter="18" aria-hidden="true" />
            {{ m.t('approvals.dialog.approve.busy') }}
          } @else {
            {{ m.t('approvals.dialog.approve.confirm') }}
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
export class ApprovePaymentDialogComponent extends ApprovalDecisionDialog {
  /** Opens D-20; the opener applies the result. */
  static open(
    dialog: MatDialog, data: ApprovalDecisionDialogData,
  ): MatDialogRef<ApprovePaymentDialogComponent, ApprovalDecisionResult> {
    return dialog.open<ApprovePaymentDialogComponent, ApprovalDecisionDialogData, ApprovalDecisionResult>(
      ApprovePaymentDialogComponent, {
        data,
        width: DIALOG_WIDTH,
        maxWidth: DIALOG_MAX_WIDTH,
        ariaLabelledBy: 'py-approve-payment-title',
      });
  }

  protected readonly summaryText = (): string => {
    const { paymentNumber, claimNumber, net, payeeName, threshold } = this.data;
    return threshold === null
      ? this.m.t('approvals.dialog.approve.summaryNoThreshold', {
        number: paymentNumber, claimNumber, net: this.amount(net), payee: payeeName,
      })
      : this.m.t('approvals.dialog.approve.summary', {
        number: paymentNumber, claimNumber, net: this.amount(net), payee: payeeName, threshold: this.amount(threshold),
      });
  };

  protected request(): { url: string; body: unknown } {
    return { url: apiPaths.approvalApprove(this.data.claimNumber, this.data.paymentNumber), body: null };
  }

  protected successMessage(): string {
    return this.m.t('announce.paymentApproved', { paymentNumber: this.data.paymentNumber });
  }
}
