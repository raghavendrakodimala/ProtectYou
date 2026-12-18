import {
  ChangeDetectionStrategy, Component, ElementRef, Injector, afterNextRender, computed, effect, inject, signal, viewChild,
} from '@angular/core';
import { MatButton } from '@angular/material/button';
import { ErrorStateMatcher } from '@angular/material/core';
import {
  MAT_DIALOG_DATA, MatDialog, MatDialogActions, MatDialogContent, MatDialogRef, MatDialogTitle,
} from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInput, MatInputModule } from '@angular/material/input';
import { MatProgressSpinner } from '@angular/material/progress-spinner';
import { MatRadioButton, MatRadioGroup } from '@angular/material/radio';
import { MatSelect, MatSelectModule } from '@angular/material/select';
import { Router } from '@angular/router';
import { apiPaths } from '../../../core/api/api-paths';
import { CommandSubmission } from '../../../core/command/command-submission';
import { formatCalendarDate } from '../../../core/format/date.pipes';
import { ClaimAction, ClaimSummary, CloseRequest, ClosureOutcome } from '../../../core/models/api.models';
import { DialogErrorSummaryComponent, DialogFieldError } from '../../../shared/error-summary/dialog-error-summary.component';
import { ReasonFieldComponent } from '../../../shared/reason-field/reason-field.component';
import { RefusalAlertAction, RefusalAlertComponent } from '../../../shared/refusal-alert/refusal-alert.component';
import { StaleChangePanelComponent } from '../../../shared/stale-change-panel/stale-change-panel.component';
import { UnknownOutcomeComponent } from '../../../shared/unknown-outcome/unknown-outcome.component';
import { ClaimCommandDialog, ClaimDialogData, ClaimDialogResult, DIALOG_MAX_WIDTH } from './claim-command-dialog';

/** ui-spec §5: D-05 is 720 px wide (the other dialogs use `DIALOG_WIDTH`). */
const CLOSE_DIALOG_WIDTH = '720px';

/** The Close menu actions and the outcome each one preselects (ui-spec D-05; FR-29…FR-32). */
const CLOSE_ACTIONS: Readonly<Record<ClosureOutcome, ClaimAction>> = {
  Settled: 'CloseSettled',
  Declined: 'CloseDeclined',
  Withdrawn: 'CloseWithdrawn',
  Duplicate: 'CloseDuplicate',
};
const OUTCOMES: readonly ClosureOutcome[] = ['Settled', 'Declined', 'Withdrawn', 'Duplicate'];

/** The outcome a Close menu action preselects in D-05, or `null` for any other action. */
export function closeOutcomeOf(action: ClaimAction): ClosureOutcome | null {
  return OUTCOMES.find((outcome) => CLOSE_ACTIONS[outcome] === action) ?? null;
}

/** D-05 data (R5-2; see `ClaimDialogData`): `outcome` is the one chosen in the Close menu. */
export interface CloseClaimDialogData extends ClaimDialogData {
  readonly outcome: ClosureOutcome;
}

const CLOSE_TITLE_ID = 'py-close-claim-title';
const CLOSE_DESCRIPTION_ID = 'py-close-claim-description';
const DECLINE_REASON_ID = 'py-close-claim-decline-reason';
const ORIGINAL_ID = 'py-close-claim-original';

/**
 * D-05 Close claim, two steps (design: Angular "Components" `CloseClaimDialogComponent`; ui-spec D-05,
 * §9.7; wireframes `d-05-step-1-decline`, `d-05-step-2-close-confirmation`,
 * `d-05-step-2-settled-excess-warning`; US-20…US-23, US-30; FR-29…FR-33, FR-36; AC-30.3; E28).
 *
 * - Step 1: the outcomes the server allows (its Close menu actions), the one chosen in the menu
 *   preselected; only the selected outcome's fields show, and input typed for another outcome is kept
 *   until the dialog closes. Declined: decline reason (`ReferenceStore.declineReasons`, label shown,
 *   code sent; a reason excluded for the claim's market is not offered, and one that requires a
 *   coverage alert only while the alert is active) and the explanation for the customer. Withdrawn:
 *   reason. Duplicate: original claim number and reason. The text fields follow the E03 reason rule.
 * - "Review close ›" checks the fields and enters step 2, which starts the instruction (its
 *   idempotency key). The title becomes "Step 2 of 2: confirm" and takes focus.
 * - Step 2: the outcome, the release per cost type from `summary.releaseOnClose`, the follow-up date
 *   that will be cleared, the assignee line (or "You will become the assignee" on an unassigned
 *   claim), the letter line and, when `summary.excessNotYetDeducted` is set, the H51 warning, which
 *   never blocks. "‹ Back" keeps the step 1 input. Refusals show at the top of step 2;
 *   `PAYMENT_PENDING` offers "Open Payments".
 */
@Component({
  selector: 'app-close-claim-dialog',
  standalone: true,
  imports: [
    DialogErrorSummaryComponent, MatButton, MatDialogActions, MatDialogContent, MatDialogTitle, MatFormFieldModule,
    MatIconModule, MatInputModule, MatProgressSpinner, MatRadioButton, MatRadioGroup, MatSelectModule,
    ReasonFieldComponent, RefusalAlertComponent, StaleChangePanelComponent, UnknownOutcomeComponent,
  ],
  providers: [CommandSubmission],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h2 #title mat-dialog-title class="py-close-claim__title" tabindex="-1" [id]="titleId">
      @if (step() === 1) {
        {{ m.t('claim.dialogs.closeClaim.title', { claimNumber: claimNumber() }) }}
      } @else {
        {{ m.t('claim.dialogs.closeClaim.titleConfirm', { claimNumber: claimNumber() }) }}
      }
    </h2>
    <mat-dialog-content [attr.aria-busy]="submission.isBusy()">
      @if (step() === 1) {
        <app-dialog-error-summary [errors]="summaryErrors()" [attempt]="summaryAttempt()" />
        <fieldset class="py-close-claim__outcomes">
          <legend id="py-close-claim-outcome">{{ m.t('claim.dialogs.closeClaim.outcome') }}</legend>
          <mat-radio-group
            aria-labelledby="py-close-claim-outcome"
            [value]="outcome()"
            (change)="outcome.set($event.value)"
          >
            @for (o of outcomes(); track o) {
              <mat-radio-button [value]="o" [class]="'py-close-claim__outcome-' + o">
                {{ m.enumLabel('closureOutcome', o) }}
              </mat-radio-button>
            }
          </mat-radio-group>
        </fieldset>
        @switch (outcome()) {
          @case ('Declined') {
            <mat-form-field appearance="outline" class="py-close-claim__field">
              <mat-label>{{ m.t('claim.dialogs.closeClaim.declineReason') }}</mat-label>
              <mat-select
                class="py-close-claim__decline-reason"
                required
                [id]="declineReasonId"
                [errorStateMatcher]="declineReasonMatcher"
                [value]="declineReason()"
                (selectionChange)="declineReason.set($event.value)"
              >
                @for (r of declineReasons(); track r.code) {
                  <mat-option [value]="r.code">{{ r.label }}</mat-option>
                }
              </mat-select>
              @if (showDeclineReasonError()) {
                <mat-error>{{ declineReasonError() }}</mat-error>
              }
            </mat-form-field>
            <app-reason-field
              label="claim.dialogs.closeClaim.explanation"
              fieldId="py-close-claim-explanation"
              [submitted]="submitted()"
              [(value)]="explanation"
            />
            <p class="py-close-claim__note">
              <mat-icon aria-hidden="true">info</mat-icon>
              <span>{{ m.t('claim.dialogs.closeClaim.explanationNote') }}</span>
            </p>
          }
          @case ('Withdrawn') {
            <app-reason-field
              label="claim.dialogs.closeClaim.reason"
              fieldId="py-close-claim-withdrawn-reason"
              [submitted]="submitted()"
              [(value)]="withdrawnReason"
            />
          }
          @case ('Duplicate') {
            <mat-form-field appearance="outline" class="py-close-claim__field">
              <mat-label>{{ m.t('claim.dialogs.closeClaim.originalClaimNumber') }}</mat-label>
              <input
                matInput
                required
                autocomplete="off"
                #original
                class="py-close-claim__original"
                [id]="originalId"
                [errorStateMatcher]="originalMatcher"
                [value]="originalClaimNumber()"
                (input)="originalClaimNumber.set(inputValue($event))"
              />
              @if (showOriginalError()) {
                <mat-error>{{ originalError() }}</mat-error>
              }
            </mat-form-field>
            <app-reason-field
              label="claim.dialogs.closeClaim.reason"
              fieldId="py-close-claim-duplicate-reason"
              [submitted]="submitted()"
              [(value)]="duplicateReason"
            />
          }
        }
        @if (outcome() !== 'Settled') {
          <p class="py-close-claim__required">{{ m.t('common.requiredNote') }}</p>
        }
      } @else {
        @if (staleRefusal(); as refusal) {
          <app-stale-change-panel [refusal]="refusal" [noLongerAvailable]="noLongerAvailable()" [focusOnShow]="true" (reload)="reloadClaim()" />
        } @else if (otherRefusal(); as refusal) {
          <app-refusal-alert
            [refusal]="refusal"
            [action]="refusal.code === 'PAYMENT_PENDING' ? openPayments : null"
            [focusOnShow]="true"
            (takeOver)="onTakeOver()"
            (allowedActionsChange)="onAllowedActions($event)"
          />
        }
        <app-unknown-outcome [submission]="submission" (checked)="finish($event)" />
        @if (facts(); as facts) {
          <div class="py-close-claim__facts" [id]="descriptionId">
            <p class="py-close-claim__closing-as">{{ facts.closingAs }}</p>
            @if (facts.releases.length) {
              <p class="py-close-claim__release-title">{{ m.t('claim.dialogs.closeClaim.releaseTitle') }}</p>
              <dl class="py-close-claim__releases">
                @for (release of facts.releases; track release.costType) {
                  <div>
                    <dt>{{ release.costType }}</dt>
                    <dd>{{ release.amount }}</dd>
                  </div>
                }
              </dl>
            } @else {
              <p class="py-close-claim__release-title">{{ m.t('claim.dialogs.closeClaim.nothingToRelease') }}</p>
            }
            <p class="py-close-claim__outstanding">{{ facts.outstandingAfter }}</p>
            <div class="py-close-claim__people">
              @if (facts.followUpCleared; as followUp) {
                <p>{{ followUp }}</p>
              }
              <p>{{ facts.assignee }}</p>
            </div>
            @if (facts.letter; as letter) {
              <p class="py-close-claim__letter">{{ letter }}</p>
            }
            @if (facts.excessWarning; as warning) {
              <p class="py-close-claim__warning">
                <mat-icon aria-hidden="true">warning</mat-icon>
                <span class="py-visually-hidden">{{ m.t('claim.warnings.label') }}</span>
                <span>{{ warning }}</span>
              </p>
            }
          </div>
        }
      }
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      @if (step() === 1) {
        <button mat-button type="button" class="py-close-claim__cancel" (click)="dialogRef.close()">
          {{ m.t('common.cancel') }}
        </button>
        <button mat-flat-button type="button" class="py-close-claim__review" (click)="review()">
          {{ m.t('claim.dialogs.closeClaim.review') }}
        </button>
      } @else {
        <button
          mat-button
          type="button"
          class="py-close-claim__back"
          [disabled]="submission.isBusy() || submission.canRetry()"
          (click)="back()"
        >
          {{ m.t('claim.dialogs.closeClaim.back') }}
        </button>
        <button
          mat-flat-button
          type="button"
          class="py-close-claim__confirm"
          [disabled]="!canSubmit()"
          [attr.aria-busy]="submission.isBusy()"
          (click)="confirm()"
        >
          @if (submission.isBusy()) {
            <mat-progress-spinner mode="indeterminate" diameter="18" aria-hidden="true" />
            {{ m.t('common.saving') }}
          } @else {
            {{ m.t('claim.dialogs.closeClaim.confirm') }}
          }
        </button>
      }
    </mat-dialog-actions>
  `,
  styles: `
    app-stale-change-panel,
    app-refusal-alert,
    app-unknown-outcome {
      margin-bottom: 12px;
    }

    .py-close-claim__title:focus-visible {
      outline: 2px solid var(--mat-sys-primary);
      outline-offset: 2px;
    }

    .py-close-claim__outcomes {
      margin: 0 0 12px;
      padding: 0;
      border: 0;

      legend {
        padding: 0;
        font: var(--mat-sys-label-large);
      }
    }

    .py-close-claim__field {
      width: 100%;
    }

    .py-close-claim__note {
      display: flex;
      align-items: center;
      gap: 8px;
      margin: 0 0 12px;
      color: var(--mat-sys-on-surface-variant);
    }

    .py-close-claim__required {
      margin: 0;
      font: var(--mat-sys-body-small);
      color: var(--mat-sys-on-surface-variant);
    }

    .py-close-claim__facts p {
      margin: 0 0 8px;
    }

    .py-close-claim__releases {
      margin: 0 0 8px;
      padding-inline-start: 16px;

      div {
        display: flex;
        gap: 24px;
      }

      dt {
        min-width: 96px;
      }

      dd {
        margin: 0;
        font-variant-numeric: var(--py-numeric);
      }
    }

    .py-close-claim__people {
      display: flex;
      flex-wrap: wrap;
      gap: 4px 24px;
    }

    .py-close-claim__warning {
      display: flex;
      align-items: center;
      gap: 8px;
      padding: 8px 12px;
      background: var(--py-warning-container);
      color: var(--py-warning-on-container);
      border: 1.5px solid var(--py-warning);
      border-inline-start: 5px solid var(--py-warning);
      border-radius: 4px;
    }

    .py-close-claim__confirm mat-progress-spinner {
      display: inline-block;
      margin-inline-end: 8px;
      vertical-align: middle;
    }
  `,
})
export class CloseClaimDialogComponent extends ClaimCommandDialog {
  private readonly data = inject<CloseClaimDialogData>(MAT_DIALOG_DATA);
  private readonly router = inject(Router);
  private readonly injector = inject(Injector);

  protected readonly titleId = CLOSE_TITLE_ID;
  protected readonly descriptionId = CLOSE_DESCRIPTION_ID;
  protected readonly declineReasonId = DECLINE_REASON_ID;
  protected readonly originalId = ORIGINAL_ID;

  protected readonly step = signal<1 | 2>(1);
  protected readonly outcome = signal<ClosureOutcome>(this.data.outcome);
  protected readonly declineReason = signal<string | null>(null);
  protected readonly explanation = signal('');
  protected readonly withdrawnReason = signal('');
  protected readonly duplicateReason = signal('');
  protected readonly originalClaimNumber = signal('');

  private readonly title = viewChild.required<ElementRef<HTMLElement>>('title');
  private readonly reasonField = viewChild(ReasonFieldComponent);
  private readonly declineReasonSelect = viewChild(MatSelect);
  private readonly originalInput = viewChild(MatInput);
  private readonly originalElement = viewChild('original', { read: ElementRef<HTMLInputElement> });

  /** Opens D-05 (R5-2): the only way the header opens it. */
  static open(
    dialog: MatDialog, data: CloseClaimDialogData,
  ): MatDialogRef<CloseClaimDialogComponent, ClaimDialogResult> {
    return dialog.open<CloseClaimDialogComponent, CloseClaimDialogData, ClaimDialogResult>(CloseClaimDialogComponent, {
      data, injector: data.injector, width: CLOSE_DIALOG_WIDTH, maxWidth: DIALOG_MAX_WIDTH, autoFocus: 'first-tabbable',
      restoreFocus: true, ariaLabelledBy: CLOSE_TITLE_ID, ariaDescribedBy: CLOSE_DESCRIPTION_ID,
    });
  }

  /** The outcomes the server allows now (its Close actions), in the menu order; the preselected one always. */
  protected readonly outcomes = computed(() =>
    OUTCOMES.filter((o) => o === this.data.outcome || this.store.canDo(CLOSE_ACTIONS[o])));

  /**
   * The decline reasons offered (FR-30, H42; R7.1-4): from E03, without those excluded for the claim's
   * market, and those that require a coverage alert only while the claim's alert is active.
   */
  protected readonly declineReasons = computed(() => {
    const summary = this.store.summary();
    if (summary === undefined) return [];
    return this.reference.declineReasons().filter((r) =>
      !r.excludedMarkets.includes(summary.policy.market) && (!r.requiresCoverageAlert || summary.coverageAlert));
  });

  /**
   * Step 1 choice checks (ui-spec D-05 "Step 1 checks", §9.7; code audit T9.15 item 4): a missing
   * choice is a format check. The texts are the server's English of record (LLD-2.7 mirrors); the
   * server still checks both.
   */
  protected readonly declineReasonError = computed(() =>
    this.outcome() === 'Declined' && this.declineReason() === null ? this.m.t('mirror.DECLINE_DETAILS_REQUIRED.Detail') : null);
  protected readonly originalError = computed(() =>
    this.outcome() === 'Duplicate' && !this.originalClaimNumber().trim()
      ? this.m.t('mirror.DUPLICATE_ORIGINAL_INVALID.Detail')
      : null);
  protected readonly showDeclineReasonError = computed(() => this.submitted() && this.declineReasonError() !== null);
  protected readonly showOriginalError = computed(() => this.submitted() && this.originalError() !== null);

  /** Material shows the error state (outline, `aria-invalid`, `mat-error`) exactly when the check shows. */
  protected readonly declineReasonMatcher: ErrorStateMatcher = { isErrorState: () => this.showDeclineReasonError() };
  protected readonly originalMatcher: ErrorStateMatcher = { isErrorState: () => this.showOriginalError() };

  constructor() {
    super();
    // Without a forms control Material never re-reads its matcher by itself (as `ReasonFieldComponent`).
    effect(() => {
      this.showDeclineReasonError();
      this.declineReasonSelect()?.updateErrorState();
    });
    effect(() => {
      this.showOriginalError();
      this.originalInput()?.updateErrorState();
    });
  }

  /** "Open Payments" on a `PAYMENT_PENDING` refusal: the dialog closes and the Payments section opens. */
  protected readonly openPayments: RefusalAlertAction = {
    label: 'claim.dialogs.closeClaim.openPayments',
    run: () => {
      const claimNumber = this.claimNumber();
      this.dialogRef.close();
      void this.router.navigate(['/claims', claimNumber, 'payments']);
    },
  };

  /** The step 2 facts, from the claim as loaded (no arithmetic); `null` until E03 and E11 are there. */
  protected readonly facts = computed(() => {
    const summary = this.store.summary();
    if (summary === undefined) return null;
    const outstanding = this.money({ amount: '0', currency: summary.policy.currency });
    if (outstanding === null) return null;
    const outcome = this.outcome();
    const outcomeLabel = this.m.enumLabel('closureOutcome', outcome);
    const reason = this.declineReason();
    const closingAs = outcome === 'Declined' && reason !== null
      ? this.m.t('claim.dialogs.closeClaim.outcomeWithReason', {
        outcome: outcomeLabel, reason: this.reference.declineReasonLabel(reason),
      })
      : outcomeLabel;
    const excess = summary.excessNotYetDeducted;
    const excessAmount = excess ? this.money(excess) : null;
    return {
      closingAs: this.m.t('claim.dialogs.closeClaim.closingAs', { outcome: closingAs }),
      releases: summary.releaseOnClose.map((r) => ({
        costType: this.m.enumLabel('costType', r.costType),
        amount: this.money(r.amount) ?? '',
      })),
      // Every reserve is released with the close, so nothing is outstanding afterwards (FR-29, FR-33).
      outstandingAfter: this.m.t('claim.dialogs.closeClaim.outstandingAfter', { amount: outstanding }),
      followUpCleared: summary.followUpDate
        ? this.m.t('claim.dialogs.closeClaim.followUpCleared', { date: formatCalendarDate(summary.followUpDate) })
        : null,
      assignee: summary.assignee
        ? this.m.t('claim.dialogs.closeClaim.assigneeStays', { name: summary.assignee.displayName })
        : this.m.t('claim.dialogs.closeClaim.becomeAssignee'),
      letter: this.letterLine(summary, outcome),
      excessWarning: excessAmount === null ? null : this.m.t('claim.warnings.excessNotYetDeducted', { amount: excessAmount }),
    };
  });

  protected action(): ClaimAction {
    return CLOSE_ACTIONS[this.outcome()];
  }

  /** Step 1 errors in field order: the decline reason or the original number first, then the text field. */
  protected fieldErrors(): readonly DialogFieldError[] {
    const errors: DialogFieldError[] = [];
    const declineReasonError = this.declineReasonError();
    if (declineReasonError !== null) {
      errors.push({ id: DECLINE_REASON_ID, text: declineReasonError, focus: () => this.declineReasonSelect()?.focus() });
    }
    const originalError = this.originalError();
    if (originalError !== null) {
      errors.push({ id: ORIGINAL_ID, text: originalError, focus: () => this.originalElement()?.nativeElement.focus() });
    }
    const field = this.reasonField();
    const error = field?.error() ?? null;
    if (field !== undefined && error !== null) errors.push({ id: field.fieldId(), text: error, focus: () => field.focus() });
    return errors;
  }

  protected fieldsValid(): boolean {
    if (this.outcome() === 'Settled') return true;
    return this.declineReasonError() === null && this.originalError() === null && (this.reasonField()?.valid() ?? false);
  }

  protected successMessage(summary: ClaimSummary): string {
    return this.m.t('claim.dialogs.closeClaim.success', {
      claimNumber: summary.claimNumber, outcome: this.m.enumLabel('closureOutcome', this.outcome()),
    });
  }

  /** "Review close ›": the fields are checked and the confirm step starts a new instruction. */
  protected review(): void {
    if (!this.checkFields()) return;
    this.summaryErrors.set([]);
    this.submission.startInstruction();
    this.step.set(2);
    this.focusTitle();
  }

  /** "‹ Back": step 1 with its input; the open instruction ends. */
  protected back(): void {
    if (this.submission.isBusy() || this.submission.canRetry()) return;
    this.submission.reset();
    this.step.set(1);
    this.focusTitle();
  }

  /** "Close claim": sends E28 (again after a refusal, with the same key after a 429). */
  protected confirm(): Promise<void> {
    return this.send(apiPaths.close(this.claimNumber()), this.request());
  }

  protected inputValue(event: Event): string {
    return (event.target as HTMLInputElement).value;
  }

  /** E28 `CloseRequest`: only the selected outcome's fields are sent. */
  private request(): CloseRequest {
    const outcome = this.outcome();
    const original = this.originalClaimNumber().trim();
    return {
      outcome,
      declineReason: outcome === 'Declined' ? this.declineReason() : null,
      customerExplanation: outcome === 'Declined' ? this.explanation() : null,
      text: outcome === 'Withdrawn' ? this.withdrawnReason() : outcome === 'Duplicate' ? this.duplicateReason() : null,
      originalClaimNumber: outcome === 'Duplicate' && original ? original : null,
    };
  }

  /**
   * The letter line (ui-spec D-05 "Letter line"; FR-89, AC-49.5): Declined names the claimant and the
   * claim market's complaints body from E03, as sent (code audit T9.15 item 3); there is no variant
   * without it, so the line waits for E03. The other outcomes produce no letter.
   */
  private letterLine(summary: ClaimSummary, outcome: ClosureOutcome): string | null {
    if (outcome !== 'Declined') return this.m.t('claim.dialogs.closeClaim.noLetter');
    const complaintsBody = this.reference.complaintsBody(summary.policy.market);
    return complaintsBody === undefined
      ? null
      : this.m.t('claim.dialogs.closeClaim.declinedLetter', { name: summary.claimant.name, complaintsBody });
  }

  /** The new step's heading takes focus, so "Step 2 of 2: confirm" is announced (ui-spec §9.3). */
  private focusTitle(): void {
    afterNextRender(() => this.title().nativeElement.focus(), { injector: this.injector });
  }
}
