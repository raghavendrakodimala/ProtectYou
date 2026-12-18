import { Injectable, inject } from '@angular/core';
import { MatDateFormats, NativeDateAdapter } from '@angular/material/core';
import { MatDatepickerIntl } from '@angular/material/datepicker';
import { formatCalendarDate } from '../../core/format/date.pipes';
import { MessageService } from '../../core/i18n/message.service';

/*
 * The calendar date field parts (code audit T9.14 item 3; moved here by T9.14a from
 * `ask-for-information-dialog.component.ts`): the date adapter, its formats, the wire conversions and
 * the datepicker texts.
 */

/** The display format of a date field: the app's calendar date, "22 Dec 2026" (ui-spec §8.5). */
const CALENDAR_DATE_INPUT = { calendarDate: true } as const;

/** The `MAT_DATE_FORMATS` of a calendar date field (used with `CalendarDateAdapter`). */
export const CALENDAR_DATE_FORMATS: MatDateFormats = {
  parse: { dateInput: null },
  display: {
    dateInput: CALENDAR_DATE_INPUT,
    monthYearLabel: { year: 'numeric', month: 'short' },
    dateA11yLabel: { year: 'numeric', month: 'long', day: 'numeric' },
    monthYearA11yLabel: { year: 'numeric', month: 'long' },
  },
};

const MONTHS = ['jan', 'feb', 'mar', 'apr', 'may', 'jun', 'jul', 'aug', 'sep', 'oct', 'nov', 'dec'] as const;
const TYPED_DATE = /^\s*(\d{1,2})\s+([A-Za-z]{3,})\s+(\d{4})\s*$/;
const ISO_DATE = /^\s*(\d{4})-(\d{2})-(\d{2})\s*$/;

/** A picker date (local midnight) as the wire's calendar date `YYYY-MM-DD`; no time zone is applied. */
export function toIsoDate(date: Date): string {
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
}

/** A calendar date `YYYY-MM-DD` as the picker's local-midnight `Date`. */
export function fromIsoDate(isoDate: string): Date {
  const [year, month, day] = isoDate.split('-').map(Number);
  return new Date(year, month - 1, day);
}

/**
 * The picker's date adapter: the field shows and reads the app's calendar date ("22 Dec 2026",
 * `formatCalendarDate`, never the browser's locale format) and also accepts `YYYY-MM-DD`. Both are
 * read as calendar dates (local midnight), so no time zone moves the day. Anything else falls back to
 * the native parser; text that is not a date leaves the field empty.
 */
@Injectable()
export class CalendarDateAdapter extends NativeDateAdapter {
  override format(date: Date, displayFormat: object): string {
    return displayFormat === CALENDAR_DATE_INPUT ? formatCalendarDate(toIsoDate(date)) : super.format(date, displayFormat);
  }

  override parse(value: unknown, parseFormat?: unknown): Date | null {
    if (typeof value === 'string') {
      const typed = TYPED_DATE.exec(value);
      if (typed) {
        const month = MONTHS.indexOf(typed[2].slice(0, 3).toLowerCase() as (typeof MONTHS)[number]);
        return month < 0 ? this.invalid() : this.validOrInvalid(Number(typed[3]), month, Number(typed[1]));
      }
      const iso = ISO_DATE.exec(value);
      if (iso) return this.validOrInvalid(Number(iso[1]), Number(iso[2]) - 1, Number(iso[3]));
    }
    return super.parse(value, parseFormat);
  }

  /** The date, or an invalid date when the day does not exist (for example 31 Feb). */
  private validOrInvalid(year: number, month: number, day: number): Date {
    const date = new Date(year, month, day);
    return date.getFullYear() === year && date.getMonth() === month && date.getDate() === day ? date : this.invalid();
  }
}

/** The datepicker's own texts from the catalogue (H52), like `MessagePaginatorIntl` for the paginator. */
@Injectable()
export class MessageDatepickerIntl extends MatDatepickerIntl {
  constructor() {
    super();
    const m = inject(MessageService);
    this.calendarLabel = m.t('common.datepicker.calendar');
    this.openCalendarLabel = m.t('common.datepicker.openCalendar');
    this.closeCalendarLabel = m.t('common.datepicker.closeCalendar');
    this.prevMonthLabel = m.t('common.datepicker.previousMonth');
    this.nextMonthLabel = m.t('common.datepicker.nextMonth');
    this.prevYearLabel = m.t('common.datepicker.previousYear');
    this.nextYearLabel = m.t('common.datepicker.nextYear');
    this.prevMultiYearLabel = m.t('common.datepicker.previousYears');
    this.nextMultiYearLabel = m.t('common.datepicker.nextYears');
    this.switchToMonthViewLabel = m.t('common.datepicker.chooseDate');
    this.switchToMultiYearViewLabel = m.t('common.datepicker.chooseMonthAndYear');
  }
}
