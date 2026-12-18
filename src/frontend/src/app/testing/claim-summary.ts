import { ClaimSummary, CostTypeFigures, Money } from '../core/models/api.models';

const GBP = (amount: string): Money => ({ amount, currency: 'GBP' });

const figures = (reserve: string, paid: string): CostTypeFigures => ({
  reserve: GBP(reserve), paid: GBP(paid), waiting: GBP('0.00'), outstanding: GBP('0.00'),
  availableToPay: GBP('0.00'), incurred: GBP(reserve), floor: GBP('0.00'),
});

/** E11 fixture typed by `api.models.ts` (H55 members included; T9.11 does not wait for T5.02a). */
export function claimSummary(overrides: Partial<ClaimSummary> = {}): ClaimSummary {
  return {
    claimNumber: 'UK-MOT-000123', version: 7, businessToday: '2026-12-15', status: 'Approved', outcome: null,
    closure: null, assignee: { id: 'a-1', displayName: 'Adjuster A' }, followUpDate: '2026-12-20', reopenCount: 0,
    reportedAt: '2026-12-05T09:14:00Z', ageDays: 10,
    loss: { description: 'Rear-end collision at junction', dateOfLoss: '2026-12-03', location: 'Leeds' },
    policy: {
      policyNumber: 'MOT-UK-778812', line: 'Motor', market: 'UK', currency: 'GBP', inceptionDate: '2026-01-01',
      expiryDate: '2026-12-31', cancellationDate: null, excess: GBP('500.00'), remainingExcess: GBP('0.00'),
      sumInsured: null, policyholderName: 'Jane Doe',
    },
    claimant: { id: '6f1c2a9e-3b4d-4e5f-8a7b-0c1d2e3f4a5b', name: 'Jane Doe', phone: '+44 7700 900123', email: 'jane.doe@example.test', address: '12 Elm Row, Leeds LS1 4XX' },
    riskObject: { kind: 'Vehicle', registration: 'AB12 CDE', make: 'Ford', model: 'Focus', address: null },
    financials: { indemnity: figures('3500.00', '1800.00'), expense: figures('500.00', '250.00'), total: figures('4000.00', '2050.00') },
    sectionCounts: { payments: 5, documents: 3, messages: 3, fileNotes: 2, letters: 1 },
    flags: ['CoverageAlert', 'ReplyOwed'], coverageAlert: false, coverageOverridden: false, excessNotYetDeducted: null, surveyorAdvisory: false,
    allowedActions: ['BackToAssessment', 'CloseSettled', 'SetReserve', 'AddFileNote'], releaseOnClose: [], payments: [],
    lastChange: null,
    ...overrides,
  };
}
