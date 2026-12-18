import { TestBed } from '@angular/core/testing';
import { EN_CATALOGUE, SupportedLocale } from '../i18n/message-key';
import { CatalogueTree, MessageService } from '../i18n/message.service';
import {
  CalendarDatePipe,
  UtcDateTimePipe,
  UtcTimePipe,
  formatCalendarDate,
  formatUtcDateTime,
  formatUtcTime,
} from './date.pipes';

describe('formatCalendarDate', () => {
  it('formats a DateOnly as d MMM yyyy (AC-62.1, AC-62.4)', () => {
    expect(formatCalendarDate('2026-12-14')).toBe('14 Dec 2026');
    expect(formatCalendarDate('2026-11-30')).toBe('30 Nov 2026');
    expect(formatCalendarDate('2026-12-05')).toBe('5 Dec 2026');
    expect(formatCalendarDate('2026-01-01')).toBe('1 Jan 2026');
    expect(formatCalendarDate('2026-09-09')).toBe('9 Sep 2026');
  });

  it('uses no Date object for a calendar date', () => {
    vi.stubGlobal('Date', function NoDate() {
      throw new Error('Date used'); // text-ok: spec
    });
    try {
      expect(formatCalendarDate('2026-12-31')).toBe('31 Dec 2026');
    } finally {
      vi.unstubAllGlobals();
    }
  });

  it('rejects a value that is not YYYY-MM-DD', () => {
    expect(() => formatCalendarDate('2026-13-01')).toThrowError(RangeError);
    expect(() => formatCalendarDate('2026-12-14T00:00:00Z')).toThrowError(RangeError);
  });
});

describe('UTC instants', () => {
  it('formats the time in UTC with the label (AC-62.5, FR-123)', () => {
    expect(formatUtcTime('2026-12-15T10:15:00Z', 'UTC')).toBe('10:15 UTC');
    expect(formatUtcTime('2026-12-15T00:05:59.999Z', 'UTC')).toBe('00:05 UTC');
  });

  it('converts an offset instant to UTC, never the browser zone', () => {
    expect(formatUtcTime('2026-12-16T00:30:00+05:30', 'UTC')).toBe('19:00 UTC');
    expect(formatUtcDateTime('2026-12-16T00:30:00+05:30', 'UTC')).toBe('15 Dec 2026, 19:00 UTC');
  });

  it('formats date and time as d MMM yyyy, HH:mm with the label', () => {
    expect(formatUtcDateTime('2026-12-15T10:15:00Z', 'UTC')).toBe('15 Dec 2026, 10:15 UTC');
    expect(formatUtcDateTime('2026-09-05T23:59:00Z', 'UTC')).toBe('5 Sep 2026, 23:59 UTC');
  });
});

describe('date pipes', () => {
  let m: MessageService;

  beforeEach(() => {
    TestBed.configureTestingModule({});
    m = TestBed.inject(MessageService);
  });

  const run = <T>(factory: () => T): T => TestBed.runInInjectionContext(factory);

  it('take the "UTC" label from format.utc', () => {
    expect(EN_CATALOGUE.format.utc).toBe('UTC');
    expect(run(() => new UtcTimePipe()).transform('2026-12-15T10:15:00Z')).toBe('10:15 UTC');
    expect(run(() => new UtcDateTimePipe()).transform('2026-12-15T10:15:00Z')).toBe('15 Dec 2026, 10:15 UTC');
    expect(new CalendarDatePipe().transform('2026-12-14')).toBe('14 Dec 2026');
  });

  it('keep the format when the page language changes; only the label follows the catalogue', () => {
    const time = run(() => new UtcTimePipe());
    const dateTime = run(() => new UtcDateTimePipe());
    const date = new CalendarDatePipe();
    m['catalogues'].set({ en: EN_CATALOGUE, xx: { format: { utc: 'TUC' } } } as Partial<
      Record<SupportedLocale, CatalogueTree>
    >);
    m['currentLocale'].set('xx' as SupportedLocale);
    expect(time.transform('2026-12-15T10:15:00Z')).toBe('10:15 TUC');
    expect(dateTime.transform('2026-12-15T10:15:00Z')).toBe('15 Dec 2026, 10:15 TUC');
    expect(date.transform('2026-12-14')).toBe('14 Dec 2026');
  });
});
