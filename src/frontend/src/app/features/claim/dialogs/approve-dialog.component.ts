import { ChangeDetectionStrategy, Component, computed, signal, viewChild } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MatDialog, MatDialogActions, MatDialogClose, MatDialogContent, MatDialogRef, MatDialogTitle } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinner } from '@angular/material/progress-spinner';
import { apiPaths } from '../../../core/api/api-paths';
import { CommandSubmission } from '../../../core/command/command-submission';
import { formatCalendarDate } from '../../../core/format/date.pipes';
import { ApproveRequest, ClaimAction, ClaimSummary } from '../../../core/models/api.models';
import { DialogErrorSummaryComponent, DialogFieldError } from '../../../shared/error-summary/dialog-error-summary.component';
import { ReasonFieldComponent } from '../../../shared/reason-field/reason-field.component';
import { RefusalAlertAction, RefusalAlertComponent } from '../../../shared/refusal-alert/refusal-alert.component';
import { StaleChangePanelComponent } from '../../../shared/stale-change-panel/stale-change-panel.component';
import { UnknownOutcomeComponent } from '../../../shared/unknown-outcome/unknown-outcome.component';
import { ClaimDialogData, ClaimDialogResult, DIALOG_MAX_WIDTH, DIALOG_WIDTH, SingleStepClaimDialog } from './claim-command-dialog';

const APPROVE_TITLE_ID = 'py-approve-title';
const APPROVE_LEAD_ID = 'py-approve-lead';

/** D-04 data (R5-2): see `ClaimDialogData`. */
export type ApproveDialogData = ClaimDialogData;

/**
 * D-04 Approve (design: Angular "Components" `ApproveDialogComponent`; A-T9.11b; ui-spec D-04, F-02;
 * US-18, US-31; FR-27; E26).
 *
 * - Only while the claim carries a coverage alert (`summary.coverageAlert`, the server's decision):
 *   the alert box with the S-08a sentence (`claim.summary.coverageAlert.text`, plus `.cancelled` when
 *   the policy has a cancellation date; dates from `ClaimStore`), "You can still approve. A coverage
 *   override reason is required." and the required Coverage override reason. Without an alert the
 *   dialog has no field and focus starts on the primary button.
 * - The letter sentence names the policy excess (`policy.excess`, `formatMoney`).
 * - Sends E26 `ApproveRequest` (`coverageOverrideReason` only with an alert, else `null`); refusals such
 *   as `COVERAGE_OVERRIDE_REQUIRED` and `INDEMNITY_OUTSTANDING_REQUIRED` show verbatim at the top.
 * - On `INDEMNITY_OUTSTANDING_REQUIRED` only, the alert offers "Set reserve" (EC-06; code audit T9.14 F1):
 *   the dialog closes with `{ next: 'SetReserve', costType: 'Indemnity' }` and the opener passes it to
 *   `openNextStep`, which opens D-09 on Indemnity. Everything else as `ClaimCommandDialog`.
 */
@Component({
  selector: 'app-approve-dialog',
  standalone: true,
  imports: [
    DialogErrorSummaryComponent, MatButton, MatDialogActions, MatDialogClose, MatDialogContent, MatDialogTitle,
    MatIconModule, MatProgressSpinner, ReasonFieldComponent, RefusalAlertComponent, StaleChangePanelComponent,
    UnknownOutcomeComponent,
  ],
  providers: [CommandSubmission],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h2 mat-dialog-title [id]="titleId">{{ m.t('claim.dialogs.approve.title', { claimNumber: claimNumber() }) }}</h2>
    <mat-dialog-content [attr.aria-busy]="submission.isBusy()">
      <app-dialog-error-summary [errors]="summaryErrors()" [attempt]="summaryAttempt()" />
      @if (staleRefusal(); as refusal) {
        <app-stale-change-panel [refusal]="refusal" [noLongerAvailable]="noLongerAvailable()" [focusOnShow]="true" (reload)="reloadClaim()" />
      } @else if (otherRefusal(); as refusal) {
        <app-refusal-alert
          [refusal]="refusal"
          [focusOnShow]="true"
          [action]="refusal.code === 'INDEMNITY_OUTSTANDING_REQUIRED' ? setReserve : null"
          (takeOver)="onTakeOver()"
          (allowedActionsChange)="onAllowedActions($event)"
        />
      }
      <app-unknown-outcome [submission]="submission" (checked)="finish($event)" />
      @if (coverageAlert(); as alert) {
        <div class="py-approve__alert">
          <p class="py-approve__alert-title">
            <mat-icon aria-hidden="true">warning</mat-icon>
            {{ m.t('claim.summary.coverageAlert.title') }}
          </p>
          <p class="py-approve__alert-text">{{ alert.text }}</p>
          @if (alert.cancelled; as cancelled) {
            <p class="py-approve__alert-cancelled">{{ cancelled }}</p>
          }
          <p class="py-approve__alert-hint">{{ m.t('claim.dialogs.approve.overrideHint') }}</p>
        </div>
        <app-reason-field
          label="claim.dialogs.approve.overrideReason"
          fieldId="py-approve-override-reason"
          [submitted]="submitted()"
          [(value)]="overrideReason"
        />
      }
      <p class="py-approve__letter" [id]="leadId">{{ letterSentence() }}</p>
      @if (coverageAlert()) {
        <p class="py-status-dialog__required">{{ m.t('common.requiredNote') }}</p>
      }
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button type="button" class="py-status-dialog__cancel" mat-dialog-close [disabled]="submission.isBusy()">
        {{ m.t('common.cancel') }}
      </button>
      <button
        mat-flat-button
        type="button"
        class="py-status-dialog__confirm"
        [attr.cdkFocusInitial]="coverageAlert() ? null : ''"
        [disabled]="!canSubmit()"
        [attr.aria-busy]="submission.isBusy()"
        (click)="confirm()"
      >
        @if (submission.isBusy()) {
          <mat-progress-spinner mode="indeterminate" diameter="18" aria-hidden="true" />
          {{ m.t('common.saving') }}
        } @else {
          {{ m.t('claim.dialogs.approve.confirm') }}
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

    .py-approve__alert {
      margin: 0 0 16px;
      padding: 12px;
      border-radius: 4px;
      background: var(--py-warning-container);
      color: var(--py-warning-on-container);
      border: 1.5px solid var(--py-warning);
      border-inline-start: 5px solid var(--py-warning);

      p {
        margin: 0 0 4px;
      }

      p:last-child {
        margin-bottom: 0;
      }
    }

    .py-approve__alert-title {
      display: flex;
      align-items: center;
      gap: 8px;
      font-weight: 500;
    }

    .py-approve__letter {
      margin: 0 0 8px;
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
export class ApproveDialogComponent extends SingleStepClaimDialog {
  protected readonly titleId = APPROVE_TITLE_ID;
  protected readonly leadId = APPROVE_LEAD_ID;

  protected readonly overrideReason = signal('');

  private readonly reasonField = viewChild(ReasonFieldComponent);

  /** "Set reserve" on an `INDEMNITY_OUTSTANDING_REQUIRED` refusal: D-09 on Indemnity next (F-02). */
  protected readonly setReserve: RefusalAlertAction = {
    label: 'claim.dialogs.approve.setReserve',
    run: () => this.closeWithNextStep({ next: 'SetReserve', costType: 'Indemnity' }),
  };

  /**
   * The coverage alert box texts, or `null` without an alert. The sentence is the S-08a one
   * (A-T9.11b): the dates are shown, no boundary is chosen in the SPA.
   */
  protected readonly coverageAlert = computed(() => {
    const summary = this.store.summary();
    if (!summary?.coverageAlert) return null;
    const policy = summary.policy;
    return {
      text: this.m.t('claim.summary.coverageAlert.text', {
        dateOfLoss: formatCalendarDate(summary.loss.dateOfLoss),
        inceptionDate: formatCalendarDate(policy.inceptionDate),
        expiryDate: formatCalendarDate(policy.expiryDate),
      }),
      cancelled: policy.cancellationDate
        ? this.m.t('claim.summary.coverageAlert.cancelled', { cancellationDate: formatCalendarDate(policy.cancellationDate) })
        : null,
    };
  });

  /** "Approving records an Approved letter to the claimant stating the policy excess (GBP 500.00)." */
  protected readonly letterSentence = computed(() => {
    const excess = this.store.summary()?.policy.excess;
    const amount = excess ? this.money(excess) : null;
    return amount === null ? '' : this.m.t('claim.dialogs.approve.letter', { excess: amount });
  });

  /** Opens D-04 (R5-2): the only way the header opens it. */
  static open(dialog: MatDialog, data: ApproveDialogData): MatDialogRef<ApproveDialogComponent, ClaimDialogResult> {
    return dialog.open<ApproveDialogComponent, ApproveDialogData, ClaimDialogResult>(ApproveDialogComponent, {
      data, injector: data.injector, width: DIALOG_WIDTH, maxWidth: DIALOG_MAX_WIDTH,
      autoFocus: 'first-tabbable', restoreFocus: true, ariaLabelledBy: APPROVE_TITLE_ID, ariaDescribedBy: APPROVE_LEAD_ID,
    });
  }

  protected action(): ClaimAction {
    return 'Approve';
  }

  protected fieldErrors(): readonly DialogFieldError[] {
    const reason = this.reasonField();
    const error = reason?.error() ?? null;
    return reason && error !== null ? [{ id: reason.fieldId(), text: error, focus: () => reason.focus() }] : [];
  }

  protected fieldsValid(): boolean {
    if (this.coverageAlert() === null) return true;
    return this.reasonField()?.valid() === true;
  }

  protected request(claimNumber: string): { url: string; body: ApproveRequest } {
    return {
      url: apiPaths.approve(claimNumber),
      body: { coverageOverrideReason: this.coverageAlert() === null ? null : this.overrideReason() },
    };
  }

  protected successMessage(summary: ClaimSummary): string {
    return this.m.t('announce.approved', { claimNumber: summary.claimNumber });
  }
}
