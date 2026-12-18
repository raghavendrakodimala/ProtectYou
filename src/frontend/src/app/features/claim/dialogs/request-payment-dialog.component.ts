import { HttpContext, httpResource } from '@angular/common/http';
import {
  ChangeDetectionStrategy, Component, ElementRef, Injector, afterNextRender, computed, effect, inject, linkedSignal, signal,
  viewChild,
} from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { MatButton } from '@angular/material/button';
import { ErrorStateMatcher } from '@angular/material/core';
import { MAT_DIALOG_DATA, MatDialog, MatDialogActions, MatDialogContent, MatDialogRef, MatDialogTitle } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatProgressSpinner } from '@angular/material/progress-spinner';
import { MatRadioButton, MatRadioGroup } from '@angular/material/radio';
import { MatSelect, MatSelectModule } from '@angular/material/select';
import { debounceTime, distinctUntilChanged } from 'rxjs';
import { apiPaths } from '../../../core/api/api-paths';
import { CommandSubmission, ERRORS_SHOWN_IN_PLACE, classifyReadFailure } from '../../../core/command/command-submission';
import {
  ClaimAction, ClaimSummary, CostType, ExpenseLabel, PayeeType, PaymentPreview, PaymentRequest, PaymentSummary, Repairer,
  Vendor,
} from '../../../core/models/api.models';
import { Refusal } from '../../../core/models/problem';
import { AmountFieldComponent } from '../../../shared/amount-field/amount-field.component';
import { DialogErrorSummaryComponent, DialogFieldError } from '../../../shared/error-summary/dialog-error-summary.component';
import { RefusalAlertAction, RefusalAlertComponent } from '../../../shared/refusal-alert/refusal-alert.component';
import { StaleChangePanelComponent } from '../../../shared/stale-change-panel/stale-change-panel.component';
import { UnknownOutcomeComponent } from '../../../shared/unknown-outcome/unknown-outcome.component';
import { ClaimCommandDialog, ClaimDialogData, ClaimDialogResult, DIALOG_MAX_WIDTH } from './claim-command-dialog';
import { PREVIEW_DEBOUNCE_MS, sameJson } from './set-reserve-dialog.component';

/** ui-spec §5: D-10 is 720 px wide (the other dialogs use `DIALOG_WIDTH`). */
const REQUEST_PAYMENT_DIALOG_WIDTH = '720px';

const REQUEST_PAYMENT_TITLE_ID = 'py-request-payment-title';
const REQUEST_PAYMENT_LEAD_ID = 'py-request-payment-lead';
const PAYEE_ID = 'py-request-payment-payee';
const GROSS_ID = 'py-request-payment-gross';
const COST_TYPE_HINT_ID = 'py-request-payment-cost-type-hint';
const PAYEE_TYPE_HINT_ID = 'py-request-payment-payee-type-hint';

/** The cost types and the claim action that offers each (FR-56). */
const COST_TYPE_ACTIONS: Readonly<Record<CostType, ClaimAction>> = {
  Indemnity: 'RequestIndemnityPayment',
  Expense: 'RequestExpensePayment',
};
const COST_TYPES: readonly CostType[] = ['Indemnity', 'Expense'];
/** Indemnity goes to the claimant or a repairer; Expense to a vendor (DOM-82, FR-56). */
const PAYEE_TYPES: Readonly<Record<CostType, readonly PayeeType[]>> = {
  Indemnity: ['Claimant', 'Repairer'],
  Expense: ['Vendor'],
};
const EXPENSE_LABELS: readonly ExpenseLabel[] = ['Surveyor', 'Legal', 'Other'];

/**
 * D-10 data (R5-2; see `ClaimDialogData`). Request mode: `costType` is the one the trigger names (the
 * header's "Request payment (Indemnity)" / "(Expense)" buttons). Retry mode: `retryOfPaymentNumber` is the
 * failed payment; the dialog pre-fills from it and links the new payment to it (FR-65, AC-39.4).
 */
export interface RequestPaymentDialogData extends ClaimDialogData {
  readonly costType?: CostType;
  readonly retryOfPaymentNumber?: number;
}

interface PayeeOption {
  readonly id: string;
  readonly label: string;
}

/**
 * D-10 Request payment and Retry, two steps (design: Angular "Components" `RequestPaymentDialogComponent`,
 * "Signal state tree" Preview state; LD-06, LD-19, BF-05; SQ-04; T9.16 D-10 claimant payee ruling;
 * ui-spec D-10, F-04, §10.4; US-34…US-37, US-39, US-61; FR-56…FR-62, FR-65; E04, E05, E22, E33).
 *
 * - Step 1: cost type (those the server allows now, `RequestIndemnityPayment` / `RequestExpensePayment`,
 *   plus the pre-filled one), payee type (Indemnity: Claimant or Repairer; Expense: Vendor only), payee
 *   (the claimant from the claim summary, repairers from E04 or vendors from E05 of the claim's market),
 *   expense label (Expense only, optional), gross amount, and the claim's available to pay for the cost
 *   type and remaining excess as the server sent them. The `payeeId` sent is the payee's real id: the
 *   repairer's or vendor's `id`, or `summary.claimant.id`; in retry mode the failed payment's `payeeId`
 *   until the payee is changed. The id is never shown.
 * - Retry mode: title "Retry payment #n", every field pre-filled from the failed payment (editable), the
 *   banner "This new payment will be linked to failed payment #n.", and `retryOfPaymentNumber` sent.
 * - "Review payment ›" checks the fields and enters step 2, which starts the instruction (one key per
 *   instruction, ui-spec §10.4). "‹ Back" keeps the input and records nothing (AC-34.5).
 * - Step 2: gross, excess applied, net and available to pay after this request come only from the server
 *   preview E22 (no client arithmetic, BF-05): the step 1 input is debounced 300 ms (`debouncedInput`) and
 *   feeds an `httpResource`, so a new input aborts the preview in flight (SA-06). "Confirm request" is
 *   enabled only once the preview of the current input has answered. A preview refusal shows at the top
 *   of step 2 like a command refusal.
 * - "Confirm request" sends E33 `PaymentRequest`. `PAYMENT_EXCEEDS_OUTSTANDING` offers "Set reserve"
 *   (closes with `{ next: 'SetReserve', costType }`); `NOT_ASSIGNEE` offers "Take over…". Everything
 *   else as `ClaimCommandDialog`.
 */
@Component({
  selector: 'app-request-payment-dialog',
  standalone: true,
  imports: [
    AmountFieldComponent, DialogErrorSummaryComponent, MatButton, MatDialogActions, MatDialogContent, MatDialogTitle,
    MatFormFieldModule, MatProgressSpinner, MatRadioButton, MatRadioGroup, MatSelectModule, RefusalAlertComponent,
    StaleChangePanelComponent, UnknownOutcomeComponent,
  ],
  providers: [CommandSubmission],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h2 #titleHeading mat-dialog-title class="py-request-payment__title" tabindex="-1" [id]="titleId">{{ title() }}</h2>
    <mat-dialog-content [attr.aria-busy]="submission.isBusy()">
      @if (retryOf(); as number) {
        <p class="py-request-payment__retry-banner" [id]="step() === 1 ? leadId : null">
          {{ m.t('claim.dialogs.requestPayment.retryBanner', { number }) }}
        </p>
      }
      @if (step() === 1) {
        <app-dialog-error-summary [errors]="summaryErrors()" [attempt]="summaryAttempt()" />
        <fieldset class="py-request-payment__group">
          <legend id="py-request-payment-cost-type">{{ m.t('claim.dialogs.requestPayment.costType') }}</legend>
          <mat-radio-group
            aria-labelledby="py-request-payment-cost-type"
            [attr.aria-describedby]="showCostTypeHint() ? costTypeHintId : null"
            [value]="costType()"
            (change)="chooseCostType($event.value)"
          >
            @for (c of costTypes(); track c) {
              <mat-radio-button [value]="c" [class]="'py-request-payment__cost-type-' + c">{{ m.enumLabel('costType', c) }}</mat-radio-button>
            }
          </mat-radio-group>
          @if (showCostTypeHint()) {
            <p class="py-request-payment__hint py-request-payment__cost-type-hint" [id]="costTypeHintId">
              {{ m.t('claim.dialogs.requestPayment.costTypeHint') }}
            </p>
          }
        </fieldset>
        <fieldset class="py-request-payment__group">
          <legend id="py-request-payment-payee-type">{{ m.t('claim.dialogs.requestPayment.payeeType') }}</legend>
          <mat-radio-group
            aria-labelledby="py-request-payment-payee-type"
            [attr.aria-describedby]="payeeTypeHintId"
            [value]="payeeType()"
            (change)="choosePayeeType($event.value)"
          >
            @for (t of payeeTypes(); track t) {
              <mat-radio-button [value]="t" [class]="'py-request-payment__payee-type-' + t">{{ m.enumLabel('payeeType', t) }}</mat-radio-button>
            }
          </mat-radio-group>
          <p class="py-request-payment__hint py-request-payment__payee-type-hint" [id]="payeeTypeHintId">
            {{ m.t('claim.dialogs.requestPayment.payeeTypeHint') }}
          </p>
        </fieldset>
        <mat-form-field appearance="outline" class="py-request-payment__field">
          <mat-label>{{ m.t('claim.dialogs.requestPayment.payee') }}</mat-label>
          <mat-select
            class="py-request-payment__payee"
            required
            [id]="payeeFieldId"
            [disabled]="payeeType() === null"
            [errorStateMatcher]="payeeMatcher"
            [value]="payeeId()"
            (selectionChange)="payeeId.set($event.value)"
          >
            @for (p of payeeOptions(); track p.id) {
              <mat-option [value]="p.id">{{ p.label }}</mat-option>
            }
          </mat-select>
          @if (showPayeeError()) {
            <mat-error>{{ payeeError() }}</mat-error>
          } @else if (market(); as market) {
            <mat-hint>{{ m.t('claim.dialogs.requestPayment.payeeHint', { market }) }}</mat-hint>
          }
        </mat-form-field>
        @if (payeesFailed()) {
          <p class="py-request-payment__payees-failed" role="alert">{{ m.t('claim.dialogs.requestPayment.payeesLoadFailed') }}</p>
        }
        @if (costType() === 'Expense') {
          <mat-form-field appearance="outline" class="py-request-payment__field">
            <mat-label>{{ m.t('claim.dialogs.requestPayment.expenseLabel') }}</mat-label>
            <mat-select class="py-request-payment__expense-label" [value]="expenseLabel()" (selectionChange)="expenseLabel.set($event.value)">
              <mat-option [value]="null">{{ m.t('claim.dialogs.requestPayment.expenseLabelNone') }}</mat-option>
              @for (l of expenseLabels; track l) {
                <mat-option [value]="l">{{ m.enumLabel('expenseLabel', l) }}</mat-option>
              }
            </mat-select>
            <mat-hint>{{ m.t('claim.dialogs.requestPayment.expenseLabelHint') }}</mat-hint>
          </mat-form-field>
        }
        @if (currency(); as currency) {
          <app-amount-field
            label="claim.dialogs.requestPayment.gross"
            [fieldId]="grossFieldId"
            [currency]="currency"
            [submitted]="submitted()"
            [(value)]="gross"
          />
        }
        @if (balances(); as b) {
          <p class="py-request-payment__balances" [id]="retryOf() === null ? leadId : null">
            <span class="py-request-payment__available">{{ b.available }}</span>
            <span class="py-request-payment__remaining-excess">{{ b.remainingExcess }}</span>
          </p>
        }
        <p class="py-request-payment__required">{{ m.t('common.requiredNote') }}</p>
      } @else {
        @if (staleRefusal(); as refusal) {
          <app-stale-change-panel [refusal]="refusal" [noLongerAvailable]="noLongerAvailable()" [focusOnShow]="true" (reload)="reloadClaim()" />
        } @else if (shownRefusal(); as refusal) {
          <app-refusal-alert
            [refusal]="refusal"
            [focusOnShow]="true"
            [action]="refusal.code === 'PAYMENT_EXCEEDS_OUTSTANDING' ? setReserve : null"
            (takeOver)="onTakeOver()"
            (allowedActionsChange)="onAllowedActions($event)"
          />
        }
        <app-unknown-outcome [submission]="submission" (checked)="finish($event)" />
        <p class="py-request-payment__to">{{ confirmPayee() }}</p>
        <div class="py-request-payment__preview" aria-live="polite" [attr.aria-busy]="previewWorking() ? 'true' : null">
          @if (figures(); as f) {
            <dl class="py-request-payment__figures">
              <dt>{{ m.t('claim.dialogs.requestPayment.previewGross') }}</dt>
              <dd class="py-request-payment__gross">{{ f.gross }}</dd>
              <dt>{{ m.t('claim.dialogs.requestPayment.previewExcess') }}</dt>
              <dd class="py-request-payment__excess">{{ f.excess }} <span class="py-request-payment__excess-note">{{ f.excessNote }}</span></dd>
              <dt>{{ m.t('claim.dialogs.requestPayment.previewNet') }}</dt>
              <dd class="py-request-payment__net">{{ f.net }}</dd>
            </dl>
            <p class="py-request-payment__available-after">{{ f.availableAfter }}</p>
            <p class="py-request-payment__requested-note">{{ m.t('claim.dialogs.requestPayment.requestedNote') }}</p>
            @if (f.requiresApproval) {
              <p class="py-request-payment__approval-notice" role="note">{{ m.t('claim.dialogs.requestPayment.approvalNotice') }}</p>
            }
          } @else if (previewFailedText(); as failed) {
            <p class="py-request-payment__preview-failed">{{ failed }}</p>
            @if (previewCanCheckAgain()) {
              <button mat-stroked-button type="button" class="py-request-payment__check-again" (click)="preview.reload()">
                {{ m.t('common.checkAgain') }}
              </button>
            }
          } @else if (!previewRefusal()) {
            <p class="py-request-payment__preview-loading">{{ m.t('claim.dialogs.requestPayment.previewLoading') }}</p>
          }
        </div>
      }
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      @if (step() === 1) {
        <button mat-button type="button" class="py-request-payment__cancel" (click)="dialogRef.close()">
          {{ m.t('common.cancel') }}
        </button>
        <button mat-flat-button type="button" class="py-request-payment__review" (click)="review()">
          {{ m.t('claim.dialogs.requestPayment.review') }}
        </button>
      } @else {
        <button
          mat-button
          type="button"
          class="py-request-payment__back"
          [disabled]="submission.isBusy() || submission.canRetry()"
          (click)="back()"
        >
          {{ m.t('claim.dialogs.requestPayment.back') }}
        </button>
        <button
          mat-flat-button
          type="button"
          class="py-request-payment__confirm"
          [disabled]="!canSubmit() || figures() === null"
          [attr.aria-busy]="submission.isBusy()"
          (click)="confirm()"
        >
          @if (submission.isBusy()) {
            <mat-progress-spinner mode="indeterminate" diameter="18" aria-hidden="true" />
            {{ m.t('common.saving') }}
          } @else {
            {{ m.t('claim.dialogs.requestPayment.confirm') }}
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

    .py-request-payment__title:focus-visible {
      outline: 2px solid var(--mat-sys-primary);
      outline-offset: 2px;
    }

    .py-request-payment__retry-banner {
      margin: 0 0 12px;
      padding: 8px 12px;
      border-radius: 4px;
      background: var(--mat-sys-secondary-container);
      color: var(--mat-sys-on-secondary-container);
    }

    .py-request-payment__group {
      margin: 0 0 12px;
      padding: 0;
      border: 0;

      legend {
        padding: 0;
        font: var(--mat-sys-label-large);
      }
    }

    .py-request-payment__hint,
    .py-request-payment__required {
      margin: 0;
      font: var(--mat-sys-body-small);
      color: var(--mat-sys-on-surface-variant);
    }

    .py-request-payment__field {
      width: 100%;
    }

    .py-request-payment__payees-failed {
      margin: -8px 0 12px;
      color: var(--mat-sys-error);
    }

    .py-request-payment__balances {
      display: flex;
      flex-wrap: wrap;
      gap: 4px 24px;
      margin: 0 0 12px;
      font-variant-numeric: var(--py-numeric, tabular-nums);
    }

    .py-request-payment__to {
      margin: 0 0 8px;
      font-weight: 500;
    }

    .py-request-payment__figures {
      display: grid;
      grid-template-columns: max-content max-content;
      gap: 4px 24px;
      margin: 0 0 8px;

      dd {
        margin: 0;
        text-align: end;
        font-variant-numeric: var(--py-numeric, tabular-nums);
      }
    }

    .py-request-payment__excess-note {
      color: var(--mat-sys-on-surface-variant);
    }

    .py-request-payment__net {
      font-weight: 500;
    }

    .py-request-payment__available-after,
    .py-request-payment__requested-note,
    .py-request-payment__preview-failed,
    .py-request-payment__preview-loading {
      margin: 0 0 8px;
    }

    .py-request-payment__confirm mat-progress-spinner {
      display: inline-block;
      margin-inline-end: 8px;
      vertical-align: middle;
    }
  `,
})
export class RequestPaymentDialogComponent extends ClaimCommandDialog {
  private readonly data = inject<RequestPaymentDialogData>(MAT_DIALOG_DATA);
  private readonly injector = inject(Injector);

  protected readonly titleId = REQUEST_PAYMENT_TITLE_ID;
  protected readonly leadId = REQUEST_PAYMENT_LEAD_ID;
  protected readonly payeeFieldId = PAYEE_ID;
  protected readonly grossFieldId = GROSS_ID;
  protected readonly costTypeHintId = COST_TYPE_HINT_ID;
  protected readonly payeeTypeHintId = PAYEE_TYPE_HINT_ID;
  protected readonly expenseLabels = EXPENSE_LABELS;

  /** The failed payment retried (retry mode), as the claim summary holds it when the dialog opens. */
  private readonly retried: PaymentSummary | undefined = this.data.retryOfPaymentNumber === undefined
    ? undefined
    : this.store.payments().find((p) => p.paymentNumber === this.data.retryOfPaymentNumber);

  protected readonly step = signal<1 | 2>(1);
  protected readonly costType = signal<CostType>(this.retried?.costType ?? this.data.costType ?? this.firstAllowedCostType());
  protected readonly payeeType = signal<PayeeType | null>(
    this.retried?.payeeType ?? (this.costType() === 'Expense' ? 'Vendor' : null));
  /** The payee's real id (never shown): pre-filled in retry mode, set by the payee choice otherwise. */
  protected readonly payeeId = signal<string | null>(this.retried?.payeeId ?? null);
  protected readonly expenseLabel = signal<ExpenseLabel | null>(this.retried?.expenseLabel ?? null);
  protected readonly gross = signal(this.retried?.gross.amount ?? '');

  private readonly titleElement = viewChild.required<ElementRef<HTMLElement>>('titleHeading');
  private readonly amountField = viewChild(AmountFieldComponent);
  private readonly payeeSelect = viewChild(MatSelect);

  /** The payment numbers before the last E33, so the success can name the new payment (no arithmetic). */
  private numbersBefore: ReadonlySet<number> = new Set();

  protected readonly retryOf = computed(() => this.data.retryOfPaymentNumber ?? null);

  protected readonly title = computed(() => {
    const retryOf = this.retryOf();
    const confirm = this.step() === 2;
    if (retryOf !== null) {
      return this.m.t(confirm ? 'claim.dialogs.requestPayment.retryTitleConfirm' : 'claim.dialogs.requestPayment.retryTitle', { number: retryOf });
    }
    return this.m.t(confirm ? 'claim.dialogs.requestPayment.titleConfirm' : 'claim.dialogs.requestPayment.title', {
      claimNumber: this.claimNumber(),
    });
  });

  protected readonly market = computed(() => this.store.summary()?.policy.market ?? null);
  protected readonly currency = computed(() => this.store.summary()?.policy.currency ?? null);

  /** The cost types offered: those the server allows now (FR-56), and always the chosen one. */
  protected readonly costTypes = computed(() =>
    COST_TYPES.filter((c) => c === this.costType() || this.store.canDo(COST_TYPE_ACTIONS[c])));
  protected readonly payeeTypes = computed(() => PAYEE_TYPES[this.costType()]);
  /** ui-spec D-10 "Cost type hint": shown only when Indemnity is not offered, where it explains the missing option. */
  protected readonly showCostTypeHint = computed(() => !this.costTypes().includes('Indemnity'));

  private readonly readContext = new HttpContext().set(ERRORS_SHOWN_IN_PLACE, true);

  /** E04 repairers of the claim's market, read once Repairer is the payee type. */
  private readonly repairers = httpResource<Repairer[]>(() => {
    const market = this.market();
    return this.payeeType() === 'Repairer' && market
      ? { url: apiPaths.repairers, params: { market }, context: this.readContext }
      : undefined;
  });

  /** E05 vendors of the claim's market, read once Vendor is the payee type. */
  private readonly vendors = httpResource<Vendor[]>(() => {
    const market = this.market();
    return this.payeeType() === 'Vendor' && market
      ? { url: apiPaths.vendors, params: { market }, context: this.readContext }
      : undefined;
  });

  /** The payees of the chosen payee type: "{name} ({payee type})"; the id is only the option value. */
  protected readonly payeeOptions = computed<readonly PayeeOption[]>(() => {
    const type = this.payeeType();
    if (type === null) return [];
    const label = (name: string) => this.m.t('claim.dialogs.requestPayment.payeeOption', {
      name, payeeType: this.m.enumLabel('payeeType', type),
    });
    switch (type) {
      case 'Claimant': {
        const claimant = this.store.summary()?.claimant;
        return claimant ? [{ id: claimant.id, label: label(claimant.name) }] : [];
      }
      case 'Repairer':
        return this.repairers.hasValue() ? this.repairers.value().map((r) => ({ id: r.id, label: label(r.name) })) : [];
      case 'Vendor':
        return this.vendors.hasValue() ? this.vendors.value().map((v) => ({ id: v.id, label: label(v.name) })) : [];
    }
  });

  protected readonly payeesFailed = computed(() =>
    (this.payeeType() === 'Repairer' && this.repairers.status() === 'error')
    || (this.payeeType() === 'Vendor' && this.vendors.status() === 'error'));

  /** "Available to pay ({cost type}) …" and "Remaining excess …", as the server sent them. */
  protected readonly balances = computed(() => {
    const summary = this.store.summary();
    if (summary === undefined) return null;
    const costType = this.costType();
    const available = this.money(summary.financials[costType === 'Indemnity' ? 'indemnity' : 'expense'].availableToPay);
    const remainingExcess = this.money(summary.policy.remainingExcess);
    if (available === null || remainingExcess === null) return null;
    return {
      available: this.m.t('claim.dialogs.requestPayment.availableToPay', {
        costType: this.m.enumLabel('costType', costType), amount: available,
      }),
      remainingExcess: this.m.t('claim.dialogs.requestPayment.remainingExcess', { amount: remainingExcess }),
    };
  });

  /** A missing payee is a format check (§9.7); the server still checks the payee (`PAYEE_NOT_ALLOWED`). */
  protected readonly payeeError = computed(() =>
    this.payeeId() === null ? this.m.t('claim.dialogs.requestPayment.payeeRequired') : null);
  protected readonly showPayeeError = computed(() => this.submitted() && this.payeeError() !== null);
  protected readonly payeeMatcher: ErrorStateMatcher = { isErrorState: () => this.showPayeeError() };

  /**
   * The gross amount is valid, as the amount field last said. The field exists only on step 1; on step 2
   * the amount cannot change, so its last answer stands (and a field shown again after "‹ Back" answers
   * the same for the same amount, so the preview is not asked again).
   * Derived at once from the field's `valid` (not copied by an effect): an effect runs only at the next
   * change detection, so a keyboard Enter on "Review payment ›" right after typing read a stale `false`
   * and the dialog stayed on step 1 with no message.
   */
  private readonly amountValid = linkedSignal<boolean | undefined, boolean>({
    source: () => this.amountField()?.valid(),
    computation: (valid, previous) => valid ?? previous?.value ?? false,
  });

  /** The preview and command input (Signal state tree "Preview state" `input`): `null` until a payee and a gross are given. */
  private readonly input = computed<PaymentRequest | null>(() => {
    const payeeType = this.payeeType();
    const payeeId = this.payeeId();
    const grossAmount = this.gross();
    if (payeeType === null || payeeId === null || grossAmount === '') return null;
    const costType = this.costType();
    return {
      costType, payeeType, payeeId, expenseLabel: costType === 'Expense' ? this.expenseLabel() : null, grossAmount,
      retryOfPaymentNumber: this.data.retryOfPaymentNumber ?? null,
    };
  });

  /** The input 300 ms after its last change (LD-06). */
  private readonly debouncedInput = toSignal(
    toObservable(this.input).pipe(debounceTime(PREVIEW_DEBOUNCE_MS), distinctUntilChanged(sameJson)),
    { initialValue: null },
  );

  /** E22 `POST …/payments/preview`: a new request value aborts the one in flight (SA-06); no key, no `If-Match`. */
  readonly preview = httpResource<PaymentPreview>(() => {
    const body = this.debouncedInput();
    const claimNumber = this.claimNumber();
    if (body === null || !claimNumber || !this.amountValid()) return undefined;
    return { url: apiPaths.paymentPreview(claimNumber), method: 'POST', body, context: this.readContext };
  });

  /** The preview answers for the current input (a preview of an older input is never used). */
  private readonly previewCurrent = computed(() => {
    const input = this.input();
    return input !== null && this.amountValid() && sameJson(input, this.debouncedInput()) && !this.preview.isLoading();
  });

  private readonly previewFailure = computed(() =>
    this.previewCurrent() && this.preview.status() === 'error' ? classifyReadFailure(this.preview.error()) : null);

  /** A typed preview refusal (for example `PAYMENT_EXCEEDS_OUTSTANDING`), shown at the top of step 2. */
  protected readonly previewRefusal = computed<Refusal | null>(() => this.previewFailure()?.refusal ?? null);

  /** The refusal at the top of step 2: the command's first, else the preview's. */
  protected readonly shownRefusal = computed<Refusal | null>(() => this.otherRefusal() ?? this.previewRefusal());

  protected readonly previewFailedText = computed(() => {
    const failure = this.previewFailure();
    return failure !== null && failure.refusal === null ? this.m.t('claim.dialogs.requestPayment.previewFailed') : null;
  });

  protected readonly previewCanCheckAgain = computed(() => this.previewFailure()?.canCheckAgain === true);

  /** "{cost type} to {payee}" (step 2). */
  protected readonly confirmPayee = computed(() => {
    const payee = this.payeeOptions().find((p) => p.id === this.payeeId())?.label
      ?? (this.retried && this.retried.payeeId === this.payeeId()
        ? this.m.t('claim.dialogs.requestPayment.payeeOption', {
          name: this.retried.payeeName, payeeType: this.m.enumLabel('payeeType', this.retried.payeeType),
        })
        : '');
    return this.m.t('claim.dialogs.requestPayment.confirmPayee', { costType: this.m.enumLabel('costType', this.costType()), payee });
  });

  /** The step 2 figures, only from the E22 preview of the current input (BF-05); `null` until it has answered. */
  protected readonly figures = computed(() => {
    if (!this.previewCurrent() || this.preview.status() === 'error' || !this.preview.hasValue()) return null;
    const preview = this.preview.value();
    const gross = this.money(preview.gross);
    const excess = this.money(preview.excessApplied);
    const net = this.money(preview.net);
    const remainingAfter = this.money(preview.remainingExcessAfter);
    const availableAfter = this.money(preview.availableToPayAfter);
    if (gross === null || excess === null || net === null || remainingAfter === null || availableAfter === null) return null;
    return {
      gross, excess, net,
      excessNote: this.costType() === 'Expense'
        ? this.m.t('claim.dialogs.requestPayment.previewNoExcess')
        : this.m.t('claim.dialogs.requestPayment.previewExcessAfter', { amount: remainingAfter }),
      availableAfter: this.m.t('claim.dialogs.requestPayment.availableAfter', { amount: availableAfter }),
      // Stretch 2: the server decides (`PaymentPreviewDto.requiresApproval`); the dialog only shows the notice.
      requiresApproval: preview.requiresApproval,
    };
  });

  /**
   * The figures are being worked out (ui-spec D-10 "Step 2 figures states"): no figures, no failure and no
   * preview refusal yet. The figures area is then `aria-busy`, as in D-09.
   */
  protected readonly previewWorking = computed(() =>
    this.figures() === null && this.previewFailedText() === null && this.previewRefusal() === null);

  /** "Set reserve" on `PAYMENT_EXCEEDS_OUTSTANDING` (EC-07): D-09 on this cost type next. */
  protected readonly setReserve: RefusalAlertAction = {
    label: 'claim.dialogs.requestPayment.setReserve',
    run: () => this.closeWithNextStep({ next: 'SetReserve', costType: this.costType() }),
  };

  constructor() {
    super();
    // Without a forms control Material never re-reads its matcher by itself (as `ReasonFieldComponent`).
    effect(() => {
      this.showPayeeError();
      this.payeeSelect()?.updateErrorState();
    });
  }

  /** Opens D-10 (R5-2): the only way the header, Payments and the transfer page open it. */
  static open(
    dialog: MatDialog, data: RequestPaymentDialogData,
  ): MatDialogRef<RequestPaymentDialogComponent, ClaimDialogResult> {
    return dialog.open<RequestPaymentDialogComponent, RequestPaymentDialogData, ClaimDialogResult>(RequestPaymentDialogComponent, {
      data, injector: data.injector, width: REQUEST_PAYMENT_DIALOG_WIDTH, maxWidth: DIALOG_MAX_WIDTH,
      autoFocus: 'first-tabbable', restoreFocus: true, ariaLabelledBy: REQUEST_PAYMENT_TITLE_ID,
      ariaDescribedBy: REQUEST_PAYMENT_LEAD_ID,
    });
  }

  /** A new cost type: Expense fixes the payee type to Vendor; leaving Expense clears the vendor (FR-56). */
  protected chooseCostType(costType: CostType): void {
    this.costType.set(costType);
    if (costType === 'Expense') {
      this.choosePayeeType('Vendor');
    } else {
      this.expenseLabel.set(null);
      if (this.payeeType() === 'Vendor') this.choosePayeeType(null);
    }
  }

  /** A new payee type: the claimant is the only Claimant payee, so it is chosen at once; otherwise none yet. */
  protected choosePayeeType(payeeType: PayeeType | null): void {
    if (payeeType === this.payeeType()) return;
    this.payeeType.set(payeeType);
    this.payeeId.set(payeeType === 'Claimant' ? this.store.summary()?.claimant.id ?? null : null);
  }

  /** "Review payment ›": the fields are checked and the confirm step starts a new instruction. */
  protected review(): void {
    if (!this.checkFields()) return;
    this.summaryErrors.set([]);
    this.submission.startInstruction();
    this.step.set(2);
    this.focusTitle();
  }

  /** "‹ Back": step 1 with its input; the open instruction ends and nothing is recorded (AC-34.5). */
  protected back(): void {
    if (this.submission.isBusy() || this.submission.canRetry()) return;
    this.submission.reset();
    this.step.set(1);
    this.focusTitle();
  }

  /** "Confirm request": sends E33 (again after a refusal, with the same key after a 429). */
  protected confirm(): Promise<void> {
    const body = this.input();
    if (body === null || this.figures() === null) return Promise.resolve();
    this.numbersBefore = new Set(this.store.payments().map((p) => p.paymentNumber));
    return this.send(apiPaths.payments(this.claimNumber()), body);
  }

  protected action(): ClaimAction {
    return COST_TYPE_ACTIONS[this.costType()];
  }

  /** Step 1 errors in field order: the payee, then the gross amount. */
  protected fieldErrors(): readonly DialogFieldError[] {
    const errors: DialogFieldError[] = [];
    const payeeError = this.payeeError();
    if (payeeError !== null) errors.push({ id: PAYEE_ID, text: payeeError, focus: () => this.payeeSelect()?.focus() });
    const amount = this.amountField();
    const amountError = amount?.error() ?? null;
    if (amount !== undefined && amountError !== null) {
      errors.push({ id: amount.fieldId(), text: amountError, focus: () => amount.focus() });
    }
    return errors;
  }

  protected fieldsValid(): boolean {
    return this.payeeError() === null && this.amountValid();
  }

  /** "Payment #{n} requested.", the new payment being the one the response adds (FR-115). */
  protected successMessage(summary: ClaimSummary): string {
    const created = summary.payments.find((p) => !this.numbersBefore.has(p.paymentNumber));
    return created
      ? this.m.t('announce.paymentRequested', { paymentNumber: created.paymentNumber })
      : this.m.t('announce.paymentRequestedUnnumbered');
  }

  private firstAllowedCostType(): CostType {
    return COST_TYPES.find((c) => this.store.canDo(COST_TYPE_ACTIONS[c])) ?? 'Indemnity';
  }

  /** The new step's heading takes focus, so its title is announced (ui-spec §9.3). */
  private focusTitle(): void {
    afterNextRender(() => this.titleElement().nativeElement.focus(), { injector: this.injector });
  }
}
