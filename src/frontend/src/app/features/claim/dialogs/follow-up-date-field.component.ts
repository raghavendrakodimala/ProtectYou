import {
  ChangeDetectionStrategy, Component, ElementRef, computed, effect, inject, input, model, signal, viewChild,
} from '@angular/core';
import { DateAdapter, ErrorStateMatcher, MAT_DATE_FORMATS } from '@angular/material/core';
import { MatDatepickerIntl, MatDatepickerModule } from '@angular/material/datepicker';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInput, MatInputModule } from '@angular/material/input';
import { formatCalendarDate } from '../../../core/format/date.pipes';
import { MessageService } from '../../../core/i18n/message.service';
import {
  CALENDAR_DATE_FORMATS, CalendarDateAdapter, MessageDatepickerIntl, fromIsoDate, toIsoDate,
} from '../../../shared/date-field/calendar-date-adapter';

let nextDateFieldId = 0;

/**
 * Follow-up date (D-02, D-18; ui-spec §9.7 "Dates", AC-17.2, AC-17.3, EC-30, AC-62.3). Moved here from
 * `ask-for-information-dialog.component.ts` by T9.14a (code audit T9.14 item 3; claim-specific keys).
 *
 * - `mat-datepicker`, typed or picked, shown as "22 Dec 2026"; the minimum is the business today from
 *   the server (`minDate`, a calendar date), never the browser's date. Helper "Today or later (today
 *   is {date}, UTC)".
 * - Format checks, worded as the server's English of record: empty (or not a date) →
 *   `mirror.VALIDATION_FAILED.Field.followUpDate.Required`; before `minDate` →
 *   `mirror.FOLLOW_UP_DATE_IN_PAST.Detail`. They replace the helper after the user leaves the field or
 *   once `submitted` is set. The server repeats both checks.
 * - `value` is the calendar date `YYYY-MM-DD` or `null`; `valid`, `error` and `focus()` serve the
 *   dialog's submit and error summary.
 */
@Component({
  selector: 'app-follow-up-date-field',
  standalone: true,
  imports: [MatDatepickerModule, MatFormFieldModule, MatInputModule],
  providers: [
    { provide: DateAdapter, useClass: CalendarDateAdapter },
    { provide: MAT_DATE_FORMATS, useValue: CALENDAR_DATE_FORMATS },
    { provide: MatDatepickerIntl, useClass: MessageDatepickerIntl },
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-form-field appearance="outline" class="py-follow-up-date">
      <mat-label>{{ m.t('claim.dialogs.followUpDate.label') }}</mat-label>
      <input
        #control
        matInput
        required
        autocomplete="off"
        [id]="fieldId()"
        [matDatepicker]="picker"
        [min]="min()"
        [value]="date()"
        [errorStateMatcher]="matcher"
        (dateInput)="pick($event.value)"
        (dateChange)="pick($event.value)"
        (blur)="touched.set(true)"
      />
      <mat-datepicker-toggle matIconSuffix [for]="picker" />
      <mat-datepicker #picker />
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

    .py-follow-up-date {
      width: 100%;
    }
  `,
})
export class FollowUpDateFieldComponent {
  protected readonly m = inject(MessageService);

  /** The chosen calendar date (`YYYY-MM-DD`), or `null`; two-way bound by the dialog. */
  readonly value = model<string | null>(null);
  /** The business today from the server (`YYYY-MM-DD`): the earliest allowed date. */
  readonly minDate = input.required<string>();
  /** Set by the dialog after a submit attempt, so errors show without the field being left. */
  readonly submitted = input(false);
  /** The input's id, for the dialog's error summary links. */
  readonly fieldId = input(`py-follow-up-date-${nextDateFieldId++}`);

  protected readonly touched = signal(false);
  private readonly control = viewChild.required<ElementRef<HTMLInputElement>>('control');
  private readonly matInput = viewChild.required(MatInput);

  protected readonly min = computed(() => fromIsoDate(this.minDate()));
  protected readonly date = computed(() => {
    const value = this.value();
    return value === null ? null : fromIsoDate(value);
  });

  /** The format-check message, or `null` when the date is acceptable. */
  readonly error = computed<string | null>(() => {
    const value = this.value();
    if (value === null) return this.m.t('mirror.VALIDATION_FAILED.Field.followUpDate.Required');
    return value < this.minDate() ? this.m.t('mirror.FOLLOW_UP_DATE_IN_PAST.Detail') : null;
  });

  readonly valid = computed(() => this.error() === null);

  protected readonly showError = computed(() => this.error() !== null && (this.touched() || this.submitted()));

  protected readonly helper = computed(() =>
    this.m.t('claim.dialogs.followUpDate.helper', { date: formatCalendarDate(this.minDate()) }));

  /** Material shows the error state (outline, `aria-invalid`, `mat-error`) exactly when `showError` is true. */
  protected readonly matcher: ErrorStateMatcher = { isErrorState: () => this.showError() };

  constructor() {
    // Without a forms control MatInput never re-reads its matcher by itself (as `ReasonFieldComponent`).
    effect(() => {
      this.showError();
      this.matInput().updateErrorState();
    });
  }

  /** Moves focus to the input (error summary link). */
  focus(): void {
    this.control().nativeElement.focus();
  }

  protected pick(date: Date | null): void {
    this.value.set(date === null ? null : toIsoDate(date));
  }
}
