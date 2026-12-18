import { periodRange } from './dashboard-period';

describe('dashboard period presets (AC-65.1)', () => {
  it('this month is the whole calendar month of the business date', () => {
    expect(periodRange('thisMonth', '2026-12-15')).toEqual({ from: '2026-12-01', to: '2026-12-31' });
    expect(periodRange('thisMonth', '2028-02-10')).toEqual({ from: '2028-02-01', to: '2028-02-29' });
  });

  it('last month crosses the year start', () => {
    expect(periodRange('lastMonth', '2026-01-05')).toEqual({ from: '2025-12-01', to: '2025-12-31' });
  });

  it('last 3 months runs from the first day two months back to the end of this month', () => {
    expect(periodRange('last3Months', '2026-02-20')).toEqual({ from: '2025-12-01', to: '2026-02-28' });
  });

  it('this year is 1 Jan to 31 Dec', () => {
    expect(periodRange('thisYear', '2026-12-15')).toEqual({ from: '2026-01-01', to: '2026-12-31' });
  });
});
