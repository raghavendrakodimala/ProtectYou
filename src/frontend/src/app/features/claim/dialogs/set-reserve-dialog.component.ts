import { HttpContext, httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal, viewChild } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { MatButton } from '@angular/material/button';
import {
  MAT_DIALOG_DATA, MatDialog, MatDialogActions, MatDialogClose, MatDialogContent, MatDialogRef, MatDialogTitle,
} from '@angular/material/dialog';
import { MatProgressSpinner } from '@angular/material/progress-spinner';
import { MatRadioButton, MatRadioGroup } from '@angular/material/radio';
import { debounceTime, distinctUntilChanged } from 'rxjs';
import { apiPaths } from '../../../core/api/api-paths';
import { CommandSubmission, ERRORS_SHOWN_IN_PLACE, ReadFailure, classifyReadFailure } from '../../../core/command/command-submission';
import {
  ClaimAction, ClaimSummary, CostType, ReservePreview, ReservePreviewRequest, SetReserveRequest,
} from '../../../core/models/api.models';
import { AmountFieldComponent } from '../../../shared/amount-field/amount-field.component';
import { DialogErrorSummaryComponent, DialogFieldError } from '../../../shared/error-summary/dialog-error-summary.component';
import { ReasonFieldComponent } from '../../../shared/reason-field/reason-field.component';
import { RefusalAlertComponent } from '../../../shared/refusal-alert/refusal-alert.component';
import { StaleChangePanelComponent } from '../../../shared/stale-change-panel/stale-change-panel.component';
import { UnknownOutcomeComponent } from '../../../shared/unknown-outcome/unknown-outcome.component';
import { ClaimDialogData, ClaimDialogResult, DIALOG_MAX_WIDTH, DIALOG_WIDTH, SingleStepClaimDialog } from './claim-command-dialog';

const SET_RESERVE_TITLE_ID = 'py-set-reserve-title';
const SET_RESERVE_LEAD_ID = 'py-set-reserve-lead';
const COST_TYPES: readonly CostType[] = ['Indemnity', 'Expense'];

/** LD-06: a preview is asked for 300 ms after the last change of the input. */
export const PREVIEW_DEBOUNCE_MS = 300;

/** True when two preview inputs are the same value (design: Signal state tree "Preview state", `sameJson`). */
export function sameJson(a: unknown, b: unknown): boolean {
  return JSON.stringify(a) === JSON.stringify(b);
}

/** D-09 data (R5-2; see `ClaimDialogData`): the cost type preselected (Indemnity from D-04, F-02). */
export interface SetReserveDialogData extends ClaimDialogData {
  readonly costType: CostType;
}

/** What the change line shows (ui-spec D-09 "Preview"). */
type PreviewLine =
  | { readonly state: 'none' }
  | { readonly state: 'pending' }
  | { readonly state: 'failed'; readonly failure: ReadFailure }
  | { readonly state: 'ready'; readonly preview: ReservePreview };

/**
 * D-09 Set reserve (design: Angular "Components" `SetReserveDialogComponent`, "Signal state tree" Preview
 * state; LD-06, LD-19, BF-05; SQ-03; ui-spec D-09, F-02, F-03; US-32, US-61; FR-49…FR-52; E21, E32).
 *
 * - Cost type (preselected from the data), the current total and the lowest allowed total (floor) of that
 *   cost type from the claim summary, the new total (`AmountFieldComponent`) and the required reason.
 * - "Change to be recorded" comes only from the server preview E21 (no client arithmetic, BF-05): the
 *   input is debounced 300 ms (`debouncedInput`) and feeds an `httpResource`, so a new input aborts the
 *   preview in flight (SA-06). A preview refusal (for example `RESERVE_BELOW_FLOOR`) shows the server's
 *   `detail` in the change line. The same total shows "No change; nothing will be recorded." and the
 *   primary button becomes "Close", which closes without a command (AC-32.3, EC-15).
 * - "Save reserve" sends E32 `SetReserveRequest` (one step, so `submit()` makes the key). A
 *   `RESERVE_BELOW_FLOOR` refusal shows at the top and under the field (EC-14); `NOT_ASSIGNEE` offers
 *   "Take over…" (closes with `{ next: 'TakeOver' }`). Everything else as `ClaimCommandDialog`.
 */
@Component({
  selector: 'app-set-reserve-dialog',
  standalone: true,
  imports: [
    AmountFieldComponent, DialogErrorSummaryComponent, MatButton, MatDialogActions, MatDialogClose, MatDialogContent,
    MatDialogTitle, MatProgressSpinner, MatRadioButton, MatRadioGroup, ReasonFieldComponent, RefusalAlertComponent,
    StaleChangePanelComponent, UnknownOutcomeComponent,
  ],
  providers: [CommandSubmission],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h2 mat-dialog-title [id]="titleId">{{ m.t('claim.dialogs.setReserve.title', { claimNumber: claimNumber() }) }}</h2>
    <mat-dialog-content [attr.aria-busy]="submission.isBusy()">
      <app-dialog-error-summary [errors]="summaryErrors()" [attempt]="summaryAttempt()" />
      @if (staleRefusal(); as refusal) {
        <app-stale-change-panel [refusal]="refusal" [noLongerAvailable]="noLongerAvailable()" [focusOnShow]="true" (reload)="reloadClaim()" />
      } @else if (otherRefusal(); as refusal) {
        <app-refusal-alert [refusal]="refusal" [focusOnShow]="true" (takeOver)="onTakeOver()" (allowedActionsChange)="onAllowedActions($event)" />
      }
      <app-unknown-outcome [submission]="submission" (checked)="finish($event)" />
      <fieldset class="py-set-reserve__cost-types">
        <legend id="py-set-reserve-cost-type">{{ m.t('claim.dialogs.setReserve.costType') }}</legend>
        <mat-radio-group aria-labelledby="py-set-reserve-cost-type" [value]="costType()" (change)="costType.set($event.value)">
          @for (c of costTypes; track c) {
            <mat-radio-button [value]="c" [class]="'py-set-reserve__cost-type-' + c">{{ m.enumLabel('costType', c) }}</mat-radio-button>
          }
        </mat-radio-group>
      </fieldset>
      @if (figures(); as f) {
        <p class="py-set-reserve__figures" [id]="leadId">
          <span class="py-set-reserve__current">{{ f.current }}</span>
          <span class="py-set-reserve__floor">{{ f.floor }}</span>
        </p>
      }
      @if (currency(); as currency) {
        <app-amount-field
          label="claim.dialogs.setReserve.newTotal"
          fieldId="py-set-reserve-new-total"
          [currency]="currency"
          [submitted]="submitted()"
          [(value)]="newTotal"
        />
      }
      @if (floorRefusal(); as detail) {
        <p class="py-set-reserve__field-refusal">{{ detail }}</p>
      }
      <div class="py-set-reserve__preview" aria-live="polite" [attr.aria-busy]="previewLine().state === 'pending' ? 'true' : null">
        @switch (previewLine().state) {
          @case ('ready') {
            <p class="py-set-reserve__change">{{ changeText() }}</p>
          }
          @case ('failed') {
            <p class="py-set-reserve__preview-failed">{{ previewFailureText() }}</p>
            @if (previewCanCheckAgain()) {
              <button mat-stroked-button type="button" class="py-set-reserve__check-again" (click)="preview.reload()">
                {{ m.t('common.checkAgain') }}
              </button>
            }
          }
        }
      </div>
      <app-reason-field
        label="claim.dialogs.setReserve.reason"
        fieldId="py-set-reserve-reason"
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
        [disabled]="!noChange() && !canSubmit()"
        [attr.aria-busy]="submission.isBusy()"
        (click)="primary()"
      >
        @if (submission.isBusy()) {
          <mat-progress-spinner mode="indeterminate" diameter="18" aria-hidden="true" />
          {{ m.t('common.saving') }}
        } @else if (noChange()) {
          {{ m.t('common.close') }}
        } @else {
          {{ m.t('claim.dialogs.setReserve.confirm') }}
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

    .py-set-reserve__cost-types {
      margin: 0 0 12px;
      padding: 0;
      border: 0;

      legend {
        padding: 0;
        font: var(--mat-sys-label-large);
      }
    }

    .py-set-reserve__figures {
      display: flex;
      flex-wrap: wrap;
      gap: 4px 24px;
      margin: 0 0 12px;
      font-variant-numeric: var(--py-numeric, tabular-nums);
    }

    .py-set-reserve__field-refusal {
      margin: -8px 0 12px;
      color: var(--mat-sys-error);
    }

    .py-set-reserve__preview {
      min-height: 24px;
      margin: 0 0 12px;

      p {
        margin: 0 0 4px;
      }
    }

    .py-set-reserve__change {
      font-variant-numeric: var(--py-numeric, tabular-nums);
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
export class SetReserveDialogComponent extends SingleStepClaimDialog {
  private readonly data = inject<SetReserveDialogData>(MAT_DIALOG_DATA);

  protected readonly titleId = SET_RESERVE_TITLE_ID;
  protected readonly leadId = SET_RESERVE_LEAD_ID;
  protected readonly costTypes = COST_TYPES;

  protected readonly costType = signal<CostType>(this.data.costType);
  protected readonly newTotal = signal('');
  protected readonly reason = signal('');

  private readonly amountField = viewChild(AmountFieldComponent);
  private readonly reasonField = viewChild(ReasonFieldComponent);

  /** The version the last E32 was sent with: an unchanged version in the answer means nothing was recorded. */
  private sentVersion: number | null = null;

  protected readonly currency = computed(() => this.store.summary()?.policy.currency ?? null);

  /** "Current total …" and "Lowest allowed … (paid and waiting)" of the chosen cost type, as the server sent them. */
  protected readonly figures = computed(() => {
    const summary = this.store.summary();
    if (summary === undefined) return null;
    const figures = summary.financials[this.costType() === 'Indemnity' ? 'indemnity' : 'expense'];
    const current = this.money(figures.reserve);
    const floor = this.money(figures.floor);
    if (current === null || floor === null) return null;
    return {
      current: this.m.t('claim.dialogs.setReserve.currentTotal', { amount: current }),
      floor: this.m.t('claim.dialogs.setReserve.lowestAllowed', { amount: floor }),
    };
  });

  /** The preview input (Signal state tree "Preview state" `input`): `null` while no new total is typed. */
  private readonly input = computed<ReservePreviewRequest | null>(() =>
    this.newTotal() === '' ? null : { costType: this.costType(), newTotal: this.newTotal() });

  /** The new total has the server's format (`valid(…)` of the design; the amount field's own check). */
  private readonly amountValid = computed(() => this.amountField()?.valid() === true);

  /** The input 300 ms after its last change (LD-06). */
  private readonly debouncedInput = toSignal(
    toObservable(this.input).pipe(debounceTime(PREVIEW_DEBOUNCE_MS), distinctUntilChanged(sameJson)),
    { initialValue: null },
  );

  /** E21 `POST …/reserves/preview`: a new request value aborts the one in flight (SA-06); no key, no `If-Match`. */
  readonly preview = httpResource<ReservePreview>(() => {
    const body = this.debouncedInput();
    const claimNumber = this.claimNumber();
    if (body === null || !claimNumber || !this.amountValid()) return undefined;
    return {
      url: apiPaths.reservePreview(claimNumber), method: 'POST', body,
      context: new HttpContext().set(ERRORS_SHOWN_IN_PLACE, true),
    };
  });

  /** The change line, for the current input only (a preview of an older input is never shown). */
  protected readonly previewLine = computed<PreviewLine>(() => {
    const input = this.input();
    if (input === null || !this.amountValid()) return { state: 'none' };
    if (!sameJson(input, this.debouncedInput()) || this.preview.isLoading()) return { state: 'pending' };
    if (this.preview.status() === 'error') return { state: 'failed', failure: classifyReadFailure(this.preview.error()) };
    return this.preview.hasValue() ? { state: 'ready', preview: this.preview.value() } : { state: 'pending' };
  });

  /** The same total as now (the server's `noChange`): the primary button closes without a command. */
  protected readonly noChange = computed(() => {
    const line = this.previewLine();
    return line.state === 'ready' && line.preview.noChange && !this.submission.isBusy();
  });

  /** "Change to be recorded: Adjustment +GBP 500.00", or "No change; nothing will be recorded." */
  protected readonly changeText = computed(() => {
    const line = this.previewLine();
    if (line.state !== 'ready') return '';
    const { preview } = line;
    if (preview.noChange || preview.kind === null || preview.delta === null) return this.m.t('claim.dialogs.setReserve.noChange');
    const delta = this.reference.formatSignedMoney(preview.delta);
    if (delta === undefined) return '';
    return this.m.t('claim.dialogs.setReserve.change', {
      kind: this.m.enumLabel('reserveMovementKind', preview.kind), delta,
    });
  });

  protected readonly previewFailureText = computed(() => {
    const line = this.previewLine();
    return line.state === 'failed' ? line.failure.refusal?.detail ?? this.m.t('claim.dialogs.setReserve.previewFailed') : '';
  });

  protected readonly previewCanCheckAgain = computed(() => {
    const line = this.previewLine();
    return line.state === 'failed' && line.failure.canCheckAgain;
  });

  /** EC-14: a floor refusal of the save also shows under the new total. */
  protected readonly floorRefusal = computed(() => {
    const refusal = this.otherRefusal();
    return refusal?.code === 'RESERVE_BELOW_FLOOR' ? refusal.detail : null;
  });

  /** Opens D-09 (R5-2): the only way the header, Financials and `openNextStep` open it. */
  static open(dialog: MatDialog, data: SetReserveDialogData): MatDialogRef<SetReserveDialogComponent, ClaimDialogResult> {
    return dialog.open<SetReserveDialogComponent, SetReserveDialogData, ClaimDialogResult>(SetReserveDialogComponent, {
      data, injector: data.injector, width: DIALOG_WIDTH, maxWidth: DIALOG_MAX_WIDTH,
      autoFocus: 'first-tabbable', restoreFocus: true, ariaLabelledBy: SET_RESERVE_TITLE_ID, ariaDescribedBy: SET_RESERVE_LEAD_ID,
    });
  }

  /** The primary button: "Close" for the same total, otherwise "Save reserve". */
  protected primary(): Promise<void> {
    if (this.noChange()) {
      this.dialogRef.close();
      return Promise.resolve();
    }
    return this.confirm();
  }

  protected action(): ClaimAction {
    return 'SetReserve';
  }

  /** Errors in field order: the new total, then the reason. */
  protected fieldErrors(): readonly DialogFieldError[] {
    const errors: DialogFieldError[] = [];
    const amount = this.amountField();
    const amountError = amount?.error() ?? null;
    if (amount !== undefined && amountError !== null) {
      errors.push({ id: amount.fieldId(), text: amountError, focus: () => amount.focus() });
    }
    const reason = this.reasonField();
    const reasonError = reason?.error() ?? null;
    if (reason !== undefined && reasonError !== null) {
      errors.push({ id: reason.fieldId(), text: reasonError, focus: () => reason.focus() });
    }
    return errors;
  }

  protected fieldsValid(): boolean {
    return this.amountField()?.valid() === true && this.reasonField()?.valid() === true;
  }

  protected request(claimNumber: string): { url: string; body: SetReserveRequest } {
    this.sentVersion = this.store.baseVersion();
    return {
      url: apiPaths.reserves(claimNumber),
      body: { costType: this.costType(), newTotal: this.newTotal(), reason: this.reason() },
    };
  }

  /** The same total answers with the version unchanged (SQ-03): the snackbar says nothing was recorded. */
  protected successMessage(summary: ClaimSummary): string {
    return summary.version === this.sentVersion
      ? this.m.t('announce.reserveUnchanged')
      : this.m.t('announce.reserveSet', { costType: this.m.enumLabel('costType', this.costType()) });
  }
}
