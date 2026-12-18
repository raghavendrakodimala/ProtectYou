import { Component, inject } from '@angular/core';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { ClaimSummary, Money } from '../../../core/models/api.models';
import { ReferenceStore } from '../../../core/reference/reference.store';
import { ClaimStore } from '../claim.store';
import { SummarySectionComponent } from './summary-section.component';
import { claimSummary } from '../../../testing/claim-summary';
import { moneyStub } from '../../../testing/reference-stub';

const GBP = (amount: string): Money => ({ amount, currency: 'GBP' });

const REFERENCE = {
  ...moneyStub((currency: string) => (currency === 'GBP' ? 2 : undefined)),
  declineReasonLabel: (code: string) => code,
};

/** The page frame stand-in: provides the store the routed section reads. */
@Component({
  standalone: true,
  imports: [SummarySectionComponent],
  providers: [ClaimStore],
  template: '<app-summary-section />',
})
class Frame {
  readonly store = inject(ClaimStore);
}

describe('SummarySectionComponent (S-08a)', () => {
  beforeEach(() => TestBed.configureTestingModule({
    providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting(),
      { provide: ReferenceStore, useValue: REFERENCE }],
  }));

  const render = async (summary: ClaimSummary) => {
    const fixture = TestBed.createComponent(Frame);
    fixture.componentInstance.store.applyCommandResult(summary);
    await fixture.whenStable();
    return { root: fixture.nativeElement as HTMLElement, store: fixture.componentInstance.store };
  };
  const text = (el: Element | null) => el?.textContent?.replace(/\s+/g, ' ').trim();
  const alertLines = (root: HTMLElement) => [...root.querySelectorAll('.py-summary__coverage p')].map((p) => text(p));
  const pairs = (block: Element) => [...block.querySelectorAll('dt')].map((dt) => `${text(dt)}: ${text(dt.nextElementSibling)}`);

  it('shows FR-18 in full: loss event, policy, claimant (read-only) and risk object, and marks Summary opened', async () => {
    const { root, store } = await render(claimSummary({ policy: { ...claimSummary().policy, cancellationDate: '2026-12-01' } }));
    const [loss, policy, claimant, risk] = [...root.querySelectorAll('.py-summary__block')];
    expect(text(loss.querySelector('h2'))).toBe('Claim and loss event');
    expect(pairs(loss)).toEqual(['What: Rear-end collision at junction', 'Date of loss: 3 Dec 2026', 'Where: Leeds',
      'Reported: 5 Dec 2026, 09:14 UTC', 'Claim age: 10 days', 'Reopened: 0 times']);
    expect(text(policy.querySelector('h2'))).toBe('Policy (reference only)');
    expect(text(policy.querySelector('p'))).toBe('Line Motor · Market UK · Currency GBP');
    expect(pairs(policy)).toEqual(['Policy: MOT-UK-778812', 'Cover: 1 Jan 2026 – 31 Dec 2026', 'Cancellation: 1 Dec 2026',
      'Excess: GBP 500.00', 'Remaining excess: GBP 0.00', 'Sum insured: —not applicable', 'Policyholder: Jane Doe']);
    expect(pairs(claimant)).toEqual(['Phone: +44 7700 900123', 'Email: jane.doe@example.test', 'Address: 12 Elm Row, Leeds LS1 4XX']);
    expect(text(claimant.querySelector('.py-summary__note'))).toBe("Contact details can't be edited here.");
    expect(text(risk.querySelector('h2'))).toBe('Risk object (vehicle)');
    expect(pairs(risk)).toEqual(['Registration: AB12 CDE', 'Make and model: Ford Focus']);
    expect(text(root.querySelector('#py-summary-money'))).toBe('Money (GBP)');
    expect(root.querySelector('app-money-table')).not.toBeNull();
    expect(text(root.querySelector('.py-summary__financials'))).toBe('Open Financials ›');
    expect(root.querySelectorAll('input, textarea, select')).toHaveLength(0);
    expect(store.openedSections().has('summary')).toBe(true);
  });

  for (const [n, age, times] of [[1, '1 day', '1 time'], [2, '2 days', '2 times']] as const) {
    it(`shows claim age and Reopened in their plural forms for ${n} (design C2, ui-spec §9.8)`, async () => {
      const { root } = await render(claimSummary({ ageDays: n, reopenCount: n }));
      const loss = root.querySelector('.py-summary__block') as Element;
      expect(pairs(loss)).toContain(`Claim age: ${age}`);
      expect(pairs(loss)).toContain(`Reopened: ${times}`);
    });
  }

  it('shows a property risk object by its address', async () => {
    const { root } = await render(claimSummary({
      riskObject: { kind: 'Property', registration: null, make: null, model: null, address: '4 Mill Lane, York' },
    }));
    const risk = root.querySelectorAll('.py-summary__block')[3];
    expect(text(risk.querySelector('h2'))).toBe('Risk object (property)');
    expect(pairs(risk)).toEqual(['Address: 4 Mill Lane, York']);
  });

  describe('coverage alert (DOM-22, AC-31.2; A-T9.11 B2(b), B3; H55)', () => {
    it('is absent when the server raised none', async () => {
      const { root } = await render(claimSummary({ coverageAlert: false, allowedActions: ['Approve'] }));
      expect(root.querySelector('.py-summary__coverage')).toBeNull();
    });

    it('one fixed sentence with the dates, then "Approving needs an override reason." while Approve is allowed', async () => {
      const { root } = await render(claimSummary({ status: 'InAssessment', coverageAlert: true, allowedActions: ['Approve'] }));
      expect(text(root.querySelector('.py-summary__coverage h3'))).toBe('warning Coverage alert');
      expect(alertLines(root)).toEqual([
        'The date of loss, 3 Dec 2026, is outside the policy cover. Policy period: 1 Jan 2026 – 31 Dec 2026.',
        'Approving needs an override reason.',
      ]);
    });

    it('adds "Policy cancelled on {date}." only when the policy has a cancellation date', async () => {
      const policy = { ...claimSummary().policy, cancellationDate: '2026-12-01' };
      const { root } = await render(claimSummary({ coverageAlert: true, policy, allowedActions: [] }));
      expect(alertLines(root)).toEqual([
        'The date of loss, 3 Dec 2026, is outside the policy cover. Policy period: 1 Jan 2026 – 31 Dec 2026.',
        'Policy cancelled on 1 Dec 2026.',
      ]);
    });

    it('shows "Approved with override reason." only when coverageOverridden is true, never with the override-needed line', async () => {
      const { root } = await render(claimSummary({ coverageAlert: true, coverageOverridden: true, allowedActions: ['Approve'] }));
      expect(alertLines(root)).toEqual([
        'The date of loss, 3 Dec 2026, is outside the policy cover. Policy period: 1 Jan 2026 – 31 Dec 2026.',
        'Approved with override reason.',
      ]);
    });

    it('shows neither line when not overridden and Approve is not allowed', async () => {
      const { root } = await render(claimSummary({ coverageAlert: true, coverageOverridden: false, allowedActions: ['SetReserve'] }));
      expect(alertLines(root)).toHaveLength(1);
    });
  });

  it('a closed claim shows outcome, close reason and final paid at the top (FR-22, AC-11.3)', async () => {
    const { root } = await render(claimSummary({
      status: 'Closed', outcome: 'Withdrawn', allowedActions: ['Reopen'],
      closure: { outcome: 'Withdrawn', declineReason: null, customerExplanation: null, text: 'Claimant withdrew.',
        duplicateOfClaimNumber: null, closedAt: '2026-12-14T09:30:00Z' },
    }));
    expect(text(root.querySelector('.py-summary__closure'))).toBe('Closed · Withdrawn on 14 Dec 2026. Close reason: Claimant withdrew. ' +
      'Final paid: Indemnity GBP 1,800.00 · Expense GBP 250.00.');
  });

  it('an open claim has no closure block', async () => {
    const { root } = await render(claimSummary());
    expect(root.querySelector('.py-summary__closure')).toBeNull();
  });
});
