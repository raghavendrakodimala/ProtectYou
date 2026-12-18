import { ChangeDetectionStrategy, Component, computed, signal, viewChild } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MatDialog, MatDialogActions, MatDialogClose, MatDialogContent, MatDialogRef, MatDialogTitle } from '@angular/material/dialog';
import { MatProgressSpinner } from '@angular/material/progress-spinner';
import { apiPaths } from '../../../core/api/api-paths';
import { CommandSubmission } from '../../../core/command/command-submission';
import { formatCalendarDate } from '../../../core/format/date.pipes';
import { ClaimAction, ClaimSummary, FollowUpDateRequest } from '../../../core/models/api.models';
import { DialogErrorSummaryComponent, DialogFieldError } from '../../../shared/error-summary/dialog-error-summary.component';
import { RefusalAlertComponent } from '../../../shared/refusal-alert/refusal-alert.component';
import { StaleChangePanelComponent } from '../../../shared/stale-change-panel/stale-change-panel.component';
import { UnknownOutcomeComponent } from '../../../shared/unknown-outcome/unknown-outcome.component';
import {
  ClaimDialogData, ClaimDialogResult, DIALOG_MAX_WIDTH, DIALOG_WIDTH, SingleStepClaimDialog, initialFollowUpDate,
} from './claim-command-dialog';
import { FollowUpDateFieldComponent } from './follow-up-date-field.component';

const FOLLOW_UP_TITLE_ID = 'py-follow-up-date-title';

/** D-18 data (R5-2): see `ClaimDialogData`. */
export type FollowUpDateDialogData = ClaimDialogData;

/**
 * D-18 Set follow-up date (design: Angular "Components" `FollowUpDateDialogComponent`; ui-spec D-18,
 * §9.7 "Dates"; US-26; FR-38, AC-26.1, AC-62.3, EC-30; E31).
 *
 * - One required date (`FollowUpDateFieldComponent`): `mat-datepicker`, shown as "15 Dec 2026",
 *   minimum the business today from the server; no reason field (AC-26.1). It starts with the claim's
 *   current follow-up date when that is today or later, as D-02 (OQ-UI-20).
 * - Sends E31 `FollowUpDateRequest`; success snackbar "Follow-up date set to {date}."
 *   (`announce.followUpDateSet`). Everything else as `ClaimCommandDialog`.
 */
@Component({
  selector: 'app-follow-up-date-dialog',
  standalone: true,
  imports: [
    DialogErrorSummaryComponent, FollowUpDateFieldComponent, MatButton, MatDialogActions, MatDialogClose,
    MatDialogContent, MatDialogTitle, MatProgressSpinner, RefusalAlertComponent, StaleChangePanelComponent,
    UnknownOutcomeComponent,
  ],
  providers: [CommandSubmission],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h2 mat-dialog-title [id]="titleId">{{ m.t('claim.dialogs.followUpDate.title', { claimNumber: claimNumber() }) }}</h2>
    <mat-dialog-content [attr.aria-busy]="submission.isBusy()">
      <app-dialog-error-summary [errors]="summaryErrors()" [attempt]="summaryAttempt()" />
      @if (staleRefusal(); as refusal) {
        <app-stale-change-panel [refusal]="refusal" [noLongerAvailable]="noLongerAvailable()" [focusOnShow]="true" (reload)="reloadClaim()" />
      } @else if (otherRefusal(); as refusal) {
        <app-refusal-alert [refusal]="refusal" [focusOnShow]="true" (takeOver)="onTakeOver()" (allowedActionsChange)="onAllowedActions($event)" />
      }
      <app-unknown-outcome [submission]="submission" (checked)="finish($event)" />
      @if (businessToday(); as today) {
        <app-follow-up-date-field
          fieldId="py-follow-up-date-date"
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
          {{ m.t('claim.dialogs.followUpDate.confirm') }}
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
export class FollowUpDateDialogComponent extends SingleStepClaimDialog {
  protected readonly titleId = FOLLOW_UP_TITLE_ID;

  protected readonly followUpDate = signal<string | null>(initialFollowUpDate(this.store.summary()));
  protected readonly businessToday = computed(() => this.store.summary()?.businessToday ?? null);

  private readonly dateField = viewChild(FollowUpDateFieldComponent);

  /** Opens D-18 (R5-2): the only way the header opens it. D-18 has no lead text, so no `ariaDescribedBy`. */
  static open(dialog: MatDialog, data: FollowUpDateDialogData): MatDialogRef<FollowUpDateDialogComponent, ClaimDialogResult> {
    return dialog.open<FollowUpDateDialogComponent, FollowUpDateDialogData, ClaimDialogResult>(FollowUpDateDialogComponent, {
      data, injector: data.injector, width: DIALOG_WIDTH, maxWidth: DIALOG_MAX_WIDTH,
      autoFocus: 'first-tabbable', restoreFocus: true, ariaLabelledBy: FOLLOW_UP_TITLE_ID,
    });
  }

  protected action(): ClaimAction {
    return 'SetFollowUpDate';
  }

  protected fieldErrors(): readonly DialogFieldError[] {
    const date = this.dateField();
    const error = date?.error() ?? null;
    return date && error !== null ? [{ id: date.fieldId(), text: error, focus: () => date.focus() }] : [];
  }

  protected fieldsValid(): boolean {
    return this.dateField()?.valid() === true;
  }

  protected request(claimNumber: string): { url: string; body: FollowUpDateRequest } {
    return { url: apiPaths.followUpDate(claimNumber), body: { followUpDate: this.followUpDate() } };
  }

  protected successMessage(summary: ClaimSummary): string {
    const date = summary.followUpDate ?? this.followUpDate();
    return this.m.t('announce.followUpDateSet', { date: date === null ? '' : formatCalendarDate(date) });
  }
}
