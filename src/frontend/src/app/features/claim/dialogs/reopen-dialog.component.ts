import { ChangeDetectionStrategy, Component, computed, inject, signal, viewChild } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MatDialog, MatDialogActions, MatDialogContent, MatDialogRef, MatDialogTitle } from '@angular/material/dialog';
import { MatProgressSpinner } from '@angular/material/progress-spinner';
import { Router } from '@angular/router';
import { apiPaths } from '../../../core/api/api-paths';
import { CommandSubmission } from '../../../core/command/command-submission';
import { formatCalendarDate } from '../../../core/format/date.pipes';
import { ClaimAction, ClaimSummary, ReasonRequest } from '../../../core/models/api.models';
import { DialogErrorSummaryComponent, DialogFieldError } from '../../../shared/error-summary/dialog-error-summary.component';
import { ReasonFieldComponent } from '../../../shared/reason-field/reason-field.component';
import { RefusalAlertComponent } from '../../../shared/refusal-alert/refusal-alert.component';
import { StaleChangePanelComponent } from '../../../shared/stale-change-panel/stale-change-panel.component';
import { UnknownOutcomeComponent } from '../../../shared/unknown-outcome/unknown-outcome.component';
import { ClaimDialogData, ClaimDialogResult, DIALOG_MAX_WIDTH, DIALOG_WIDTH, SingleStepClaimDialog } from './claim-command-dialog';

/** D-07 data (R5-2): see `ClaimDialogData`. */
export type ReopenDialogData = ClaimDialogData;

const REOPEN_TITLE_ID = 'py-reopen-title';
const REOPEN_DESCRIPTION_ID = 'py-reopen-description';

/**
 * D-07 Reopen (design: Angular "Components" `ReopenDialogComponent`; ui-spec D-07, wireframe `d-07`;
 * US-24; FR-35, INV-18, AC-24.x; E29). Opened from Reopen… in the closed banner.
 *
 * - Lead "Closed as {outcome} on {date} · last assignee {name}.", the required Reason (E03 rule) and
 *   what reopening does, with the paid amounts, the outstanding and the remaining excess as the claim
 *   view carries them (no arithmetic).
 * - Sends E29 `ReasonRequest`; after a success the Financials section opens (ui-spec D-07, AC-24.2).
 *   Everything else as `ClaimCommandDialog`.
 */
@Component({
  selector: 'app-reopen-dialog',
  standalone: true,
  imports: [
    DialogErrorSummaryComponent, MatButton, MatDialogActions, MatDialogContent, MatDialogTitle, MatProgressSpinner,
    ReasonFieldComponent, RefusalAlertComponent, StaleChangePanelComponent, UnknownOutcomeComponent,
  ],
  providers: [CommandSubmission],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h2 mat-dialog-title [id]="titleId">{{ m.t('claim.dialogs.reopen.title', { claimNumber: claimNumber() }) }}</h2>
    <mat-dialog-content [attr.aria-busy]="submission.isBusy()">
      <app-dialog-error-summary [errors]="summaryErrors()" [attempt]="summaryAttempt()" />
      @if (staleRefusal(); as refusal) {
        <app-stale-change-panel [refusal]="refusal" [noLongerAvailable]="noLongerAvailable()" [focusOnShow]="true" (reload)="reloadClaim()" />
      } @else if (otherRefusal(); as refusal) {
        <app-refusal-alert [refusal]="refusal" [focusOnShow]="true" (takeOver)="onTakeOver()" (allowedActionsChange)="onAllowedActions($event)" />
      }
      <app-unknown-outcome [submission]="submission" (checked)="finish($event)" />
      @if (lead(); as lead) {
        <p class="py-reopen__lead" [id]="descriptionId">{{ lead }}</p>
      }
      <app-reason-field
        label="claim.dialogs.reopen.reason"
        fieldId="py-reopen-reason"
        [submitted]="submitted()"
        [(value)]="reason"
      />
      @if (after(); as after) {
        <p class="py-reopen__after-title">{{ m.t('claim.dialogs.reopen.afterTitle') }}</p>
        <ul class="py-reopen__after">
          @for (line of after; track $index) {
            <li>{{ line }}</li>
          }
        </ul>
      }
      <p class="py-reopen__required">{{ m.t('common.requiredNote') }}</p>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button type="button" class="py-reopen__cancel" [disabled]="submission.isBusy()" (click)="dialogRef.close()">
        {{ m.t('common.cancel') }}
      </button>
      <button
        mat-flat-button
        type="button"
        class="py-reopen__confirm"
        [disabled]="!canSubmit()"
        [attr.aria-busy]="submission.isBusy()"
        (click)="confirm()"
      >
        @if (submission.isBusy()) {
          <mat-progress-spinner mode="indeterminate" diameter="18" aria-hidden="true" />
          {{ m.t('common.saving') }}
        } @else {
          {{ m.t('claim.dialogs.reopen.confirm') }}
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

    .py-reopen__lead,
    .py-reopen__after-title {
      margin: 0 0 12px;
    }

    .py-reopen__after {
      margin: 0 0 12px;
      padding-inline-start: 20px;
    }

    .py-reopen__required {
      margin: 0;
      font: var(--mat-sys-body-small);
      color: var(--mat-sys-on-surface-variant);
    }

    .py-reopen__confirm mat-progress-spinner {
      display: inline-block;
      margin-inline-end: 8px;
      vertical-align: middle;
    }
  `,
})
export class ReopenDialogComponent extends SingleStepClaimDialog {
  private readonly router = inject(Router);

  protected readonly titleId = REOPEN_TITLE_ID;
  protected readonly descriptionId = REOPEN_DESCRIPTION_ID;
  protected readonly reason = signal('');

  private readonly reasonField = viewChild.required(ReasonFieldComponent);

  /** Opens D-07 (R5-2): the only way the header opens it. */
  static open(dialog: MatDialog, data: ReopenDialogData): MatDialogRef<ReopenDialogComponent, ClaimDialogResult> {
    return dialog.open<ReopenDialogComponent, ReopenDialogData, ClaimDialogResult>(ReopenDialogComponent, {
      data, injector: data.injector, width: DIALOG_WIDTH, maxWidth: DIALOG_MAX_WIDTH, autoFocus: 'first-tabbable',
      restoreFocus: true, ariaLabelledBy: REOPEN_TITLE_ID, ariaDescribedBy: REOPEN_DESCRIPTION_ID,
    });
  }

  /** "Closed as {outcome} on {date} · last assignee {name}." from the closure (H55 `closedAt`). */
  protected readonly lead = computed(() => {
    const summary = this.store.summary();
    const closure = summary?.closure;
    if (!summary || !closure) return null;
    const outcome = this.m.enumLabel('closureOutcome', closure.outcome);
    const date = formatCalendarDate(closure.closedAt.slice(0, 10));
    return summary.assignee
      ? this.m.t('claim.dialogs.reopen.closedAs', { outcome, date, name: summary.assignee.displayName })
      : this.m.t('claim.dialogs.reopen.closedAsUnassigned', { outcome, date });
  });

  /** The "After reopening:" list, with the figures as the claim view carries them; `null` before E03. */
  protected readonly after = computed(() => {
    const summary = this.store.summary();
    if (!summary) return null;
    const indemnity = this.money(summary.financials.indemnity.paid);
    const expense = this.money(summary.financials.expense.paid);
    const outstanding = this.money(summary.financials.total.outstanding);
    const remainingExcess = this.money(summary.policy.remainingExcess);
    if (indemnity === null || expense === null || outstanding === null || remainingExcess === null) return null;
    return [
      this.m.t('claim.dialogs.reopen.afterAssignee'),
      this.m.t('claim.dialogs.reopen.afterReserves', { indemnity, expense, outstanding }),
      this.m.t('claim.dialogs.reopen.afterExcess', { remainingExcess }),
      this.m.t('claim.dialogs.reopen.afterHistory'),
    ];
  });

  protected action(): ClaimAction {
    return 'Reopen';
  }

  protected fieldErrors(): readonly DialogFieldError[] {
    const field = this.reasonField();
    const error = field.error();
    return error === null ? [] : [{ id: field.fieldId(), text: error, focus: () => field.focus() }];
  }

  protected fieldsValid(): boolean {
    return this.reasonField().valid();
  }

  protected successMessage(summary: ClaimSummary): string {
    return this.m.t('claim.dialogs.reopen.success', { claimNumber: summary.claimNumber });
  }

  /** After a reopen the Financials section opens, where the new reserve is set (ui-spec D-07, AC-24.2). */
  protected override afterSuccess(summary: ClaimSummary): void {
    void this.router.navigate(['/claims', summary.claimNumber, 'financials']);
  }

  /** E29 `ReasonRequest` (the primary button sends it again after a refusal). */
  protected request(claimNumber: string): { url: string; body: ReasonRequest } {
    return { url: apiPaths.reopen(claimNumber), body: { reason: this.reason() } };
  }
}
