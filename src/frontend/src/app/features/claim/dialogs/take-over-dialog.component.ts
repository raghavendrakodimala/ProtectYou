import { ChangeDetectionStrategy, Component, computed, signal, viewChild } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MatDialog, MatDialogActions, MatDialogContent, MatDialogRef, MatDialogTitle } from '@angular/material/dialog';
import { MatProgressSpinner } from '@angular/material/progress-spinner';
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

/** D-08 data (R5-2): see `ClaimDialogData`. */
export type TakeOverDialogData = ClaimDialogData;

const TAKE_OVER_TITLE_ID = 'py-take-over-title';
const TAKE_OVER_DESCRIPTION_ID = 'py-take-over-description';

/**
 * D-08 Take over (design: Angular "Components" `TakeOverDialogComponent`; ui-spec D-08, wireframe
 * `d-08`; US-29; FR-42, FR-43, INV-19, AC-29.x; E30). Opened from Take over… in the non-assignee line.
 *
 * - "Currently assigned to {name}.", the required Reason (E03 rule), what stays the same (the
 *   follow-up date, the reserves and the payments waiting to be sent, each with its net amount from
 *   the claim view) and the former-assignee line.
 * - Sends E30 `ReasonRequest`; `TAKE_OVER_NOT_ALLOWED` and the stale change show at the top.
 *   Everything else as `ClaimCommandDialog`.
 */
@Component({
  selector: 'app-take-over-dialog',
  standalone: true,
  imports: [
    DialogErrorSummaryComponent, MatButton, MatDialogActions, MatDialogContent, MatDialogTitle, MatProgressSpinner,
    ReasonFieldComponent, RefusalAlertComponent, StaleChangePanelComponent, UnknownOutcomeComponent,
  ],
  providers: [CommandSubmission],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h2 mat-dialog-title [id]="titleId">{{ m.t('claim.dialogs.takeOver.title', { claimNumber: claimNumber() }) }}</h2>
    <mat-dialog-content [attr.aria-busy]="submission.isBusy()">
      <app-dialog-error-summary [errors]="summaryErrors()" [attempt]="summaryAttempt()" />
      @if (staleRefusal(); as refusal) {
        <app-stale-change-panel [refusal]="refusal" [noLongerAvailable]="noLongerAvailable()" [focusOnShow]="true" (reload)="reloadClaim()" />
      } @else if (otherRefusal(); as refusal) {
        <app-refusal-alert [refusal]="refusal" [focusOnShow]="true" (allowedActionsChange)="onAllowedActions($event)" />
      }
      <app-unknown-outcome [submission]="submission" (checked)="finish($event)" />
      @if (assigneeName(); as name) {
        <p class="py-take-over__lead" [id]="descriptionId">{{ m.t('claim.dialogs.takeOver.currentlyAssigned', { name }) }}</p>
      }
      <app-reason-field
        label="claim.dialogs.takeOver.reason"
        fieldId="py-take-over-reason"
        [submitted]="submitted()"
        [(value)]="reason"
      />
      @if (staysSame(); as stays) {
        <p class="py-take-over__stays">{{ stays }}</p>
      }
      @if (assigneeName(); as name) {
        <p class="py-take-over__former">{{ m.t('claim.dialogs.takeOver.formerAssignee', { name }) }}</p>
      }
      <p class="py-take-over__required">{{ m.t('common.requiredNote') }}</p>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button type="button" class="py-take-over__cancel" [disabled]="submission.isBusy()" (click)="dialogRef.close()">
        {{ m.t('common.cancel') }}
      </button>
      <button
        mat-flat-button
        type="button"
        class="py-take-over__confirm"
        [disabled]="!canSubmit()"
        [attr.aria-busy]="submission.isBusy()"
        (click)="confirm()"
      >
        @if (submission.isBusy()) {
          <mat-progress-spinner mode="indeterminate" diameter="18" aria-hidden="true" />
          {{ m.t('common.saving') }}
        } @else {
          {{ m.t('claim.dialogs.takeOver.confirm') }}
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

    .py-take-over__lead,
    .py-take-over__stays,
    .py-take-over__former {
      margin: 0 0 12px;
    }

    .py-take-over__required {
      margin: 0;
      font: var(--mat-sys-body-small);
      color: var(--mat-sys-on-surface-variant);
    }

    .py-take-over__confirm mat-progress-spinner {
      display: inline-block;
      margin-inline-end: 8px;
      vertical-align: middle;
    }
  `,
})
export class TakeOverDialogComponent extends SingleStepClaimDialog {
  protected readonly titleId = TAKE_OVER_TITLE_ID;
  protected readonly descriptionId = TAKE_OVER_DESCRIPTION_ID;
  protected readonly reason = signal('');

  private readonly reasonField = viewChild.required(ReasonFieldComponent);

  /** Opens D-08 (R5-2): the only way the header opens it. */
  static open(dialog: MatDialog, data: TakeOverDialogData): MatDialogRef<TakeOverDialogComponent, ClaimDialogResult> {
    return dialog.open<TakeOverDialogComponent, TakeOverDialogData, ClaimDialogResult>(TakeOverDialogComponent, {
      data, injector: data.injector, width: DIALOG_WIDTH, maxWidth: DIALOG_MAX_WIDTH, autoFocus: 'first-tabbable',
      restoreFocus: true, ariaLabelledBy: TAKE_OVER_TITLE_ID, ariaDescribedBy: TAKE_OVER_DESCRIPTION_ID,
    });
  }

  protected readonly assigneeName = computed(() => this.store.summary()?.assignee?.displayName ?? null);

  /**
   * "What stays the same: follow-up date {date} · reserves · {n} payments waiting (#4 Indemnity net …)."
   * plus "After taking over, you can send or cancel them." when payments are waiting; `null` before E03.
   */
  protected readonly staysSame = computed(() => {
    const summary = this.store.summary();
    if (!summary) return null;
    const parts: string[] = [];
    if (summary.followUpDate) {
      parts.push(this.m.t('claim.dialogs.takeOver.staysFollowUp', { date: formatCalendarDate(summary.followUpDate) }));
    }
    parts.push(this.m.t('claim.dialogs.takeOver.staysReserves'));
    const waiting = this.store.waitingPayments();
    const payments: string[] = [];
    for (const p of waiting) {
      const net = this.money(p.net);
      if (net === null) return null;
      payments.push(this.m.t('claim.dialogs.takeOver.waitingPayment', {
        paymentNumber: p.paymentNumber, costType: this.m.enumLabel('costType', p.costType), net,
      }));
    }
    if (waiting.length) {
      parts.push(this.m.plural('claim.dialogs.takeOver.staysWaiting', waiting.length, {
        payments: payments.join(this.m.t('claim.dialogs.takeOver.listSeparator')),
      }));
    }
    // The separators are display text (H52; ui-spec D-08 "Separators").
    const stays = this.m.t('claim.dialogs.takeOver.staysSame', {
      items: parts.join(this.m.t('claim.dialogs.takeOver.partSeparator')),
    });
    return waiting.length
      ? [stays, this.m.plural('claim.dialogs.takeOver.canSendOrCancel', waiting.length)].join(' ')
      : stays;
  });

  protected action(): ClaimAction {
    return 'TakeOver';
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
    return this.m.t('claim.dialogs.takeOver.success', { claimNumber: summary.claimNumber });
  }

  /** E30 `ReasonRequest` (the primary button sends it again after a refusal). */
  protected request(claimNumber: string): { url: string; body: ReasonRequest } {
    return { url: apiPaths.takeOver(claimNumber), body: { reason: this.reason() } };
  }
}
