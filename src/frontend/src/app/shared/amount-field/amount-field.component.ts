import {
  ChangeDetectionStrategy, Component, ElementRef, computed, effect, inject, input, model, signal, viewChild,
} from '@angular/core';
import { ErrorStateMatcher } from '@angular/material/core';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInput, MatInputModule } from '@angular/material/input';
import { MessageKey } from '../../core/i18n/message-key';
import { MessageService } from '../../core/i18n/message.service';
import { ReferenceStore } from '../../core/reference/reference.store';

/** The amount format the server accepts (`Money.Parse`, INV-25, DOM-16): digits and one decimal point. */
const AMOUNT_PATTERN = /^[0-9]+(\.[0-9]+)?$/;

/**
 * Keeps only what may be typed into an amount: digits and the first decimal point (ui-spec §9.7,
 * AC-61.1, AC-61.2, AC-32.9: a sign cannot be typed). Nothing is formatted while the user types.
 */
export function amountCharacters(text: string): string {
  let seenPoint = false;
  let kept = '';
  for (const c of text) {
    if (c >= '0' && c <= '9') kept += c;
    else if (c === '.' && !seenPoint) {
      seenPoint = true;
      kept += c;
    }
  }
  return kept;
}

let nextId = 0;

/**
 * Amount input (design: Angular "Components" `AmountFieldComponent`, "Screen text" mirrors table,
 * "Formatting"; ui-spec §9.7 "Money inputs", D-09, D-10; US-61, INV-25, FR-120).
 *
 * - The currency's ISO code is a fixed text prefix and part of the accessible name ("New total, GBP");
 *   `inputmode="decimal"`; only digits and one decimal point can be typed.
 * - Before submit it checks `^[0-9]+(\.[0-9]+)?$` and that the decimals are no more than the
 *   currency's minor units from `ReferenceStore` (E03); no limit is written in the SPA. The server
 *   repeats the check (`AMOUNT_INVALID`, or `PAYMENT_AMOUNT_NOT_POSITIVE`).
 * - The message is `mirror.AMOUNT_INVALID.Detail` with `currency` and `minorUnits`, shown after the
 *   user leaves the field or once `submitted` is set. Until the minor units are known the field is
 *   not valid and shows no message.
 */
@Component({
  selector: 'app-amount-field',
  standalone: true,
  imports: [MatFormFieldModule, MatInputModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-form-field appearance="outline" class="py-amount-field">
      <mat-label>{{ m.t(label()) }}</mat-label>
      <span matTextPrefix class="py-amount-field__currency">{{ currency() }}&nbsp;</span>
      <input
        #control
        matInput
        type="text"
        inputmode="decimal"
        autocomplete="off"
        [id]="fieldId()"
        [required]="required()"
        [value]="value()"
        [errorStateMatcher]="matcher"
        [attr.aria-label]="m.t('common.amountField.accessibleName', { label: m.t(label()), currency: currency() })"
        (input)="onInput($event)"
        (blur)="touched.set(true)"
      />
      @if (showError()) {
        <mat-error>{{ error() }}</mat-error>
      } @else if (helper(); as helper) {
        <mat-hint>{{ helper }}</mat-hint>
      }
    </mat-form-field>
  `,
  styles: `
    :host {
      display: block;
    }

    .py-amount-field {
      width: 100%;
    }

    .py-amount-field input,
    .py-amount-field__currency {
      font-variant-numeric: var(--py-numeric, tabular-nums);
    }
  `,
})
export class AmountFieldComponent {
  protected readonly m = inject(MessageService);
  private readonly reference = inject(ReferenceStore);

  /** The amount as typed (a decimal string, never a number), two-way bound by the dialog. */
  readonly value = model('');
  /** The claim's currency (ISO code). */
  readonly currency = input.required<string>();
  /** The visible label's key (for example the dialog's "New total" key). */
  readonly label = input.required<MessageKey>();
  readonly required = input(true);
  /** Set by the dialog after a submit attempt, so errors show without the field being left. */
  readonly submitted = input(false);
  /** The input's id, for the dialog's error summary links. */
  readonly fieldId = input(`py-amount-field-${nextId++}`);

  protected readonly touched = signal(false);
  private readonly control = viewChild.required<ElementRef<HTMLInputElement>>('control');

  private readonly minorUnits = computed(() => this.reference.minorUnits(this.currency()));

  /** True when the amount has the server's format and no more decimals than the minor units. */
  readonly valid = computed(() => {
    const value = this.value();
    if (value === '' && !this.required()) return true;
    const minorUnits = this.minorUnits();
    if (minorUnits === undefined || !AMOUNT_PATTERN.test(value)) return false;
    const point = value.indexOf('.');
    return point < 0 || value.length - point - 1 <= minorUnits;
  });

  /** The format-check message, or `null` when the amount is acceptable or the minor units are not known yet. */
  readonly error = computed<string | null>(() => {
    const minorUnits = this.minorUnits();
    if (minorUnits === undefined || this.valid()) return null;
    return this.m.t('mirror.AMOUNT_INVALID.Detail', { currency: this.currency(), minorUnits });
  });

  protected readonly showError = computed(() => this.error() !== null && (this.touched() || this.submitted()));

  protected readonly helper = computed<string | null>(() => {
    const minorUnits = this.minorUnits();
    return minorUnits === undefined ? null : this.m.t('common.amountField.helper', { minorUnits });
  });

  protected readonly matcher: ErrorStateMatcher = { isErrorState: () => this.showError() };

  private readonly matInput = viewChild.required(MatInput);

  constructor() {
    // Without a forms control MatInput never re-reads its matcher by itself, so it is asked here
    // whenever the error state changes (outline, aria-invalid and mat-error follow it).
    effect(() => {
      this.showError();
      this.matInput().updateErrorState();
    });
  }

  /** Moves focus to the input (error summary link). */
  focus(): void {
    this.control().nativeElement.focus();
  }

  protected onInput(event: Event): void {
    const input = event.target as HTMLInputElement;
    const kept = amountCharacters(input.value);
    if (kept !== input.value) input.value = kept;
    this.value.set(kept);
  }
}
