import { Dashboard } from '../core/models/api.models';

const gbp = (amount: string) => ({ amount, currency: 'GBP' });
const inr = (amount: string) => ({ amount, currency: 'INR' });

/** An E41 answer typed by `api.models.ts` (spec fixtures only): the reopen and money figures of ui-spec §7.3. */
export const DASHBOARD: Dashboard = {
  asOf: '2026-12-15T10:42:00Z',
  filters: { market: null, line: null, adjuster: null, periodFrom: '2026-12-01', periodTo: '2026-12-31' },
  workload: {
    openTotal: 10,
    openByStatus: [
      { status: 'Lodged', count: 3 }, { status: 'InAssessment', count: 3 },
      { status: 'AwaitingInformation', count: 1 }, { status: 'Approved', count: 3 },
    ],
    unassignedLodged: 3,
    flagCounts: [
      { flag: 'FollowUpOverdue', count: 2 }, { flag: 'ReplyOwed', count: 1 }, { flag: 'PickUpOverdue', count: 2 },
      { flag: 'CoverageAlert', count: 3 }, { flag: 'NoReserveSet', count: 1 }, { flag: 'NoFollowUpDate', count: 2 },
      { flag: 'PaymentNeedsAction', count: 1 },
    ],
    perAdjuster: [
      { adjuster: { id: 'adj-a', displayName: 'Adjuster A' }, open: 5, flagged: 5 }, // text-ok: spec fixture name
      { adjuster: { id: 'adj-b', displayName: 'Adjuster B' }, open: 2, flagged: 2 }, // text-ok: spec fixture name
    ],
  },
  ageing: {
    buckets: [
      { fromDays: 0, toDays: 7, count: 5 }, { fromDays: 8, toDays: 30, count: 3 },
      { fromDays: 31, toDays: 90, count: 1 }, { fromDays: 91, toDays: null, count: 1 },
    ],
    oldest: { claimNumber: 'AU-PRP-000099', ageDays: 91 },
  },
  serviceLevels: {
    pickUpWithin48h: { numerator: 3, denominator: 4, ratePercent: 75, usesPeriod: true },
    pastPickUpDeadline: 2,
    followUpsOverdue: 2,
    inOpenBeyondSettlementDays: { count: 0, settlementDays: 30 },
  },
  quality: {
    reopenRate: { numerator: 2, denominator: 10, ratePercent: 20, usesPeriod: true },
    reopens: [
      { claimNumber: 'UK-MOT-000101', reopenedAt: '2026-12-12T09:30:00Z', reason: 'Late invoice from Kestrel Surveys received after settlement' }, // text-ok: spec fixture, the typed reason of a reopen
      { claimNumber: 'UK-MOT-000124', reopenedAt: '2026-12-08T11:00:00Z', reason: 'Closed in error as Withdrawn; it is a duplicate of UK-MOT-000123' }, // text-ok: spec fixture, the typed reason of a reopen
    ],
    reopenTotal: 2,
    outcomeMix: { settled: 5, declined: 2, withdrawn: 1, duplicate: 1, usesPeriod: true },
    averageDaysToClose: { days: 15, count: 2, usesPeriod: true },
  },
  money: [
    {
      currency: 'GBP',
      outstanding: gbp('5400.00'), paid: gbp('1000.00'), incurred: gbp('6400.00'),
      lines: [
        { market: 'UK', line: 'Motor', costType: 'Indemnity', outstanding: gbp('5000.00'), paid: gbp('1000.00'), incurred: gbp('6000.00') },
        { market: 'UK', line: 'Motor', costType: 'Expense', outstanding: gbp('400.00'), paid: gbp('0.00'), incurred: gbp('400.00') },
      ],
      lineTotals: [{ market: 'UK', line: 'Motor', outstanding: gbp('5400.00'), paid: gbp('1000.00'), incurred: gbp('6400.00') }],
      waitingCount: 2, waitingAmount: gbp('1050.00'), failed: { count: 1, usesPeriod: true },
    },
    {
      currency: 'INR',
      outstanding: inr('135000.00'), paid: inr('30000.00'), incurred: inr('165000.00'),
      lines: [
        { market: 'IN', line: 'Motor', costType: 'Indemnity', outstanding: inr('135000.00'), paid: inr('30000.00'), incurred: inr('165000.00') },
      ],
      lineTotals: [{ market: 'IN', line: 'Motor', outstanding: inr('135000.00'), paid: inr('30000.00'), incurred: inr('165000.00') }],
      waitingCount: 0, waitingAmount: inr('0.00'), failed: { count: 1, usesPeriod: true },
    },
    { currency: 'USD', outstanding: { amount: '0.00', currency: 'USD' }, paid: { amount: '0.00', currency: 'USD' },
      incurred: { amount: '0.00', currency: 'USD' }, lines: [], lineTotals: [], waitingCount: 0, waitingAmount: { amount: '0.00', currency: 'USD' }, failed: { count: 0, usesPeriod: true } },
  ],
};
