import { ChangeDetectionStrategy, Component, signal, viewChild } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MatDialog, MatDialogActions, MatDialogContent, MatDialogRef, MatDialogTitle } from '@angular/material/dialog';
import { MatProgressSpinner } from '@angular/material/progress-spinner';
import { apiPaths } from '../../core/api/api-paths';
import { CommandSubmission } from '../../core/command/command-submission';
import { ReasonRequest } from '../../core/models/api.models';
import { DialogErrorSummaryComponent, DialogFieldError } from '../../shared/error-summary/dialog-error-summary.component';
import { ReasonFieldComponent } from '../../shared/reason-field/reason-field.component';
import { RefusalAlertComponent } from '../../shared/refusal-alert/refusal-alert.component';
import { StaleChangePanelComponent } from '../../shared/stale-change-panel/stale-change-panel.component';
import { UnknownOutcomeComponent } from '../../shared/unknown-outcome/unknown-outcome.component';
import {
  ApprovalDecisionDialog, ApprovalDecisionDialogData, ApprovalDecisionResult,
} from './approval-decision-dialog';
import { DIALOG_MAX_WIDTH, DIALOG_WIDTH } from '../claim/dialogs/claim-command-dialog';

/** The reason textarea's id, for the error summary link. */
const REASON_FIELD_ID = 'py-reject-payment-reason';

/**
 * D-21 Reject payment (design: `RejectPaymentDialogComponent`, E44 `ReasonRequest`; ui-spec D-21, F-09; US-67;
 * FR-140). A reason of the configured length (E03) is required; with an invalid reason nothing is sent and the
 * shared error summary takes focus. The summary line says rejecting is final and what it frees. Everything else
 * is `ApprovalDecisionDialog`.
 */
@Component({
  selector: 'app-reject-payment-dialog',
  standalone: true,
  imports: [
    DialogErrorSummaryComponent, MatButton, MatDialogActions, MatDialogContent, MatDialogTitle, MatProgressSpinner,
    ReasonFieldComponent, RefusalAlertComponent, StaleChangePanelComponent, UnknownOutcomeComponent,
  ],
  providers: [CommandSubmission],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h2 mat-dialog-title id="py-reject-payment-title">
      {{ m.t('approvals.dialog.reject.title', { number: data.paymentNumber }) }}
    </h2>
    <mat-dialog-content [attr.aria-busy]="submission.isBusy() ? 'true' : null">
      <app-dialog-error-summary [errors]="summaryErrors()" [attempt]="summaryAttempt()" />
      @if (staleRefusal(); as refusal) {
        <app-stale-change-panel [refusal]="refusal" [focusOnShow]="true" (reload)="reload()" />
      }
      <app-refusal-alert [refusal]="otherRefusal()" [focusOnShow]="true" />
      <p class="py-reject-payment__summary">{{ summaryText() }}</p>
      <app-reason-field
        [(value)]="reason"
        label="approvals.dialog.reject.reason"
        errorKey="mirror.REJECT_REASON_REQUIRED.Detail"
        [submitted]="submitted()"
        [fieldId]="reasonFieldId"
      />
      <app-unknown-outcome [submission]="submission" (checked)="finish($event)" />
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button type="button" class="py-reject-payment__keep" [disabled]="submission.isBusy()" (click)="close()">
        {{ m.t('approvals.dialog.reject.keep') }}
      </button>
      @if (!submission.canRetry()) {
        <button
          mat-flat-button
          type="button"
          class="py-reject-payment__confirm"
          [disabled]="!canSubmit()"
          [attr.aria-busy]="submission.isBusy() ? 'true' : null"
          (click)="confirm()"
        >
          @if (submission.isBusy()) {
            <mat-progress-spinner mode="indeterminate" diameter="18" aria-hidden="true" />
            {{ m.t('approvals.dialog.reject.busy') }}
          } @else {
            {{ m.t('approvals.dialog.reject.confirm') }}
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
export class RejectPaymentDialogComponent extends ApprovalDecisionDialog {
  protected readonly reasonFieldId = REASON_FIELD_ID;
  protected readonly reason = signal('');
  protected readonly submitted = signal(false);
  protected readonly summaryErrors = signal<readonly DialogFieldError[]>([]);
  protected readonly summaryAttempt = signal(0);
  private readonly reasonField = viewChild.required(ReasonFieldComponent);

  /** Opens D-21; the opener applies the result. */
  static open(
    dialog: MatDialog, data: ApprovalDecisionDialogData,
  ): MatDialogRef<RejectPaymentDialogComponent, ApprovalDecisionResult> {
    return dialog.open<RejectPaymentDialogComponent, ApprovalDecisionDialogData, ApprovalDecisionResult>(
      RejectPaymentDialogComponent, {
        data,
        width: DIALOG_WIDTH,
        maxWidth: DIALOG_MAX_WIDTH,
        ariaLabelledBy: 'py-reject-payment-title',
      });
  }

  protected readonly summaryText = (): string => {
    const { net, excess } = this.data;
    return excess === null
      ? this.m.t('approvals.dialog.reject.summary', { net: this.amount(net) })
      : this.m.t('approvals.dialog.reject.summaryWithExcess', { net: this.amount(net), excess: this.amount(excess) });
  };

  /** The primary button: checks the reason, then sends (again after a refusal). */
  protected async confirm(): Promise<void> {
    if (!this.canSubmit()) return;
    this.submitted.set(true);
    const field = this.reasonField();
    const error = field.error();
    const errors: DialogFieldError[] = error === null ? [] : [{ id: field.fieldId(), text: error, focus: () => field.focus() }];
    this.summaryErrors.set(errors);
    if (errors.length) {
      this.summaryAttempt.update((n) => n + 1);
      return;
    }
    if (!field.valid()) return;
    await this.send();
  }

  protected request(): { url: string; body: ReasonRequest } {
    return {
      url: apiPaths.approvalReject(this.data.claimNumber, this.data.paymentNumber),
      body: { reason: this.reason() },
    };
  }

  protected successMessage(): string {
    return this.m.t('announce.paymentRejected', { paymentNumber: this.data.paymentNumber });
  }
}
