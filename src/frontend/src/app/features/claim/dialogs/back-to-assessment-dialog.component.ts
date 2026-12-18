import { ChangeDetectionStrategy, Component, signal, viewChild } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MatDialog, MatDialogActions, MatDialogClose, MatDialogContent, MatDialogRef, MatDialogTitle } from '@angular/material/dialog';
import { MatProgressSpinner } from '@angular/material/progress-spinner';
import { apiPaths } from '../../../core/api/api-paths';
import { CommandSubmission } from '../../../core/command/command-submission';
import { ClaimAction, ClaimSummary, ReasonRequest } from '../../../core/models/api.models';
import { DialogErrorSummaryComponent, DialogFieldError } from '../../../shared/error-summary/dialog-error-summary.component';
import { ReasonFieldComponent } from '../../../shared/reason-field/reason-field.component';
import { RefusalAlertComponent } from '../../../shared/refusal-alert/refusal-alert.component';
import { StaleChangePanelComponent } from '../../../shared/stale-change-panel/stale-change-panel.component';
import { UnknownOutcomeComponent } from '../../../shared/unknown-outcome/unknown-outcome.component';
import { ClaimDialogData, ClaimDialogResult, DIALOG_MAX_WIDTH, DIALOG_WIDTH, SingleStepClaimDialog } from './claim-command-dialog';

const BACK_TITLE_ID = 'py-back-to-assessment-title';
const BACK_LEAD_ID = 'py-back-to-assessment-lead';

/** D-06 data (R5-2): see `ClaimDialogData`. */
export type BackToAssessmentDialogData = ClaimDialogData;

/**
 * D-06 Back to assessment (design: Angular "Components" `BackToAssessmentDialogComponent`; ui-spec D-06;
 * US-19; FR-28; E27). Opened from ⋮ "Back to assessment…" on an Approved claim.
 *
 * - One required Reason (`ReasonFieldComponent`, E03 rule).
 * - Sends E27 `ReasonRequest`; refusals such as `PAYMENT_PENDING` show verbatim at the top. Everything
 *   else as `ClaimCommandDialog`.
 */
@Component({
  selector: 'app-back-to-assessment-dialog',
  standalone: true,
  imports: [
    DialogErrorSummaryComponent, MatButton, MatDialogActions, MatDialogClose, MatDialogContent, MatDialogTitle,
    MatProgressSpinner, ReasonFieldComponent, RefusalAlertComponent, StaleChangePanelComponent, UnknownOutcomeComponent,
  ],
  providers: [CommandSubmission],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h2 mat-dialog-title [id]="titleId">{{ m.t('claim.dialogs.backToAssessment.title', { claimNumber: claimNumber() }) }}</h2>
    <mat-dialog-content [attr.aria-busy]="submission.isBusy()">
      <app-dialog-error-summary [errors]="summaryErrors()" [attempt]="summaryAttempt()" />
      @if (staleRefusal(); as refusal) {
        <app-stale-change-panel [refusal]="refusal" [noLongerAvailable]="noLongerAvailable()" [focusOnShow]="true" (reload)="reloadClaim()" />
      } @else if (otherRefusal(); as refusal) {
        <app-refusal-alert [refusal]="refusal" [focusOnShow]="true" (takeOver)="onTakeOver()" (allowedActionsChange)="onAllowedActions($event)" />
      }
      <app-unknown-outcome [submission]="submission" (checked)="finish($event)" />
      <p class="py-status-dialog__lead" [id]="leadId">{{ m.t('claim.dialogs.backToAssessment.lead') }}</p>
      <app-reason-field
        label="claim.dialogs.backToAssessment.reason"
        fieldId="py-back-to-assessment-reason"
        [submitted]="submitted()"
        [(value)]="reason"
      />
      <p class="py-status-dialog__required">{{ m.t('common.requiredNote') }}</p>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button type="button" class="py-status-dialog__cancel" mat-dialog-close [disabled]="submission.isBusy()">
        {{ m.t('common.cancel') }}
      </button>
      <button
        mat-flat-button
        type="button"
        class="py-status-dialog__confirm"
        [disabled]="!canSubmit()"
        [attr.aria-busy]="submission.isBusy()"
        (click)="confirm()"
      >
        @if (submission.isBusy()) {
          <mat-progress-spinner mode="indeterminate" diameter="18" aria-hidden="true" />
          {{ m.t('common.saving') }}
        } @else {
          {{ m.t('claim.dialogs.backToAssessment.confirm') }}
        }
      </button>
    </mat-dialog-actions>
  `,
  styles: `
    app-stale-change-panel,
    app-refusal-alert,
    app-unknown-outcome {
      margin-bottom: 12px;
    }

    .py-status-dialog__lead {
      margin: 0 0 16px;
    }

    .py-status-dialog__required {
      margin: 0;
      font: var(--mat-sys-body-small);
      color: var(--mat-sys-on-surface-variant);
    }

    .py-status-dialog__confirm mat-progress-spinner {
      display: inline-block;
      margin-inline-end: 8px;
      vertical-align: middle;
    }
  `,
})
export class BackToAssessmentDialogComponent extends SingleStepClaimDialog {
  protected readonly titleId = BACK_TITLE_ID;
  protected readonly leadId = BACK_LEAD_ID;

  protected readonly reason = signal('');

  private readonly reasonField = viewChild.required(ReasonFieldComponent);

  /** Opens D-06 (R5-2): the only way the header opens it. */
  static open(
    dialog: MatDialog, data: BackToAssessmentDialogData,
  ): MatDialogRef<BackToAssessmentDialogComponent, ClaimDialogResult> {
    return dialog.open<BackToAssessmentDialogComponent, BackToAssessmentDialogData, ClaimDialogResult>(
      BackToAssessmentDialogComponent, {
        data, injector: data.injector, width: DIALOG_WIDTH, maxWidth: DIALOG_MAX_WIDTH,
        autoFocus: 'first-tabbable', restoreFocus: true, ariaLabelledBy: BACK_TITLE_ID, ariaDescribedBy: BACK_LEAD_ID,
      });
  }

  protected action(): ClaimAction {
    return 'BackToAssessment';
  }

  protected fieldErrors(): readonly DialogFieldError[] {
    const reason = this.reasonField();
    const error = reason.error();
    return error === null ? [] : [{ id: reason.fieldId(), text: error, focus: () => reason.focus() }];
  }

  protected fieldsValid(): boolean {
    return this.reasonField().valid();
  }

  protected request(claimNumber: string): { url: string; body: ReasonRequest } {
    return { url: apiPaths.backToAssessment(claimNumber), body: { reason: this.reason() } };
  }

  protected successMessage(summary: ClaimSummary): string {
    return this.m.t('announce.backToAssessment', { claimNumber: summary.claimNumber });
  }
}
