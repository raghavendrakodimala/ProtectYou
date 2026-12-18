import { TestBed } from '@angular/core/testing';
import en from '../../core/i18n/messages/en.json';
import { CalendarDateAdapter, MessageDatepickerIntl, fromIsoDate, toIsoDate } from './calendar-date-adapter';

// Moved from ask-for-information-dialog.component.spec.ts with the code (T9.14a).
describe('calendar date field helpers', () => {
  it('converts calendar dates without a time zone shift', () => {
    expect(toIsoDate(fromIsoDate('2026-09-01'))).toBe('2026-09-01');
    expect(toIsoDate(new Date(2027, 0, 5))).toBe('2027-01-05');
  });

  it('CalendarDateAdapter reads "22 Dec 2026" and YYYY-MM-DD and rejects a day that does not exist', () => {
    const adapter = TestBed.runInInjectionContext(() => new CalendarDateAdapter());
    expect(toIsoDate(adapter.parse('22 Dec 2026') as Date)).toBe('2026-12-22');
    expect(toIsoDate(adapter.parse('1 sep 2026') as Date)).toBe('2026-09-01');
    expect(toIsoDate(adapter.parse('2026-12-22') as Date)).toBe('2026-12-22');
    expect(adapter.isValid(adapter.parse('31 Feb 2026') as Date)).toBe(false);
    expect(adapter.parse('')).toBeNull();
  });

  it('MessageDatepickerIntl takes the datepicker texts from the catalogue', () => {
    const intl = TestBed.runInInjectionContext(() => new MessageDatepickerIntl());
    expect(intl.openCalendarLabel).toBe(en.common.datepicker.openCalendar);
    expect(intl.prevMonthLabel).toBe(en.common.datepicker.previousMonth);
  });
});
