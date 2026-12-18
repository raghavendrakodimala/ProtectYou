import { ChangeDetectionStrategy, Component, computed, signal, viewChild } from '@angular/core';
import { MatButton } from '@angular/material/button';
import {
  MatDialog, MatDialogActions, MatDialogClose, MatDialogContent, MatDialogRef, MatDialogTitle,
} from '@angular/material/dialog';
import { MatProgressSpinner } from '@angular/material/progress-spinner';
import { apiPaths } from '../../../core/api/api-paths';
import { CommandSubmission } from '../../../core/command/command-submission';
import { formatCalendarDate } from '../../../core/format/date.pipes';
import { AskForInformationRequest, ClaimAction, ClaimSummary } from '../../../core/models/api.models';
import { DialogErrorSummaryComponent, DialogFieldError } from '../../../shared/error-summary/dialog-error-summary.component';
import { ReasonFieldComponent } from '../../../shared/reason-field/reason-field.component';
import { RefusalAlertComponent } from '../../../shared/refusal-alert/refusal-alert.component';
import { StaleChangePanelComponent } from '../../../shared/stale-change-panel/stale-change-panel.component';
import { UnknownOutcomeComponent } from '../../../shared/unknown-outcome/unknown-outcome.component';
import {
  ClaimDialogData, ClaimDialogResult, DIALOG_MAX_WIDTH, DIALOG_WIDTH, SingleStepClaimDialog, initialFollowUpDate,
} from './claim-command-dialog';
import { FollowUpDateFieldComponent } from './follow-up-date-field.component';

/** The ids the D-02 configuration and template share. */
const ASK_TITLE_ID = 'py-ask-for-information-title';
const ASK_LEAD_ID = 'py-ask-for-information-lead';

/** D-02 data (R5-2): see `ClaimDialogData`. */
export type AskForInformationDialogData = ClaimDialogData;

/**
 * D-02 Ask for information (design: Angular "Components" `AskForInformationDialogComponent`; ui-spec
 * D-02, §9.7, wireframe `d-02`; OQ-UI-20; US-17; FR-25, AC-17.1…AC-17.3; E24).
 *
 * - Reason (`ReasonFieldComponent`, E03 rule) and follow-up date (required, minimum business today),
 *   the date prefilled with the claim's current follow-up date when it is today or later.
 * - Sends E24 `AskForInformationRequest`; success snackbar "Information requested. Follow-up {date}."
 *   (`announce.informationRequested`). Everything else as `ClaimCommandDialog`.
 */
@Component({
  selector: 'app-ask-for-information-dialog',
  standalone: true,
  imports: [
    DialogErrorSummaryComponent, FollowUpDateFieldComponent, MatButton, MatDialogActions, MatDialogClose,
    MatDialogContent, MatDialogTitle, MatProgressSpinner, ReasonFieldComponent, RefusalAlertComponent,
    StaleChangePanelComponent, UnknownOutcomeComponent,
  ],
  providers: [CommandSubmission],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h2 mat-dialog-title [id]="titleId">{{ m.t('claim.dialogs.askForInformation.title', { claimNumber: claimNumber() }) }}</h2>
    <mat-dialog-content [attr.aria-busy]="submission.isBusy()">
      <app-dialog-error-summary [errors]="summaryErrors()" [attempt]="summaryAttempt()" />
      @if (staleRefusal(); as refusal) {
        <app-stale-change-panel [refusal]="refusal" [noLongerAvailable]="noLongerAvailable()" [focusOnShow]="true" (reload)="reloadClaim()" />
      } @else if (otherRefusal(); as refusal) {
        <app-refusal-alert [refusal]="refusal" [focusOnShow]="true" (takeOver)="onTakeOver()" (allowedActionsChange)="onAllowedActions($event)" />
      }
      <app-unknown-outcome [submission]="submission" (checked)="finish($event)" />
      <p class="py-status-dialog__lead" [id]="leadId">{{ m.t('claim.dialogs.askForInformation.lead') }}</p>
      <app-reason-field
        label="claim.dialogs.askForInformation.reason"
        fieldId="py-ask-for-information-reason"
        [submitted]="submitted()"
        [(value)]="reason"
      />
      @if (businessToday(); as today) {
        <app-follow-up-date-field
          fieldId="py-ask-for-information-date"
          [minDate]="today"
          [submitted]="submitted()"
          [(value)]="followUpDate"
        />
      }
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
          {{ m.t('claim.dialogs.askForInformation.confirm') }}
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
export class AskForInformationDialogComponent extends SingleStepClaimDialog {
  protected readonly titleId = ASK_TITLE_ID;
  protected readonly leadId = ASK_LEAD_ID;

  protected readonly reason = signal('');
  protected readonly followUpDate = signal<string | null>(initialFollowUpDate(this.store.summary()));
  protected readonly businessToday = computed(() => this.store.summary()?.businessToday ?? null);

  private readonly reasonField = viewChild.required(ReasonFieldComponent);
  private readonly dateField = viewChild(FollowUpDateFieldComponent);

  /** Opens D-02 (R5-2): the only way the header opens it. */
  static open(
    dialog: MatDialog, data: AskForInformationDialogData,
  ): MatDialogRef<AskForInformationDialogComponent, ClaimDialogResult> {
    return dialog.open<AskForInformationDialogComponent, AskForInformationDialogData, ClaimDialogResult>(
      AskForInformationDialogComponent, {
        data, injector: data.injector, width: DIALOG_WIDTH, maxWidth: DIALOG_MAX_WIDTH,
        autoFocus: 'first-tabbable', restoreFocus: true, ariaLabelledBy: ASK_TITLE_ID, ariaDescribedBy: ASK_LEAD_ID,
      });
  }

  protected action(): ClaimAction {
    return 'AskForInformation';
  }

  protected fieldErrors(): readonly DialogFieldError[] {
    const errors: DialogFieldError[] = [];
    const reason = this.reasonField();
    const reasonError = reason.error();
    if (reasonError !== null) errors.push({ id: reason.fieldId(), text: reasonError, focus: () => reason.focus() });
    const date = this.dateField();
    const dateError = date?.error() ?? null;
    if (date && dateError !== null) errors.push({ id: date.fieldId(), text: dateError, focus: () => date.focus() });
    return errors;
  }

  protected fieldsValid(): boolean {
    return this.reasonField().valid() && this.dateField()?.valid() === true;
  }

  protected request(claimNumber: string): { url: string; body: AskForInformationRequest } {
    return {
      url: apiPaths.askForInformation(claimNumber),
      body: { reason: this.reason(), followUpDate: this.followUpDate() },
    };
  }

  protected successMessage(summary: ClaimSummary): string {
    const date = summary.followUpDate ?? this.followUpDate();
    return this.m.t('announce.informationRequested', { date: date === null ? '' : formatCalendarDate(date) });
  }
}
