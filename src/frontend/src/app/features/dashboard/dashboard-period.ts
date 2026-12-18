/**
 * The Period filter of the Manager dashboard (ui-spec S-10, §7.1; AC-65.1, H46, H48): the claim's REPORTED
 * date range. The presets are calendar months of the business date (UTC calendar date, FR-123); the
 * default is the current month.
 */

export type PeriodPresetId = 'thisMonth' | 'lastMonth' | 'last3Months' | 'thisYear';

export interface PeriodRange {
  /** First day, `YYYY-MM-DD`. */
  readonly from: string;
  /** Last day, `YYYY-MM-DD`. */
  readonly to: string;
}

export const PERIOD_PRESET_IDS: readonly PeriodPresetId[] = ['thisMonth', 'lastMonth', 'last3Months', 'thisYear'];

const pad = (n: number): string => String(n).padStart(2, '0');
const lastDayOf = (year: number, month: number): number => new Date(Date.UTC(year, month, 0)).getUTCDate();
const dayString = (year: number, month: number, day: number): string => `${year}-${pad(month)}-${pad(day)}`;

/** The first and last day of the month `offset` months before the month of `businessToday`. */
function monthRange(year: number, month: number, offset: number): PeriodRange {
  const index = year * 12 + (month - 1) - offset;
  const y = Math.floor(index / 12);
  const m = (index % 12) + 1;
  return { from: dayString(y, m, 1), to: dayString(y, m, lastDayOf(y, m)) };
}

/** The range of a preset for the business date `businessToday` (`YYYY-MM-DD`). */
export function periodRange(id: PeriodPresetId, businessToday: string): PeriodRange {
  const year = Number(businessToday.slice(0, 4));
  const month = Number(businessToday.slice(5, 7));
  switch (id) {
    case 'thisMonth':
      return monthRange(year, month, 0);
    case 'lastMonth':
      return monthRange(year, month, 1);
    case 'last3Months':
      return { from: monthRange(year, month, 2).from, to: monthRange(year, month, 0).to };
    case 'thisYear':
      return { from: dayString(year, 1, 1), to: dayString(year, 12, 31) };
  }
}
