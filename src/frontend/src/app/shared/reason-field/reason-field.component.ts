import {
  ChangeDetectionStrategy, Component, ElementRef, computed, effect, inject, input, model, signal, viewChild,
} from '@angular/core';
import { ErrorStateMatcher } from '@angular/material/core';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInput, MatInputModule } from '@angular/material/input';
import { MessageKey } from '../../core/i18n/message-key';
import { MessageService } from '../../core/i18n/message.service';
import { LengthRule } from '../../core/models/api.models';
import { ReferenceStore } from '../../core/reference/reference.store';

/** Which configured length rule of E03 a text field follows. */
export type TextRule = 'reason' | 'noteText' | 'messageText';

let nextId = 0;

/**
 * Reason, note or message text (design: Angular "Components" `ReasonFieldComponent`, "Screen text"
 * mirrors table; ui-spec §9.7, D-02; US-27, INV-36, INV-37, FR-39).
 *
 * - The length limits come from `ReferenceStore` (`reason`, `noteText` or `messageText` of E03); none
 *   is written in the SPA. The length is counted as the server counts it (UTF-16 code units, no
 *   trimming).
 * - Visible label (the host's key), required marker from Material, helper "{min}–{max} characters"
 *   and the counter "n / max" linked to the field; the counter is announced politely only from 90% of
 *   the limit (§9.3).
 * - The format-check message is the server's English of record: `mirror.REASON_LENGTH_INVALID.Detail`
 *   for a reason, `mirror.TEXT_LENGTH_INVALID.Detail` for a note or message. It replaces the helper
 *   after the user leaves the field or once `submitted` is set, never while typing the first
 *   characters. The server repeats the check.
 * - `valid` and `error` are read by the dialog for its submit and error summary; `focus()` serves the
 *   summary's links. Until E03 has loaded the field is not valid and shows no message.
 */
@Component({
  selector: 'app-reason-field',
  standalone: true,
  imports: [MatFormFieldModule, MatInputModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-form-field appearance="outline" class="py-reason-field">
      <mat-label>{{ m.t(label()) }}</mat-label>
      <textarea
        #control
        matInput
        [id]="fieldId()"
        [rows]="rows()"
        [required]="required()"
        [value]="value()"
        [errorStateMatcher]="matcher"
        (input)="value.set(valueOf($event))"
        (blur)="touched.set(true)"
      ></textarea>
      @if (showError()) {
        <mat-error>{{ error() }}</mat-error>
      } @else if (helper(); as helper) {
        <mat-hint>{{ helper }}</mat-hint>
      }
      @if (counter(); as counter) {
        <mat-hint align="end" class="py-reason-field__counter">{{ counter }}</mat-hint>
      }
    </mat-form-field>
    <span class="py-reason-field__live" aria-live="polite">{{ nearLimit() ? counter() : '' }}</span>
  `,
  styles: `
    :host {
      display: block;
    }

    .py-reason-field {
      width: 100%;
    }

    .py-reason-field__live {
      position: absolute;
      width: 1px;
      height: 1px;
      margin: -1px;
      padding: 0;
      overflow: hidden;
      clip-path: inset(50%);
      white-space: nowrap;
      border: 0;
    }
  `,
})
export class ReasonFieldComponent {
  protected readonly m = inject(MessageService);
  private readonly reference = inject(ReferenceStore);

  /** The text, two-way bound by the dialog. */
  readonly value = model('');
  /** The visible label's key (for example the dialog's "Reason" key). */
  readonly label = input.required<MessageKey>();
  /** The E03 length rule this field follows. */
  readonly rule = input<TextRule>('reason');
  /** Overrides the length message (a `mirror.*.Detail` key with `{min}` and `{max}`), e.g. for D-21 Reject. */
  readonly errorKey = input<MessageKey | null>(null);
  /** Whether the field must be filled (a required reason is never empty: its minimum applies). */
  readonly required = input(true);
  /** Set by the dialog after a submit attempt, so errors show without the field being left. */
  readonly submitted = input(false);
  readonly rows = input(3);
  /** The textarea's id, for the dialog's error summary links. */
  readonly fieldId = input(`py-reason-field-${nextId++}`);

  protected readonly touched = signal(false);
  private readonly control = viewChild.required<ElementRef<HTMLTextAreaElement>>('control');

  private readonly lengthRule = computed<LengthRule | undefined>(() => {
    switch (this.rule()) {
      case 'reason':
        return this.reference.reasonRule();
      case 'noteText':
        return this.reference.noteTextRule();
      case 'messageText':
        return this.reference.messageTextRule();
    }
  });

  /** True when the text is inside the configured rule (or empty and not required). */
  readonly valid = computed(() => {
    const rule = this.lengthRule();
    const length = this.value().length;
    if (length === 0 && !this.required()) return true;
    return rule !== undefined && length >= rule.min && length <= rule.max;
  });

  /** The format-check message, or `null` when the text is acceptable or the rule is not known yet. */
  readonly error = computed<string | null>(() => {
    const rule = this.lengthRule();
    if (rule === undefined || this.valid()) return null;
    const limits = { min: rule.min, max: rule.max };
    const override = this.errorKey();
    if (override !== null) return this.m.t(override, limits);
    return this.rule() === 'reason'
      ? this.m.t('mirror.REASON_LENGTH_INVALID.Detail', limits)
      : this.m.t('mirror.TEXT_LENGTH_INVALID.Detail', limits);
  });

  protected readonly showError = computed(() => this.error() !== null && (this.touched() || this.submitted()));

  protected readonly helper = computed<string | null>(() => {
    const rule = this.lengthRule();
    return rule === undefined ? null : this.m.t('common.reasonField.helper', { min: rule.min, max: rule.max });
  });

  protected readonly counter = computed<string | null>(() => {
    const rule = this.lengthRule();
    return rule === undefined ? null : this.m.t('common.reasonField.counter', { count: this.value().length, max: rule.max });
  });

  protected readonly nearLimit = computed(() => {
    const rule = this.lengthRule();
    return rule !== undefined && this.value().length * 10 >= rule.max * 9;
  });

  /** Material shows the error state (red outline, `aria-invalid`, `mat-error`) exactly when `showError` is true. */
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

  /** Moves focus to the textarea (error summary link). */
  focus(): void {
    this.control().nativeElement.focus();
  }

  protected valueOf(event: Event): string {
    return (event.target as HTMLTextAreaElement).value;
  }
}
