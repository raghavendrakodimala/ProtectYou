import { Pipe, PipeTransform, inject } from '@angular/core';
import { MessageService } from '../i18n/message.service';

/**
 * Date and time formatting (design: Angular "Formatting (no arithmetic)"; HLD-6.5, FR-122, FR-123;
 * ui-spec §8.5).
 *
 * - Calendar dates (`DateOnly`, `YYYY-MM-DD` on the wire) are formatted as `14 Dec 2026` by splitting
 *   the ISO string: no `Date` object is made, so no time zone can shift the day.
 * - Instants (ISO 8601 with `Z`) are read with `Intl.DateTimeFormat('en-GB', { timeZone: 'UTC' })`
 *   and shown in UTC with the label from `format.utc`, never in the browser's zone.
 *
 * Month abbreviations are part of the fixed date format, like the server's invariant `d MMM yyyy`
 * (LLD-2.11 "Values by kind"), so they do not follow the page language (HLD-6.15: the culture changes
 * text, never formats). They are written here because ICU's `en-GB` data gives `Sept`, not `Sep`.
 */
const MONTH_ABBREVIATIONS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'] as const;

const CALENDAR_DATE = /^(\d{4})-(\d{2})-(\d{2})$/;

/** `2026-12-14` → `14 Dec 2026` (day without a leading zero, as the server's `d MMM yyyy`). */
export function formatCalendarDate(isoDate: string): string {
  const match = CALENDAR_DATE.exec(isoDate);
  const month = match ? MONTH_ABBREVIATIONS[Number(match[2]) - 1] : undefined;
  if (!match || !month) {
    throw new RangeError(`formatCalendarDate: expected YYYY-MM-DD, got "${isoDate}"`); // text-ok: developer error for a malformed wire value, never shown to users
  }
  return `${Number(match[3])} ${month} ${match[1]}`;
}

/** The UTC calendar date and 24-hour time of an instant, read with an explicit locale and zone. */
const UTC_PARTS = new Intl.DateTimeFormat('en-GB', {
  timeZone: 'UTC',
  year: 'numeric',
  month: '2-digit',
  day: '2-digit',
  hour: '2-digit',
  minute: '2-digit',
  hourCycle: 'h23',
});

interface UtcParts {
  readonly isoDate: string;
  readonly time: string;
}

function utcParts(instant: string): UtcParts {
  const parts = new Map(UTC_PARTS.formatToParts(new Date(instant)).map((p) => [p.type, p.value]));
  return {
    isoDate: `${parts.get('year')}-${parts.get('month')}-${parts.get('day')}`,
    time: `${parts.get('hour')}:${parts.get('minute')}`,
  };
}

/** `2026-12-15T10:15:00Z` → `10:15 UTC`; `utcLabel` is `MessageService.t('format.utc')`. */
export function formatUtcTime(instant: string, utcLabel: string): string {
  return `${utcParts(instant).time} ${utcLabel}`;
}

/** `2026-12-15T10:15:00Z` → `15 Dec 2026, 10:15 UTC`; `utcLabel` is `MessageService.t('format.utc')`. */
export function formatUtcDateTime(instant: string, utcLabel: string): string {
  const { isoDate, time } = utcParts(instant);
  return `${formatCalendarDate(isoDate)}, ${time} ${utcLabel}`;
}

/** `{{ claim.dateOfLoss | calendarDate }}` → `30 Nov 2026`. */
@Pipe({ name: 'calendarDate' })
export class CalendarDatePipe implements PipeTransform {
  transform(isoDate: string): string {
    return formatCalendarDate(isoDate);
  }
}

/**
 * `{{ changedAt | utcTime }}` → `10:15 UTC`. Not pure: the label is read from `MessageService` on each
 * run, so it follows a change of page language while the format stays the same.
 */
@Pipe({ name: 'utcTime', pure: false })
export class UtcTimePipe implements PipeTransform {
  private readonly m = inject(MessageService);

  transform(instant: string): string {
    return formatUtcTime(instant, this.m.t('format.utc'));
  }
}

/** `{{ reportedAt | utcDateTime }}` → `15 Dec 2026, 10:15 UTC`. Not pure, for the same reason as `utcTime`. */
@Pipe({ name: 'utcDateTime', pure: false })
export class UtcDateTimePipe implements PipeTransform {
  private readonly m = inject(MessageService);

  transform(instant: string): string {
    return formatUtcDateTime(instant, this.m.t('format.utc'));
  }
}
