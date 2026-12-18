import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Money, PaymentSummary } from '../../../core/models/api.models';
import { ReferenceStore } from '../../../core/reference/reference.store';
import { TransferCardAction, TransferCardComponent } from './transfer-card.component';
import { moneyStub } from '../../../testing/reference-stub';

const GBP = (amount: string): Money => ({ amount, currency: 'GBP' });

const payment = (overrides: Partial<PaymentSummary> = {}): PaymentSummary => ({
  paymentNumber: 4, costType: 'Indemnity', payeeType: 'Repairer', payeeId: 'r-1', payeeName: 'Northside Motors',
  payeeMaskedLabel: 'Account ****1234, synthetic', expenseLabel: null, gross: GBP('800.00'),
  excessApplied: GBP('0.00'), net: GBP('800.00'), status: 'Requested', awaitingApproval: false, requestedAt: '2026-12-15T09:30:00Z',
  confirmedAt: null, reference: null, retryOfPaymentNumber: null, retriedByPaymentNumber: null,
  allowedActions: ['Send', 'SimulateBankRejection'], retryUnavailableReason: null, ...overrides,
});

/** The ui-spec S-09 card #5: Expense to a vendor, retry of #2. */
const KESTREL = payment({
  paymentNumber: 5, costType: 'Expense', payeeType: 'Vendor', payeeName: 'Kestrel Surveys', expenseLabel: 'Surveyor',
  payeeMaskedLabel: 'Account ****8841, synthetic', gross: GBP('250.00'), net: GBP('250.00'), retryOfPaymentNumber: 2,
});

@Component({
  standalone: true,
  imports: [TransferCardComponent],
  template: '<app-transfer-card [payment]="payment()" [readOnly]="readOnly()" (action)="actions.push($event)" />',
})
class Host {
  readonly payment = signal(payment());
  readonly readOnly = signal(false);
  readonly actions: TransferCardAction[] = [];
}

describe('TransferCardComponent (S-09 card)', () => {
  const setUp = (value: PaymentSummary, readOnly = false) => {
    TestBed.configureTestingModule({
      providers: [{ provide: ReferenceStore, useValue: { ...moneyStub((c: string) => (c === 'GBP' ? 2 : undefined)) } }],
    });
    const fixture = TestBed.createComponent(Host);
    fixture.componentInstance.payment.set(value);
    fixture.componentInstance.readOnly.set(readOnly);
    fixture.detectChanges();
    return { fixture, host: fixture.componentInstance, root: fixture.nativeElement as HTMLElement };
  };
  const text = (el: Element | null | undefined) => el?.textContent?.replace(/\s+/g, ' ').trim();

  it('shows title, chip, payee "{name} ({payee type})", the masked label as sent, the server figures and the requested time', () => {
    const { root } = setUp(payment());
    expect(text(root.querySelector('.py-transfer-card__title'))).toBe('Payment #4 · Indemnity');
    expect(text(root.querySelector('.py-chip__text'))).toBe('Requested');
    const facts = [...root.querySelectorAll('dt')].map((dt) => `${text(dt)}: ${text(dt.nextElementSibling)}`);
    expect(facts).toEqual([
      'Payee: Northside Motors (Repairer)',
      'Account: Account ****1234, synthetic',
      'Gross: GBP 800.00',
      'Excess applied: GBP 0.00',
      'Net to pay: GBP 800.00',
    ]);
    expect(text(root.querySelector('.py-transfer-card__requested'))).toBe('Requested 15 Dec 2026, 09:30 UTC');
    expect(root.querySelector('.py-transfer-card__retry-of')).toBeNull();
    expect(root.querySelector('article')!.getAttribute('aria-labelledby')).toBe('py-transfer-card-4');
  });

  it('an Expense card carries the expense label in its title and the retry link; no vendor type is invented', () => {
    const { root } = setUp(KESTREL);
    expect(text(root.querySelector('.py-transfer-card__title'))).toBe('Payment #5 · Expense · Surveyor');
    expect(text(root.querySelector('.py-transfer-card__payee'))).toBe('Kestrel Surveys (Vendor)');
    expect(text(root.querySelector('.py-transfer-card__retry-of'))).toBe('Retry of payment #2');
  });

  it('offers only the steps the server allows; the rejection control sits in the DEMO CONTROL strip', () => {
    const { root, host } = setUp(payment({ allowedActions: ['Send', 'SimulateBankRejection', 'Cancel'] }));
    expect(text(root.querySelector('.py-transfer-card__send'))).toBe('Send payment');
    expect(text(root.querySelector('.py-transfer-card__cancel'))).toBe('Cancel payment…');
    const demo = root.querySelector('.py-transfer-card__demo')!;
    expect(text(demo.querySelector('.py-transfer-card__demo-label'))).toBe('DEMO CONTROL');
    const reject = demo.querySelector<HTMLButtonElement>('.py-transfer-card__reject')!;
    expect(text(reject)).toBe('Simulate bank rejection (demo)');
    expect(reject.hasAttribute('mat-stroked-button')).toBe(true);
    root.querySelector<HTMLButtonElement>('.py-transfer-card__send')!.click();
    root.querySelector<HTMLButtonElement>('.py-transfer-card__cancel')!.click();
    reject.click();
    expect(host.actions).toEqual(['Send', 'Cancel', 'SimulateBankRejection']);
  });

  it('shows no buttons without allowed actions or when read-only', () => {
    expect(setUp(payment({ allowedActions: [] })).root.querySelectorAll('button')).toHaveLength(0);
    TestBed.resetTestingModule();
    expect(setUp(payment(), true).root.querySelectorAll('button')).toHaveLength(0);
  });

  it('after a send shows the confirmed summary with the SIM reference; "payment advice recorded" except for a vendor', () => {
    const confirmed = { status: 'Confirmed' as const, reference: 'SIM-000124', confirmedAt: '2026-12-15T10:44:00Z', allowedActions: [] };
    const { root } = setUp(payment(confirmed));
    expect(text(root.querySelector('.py-transfer-card__result--confirmed span')))
      .toBe('Confirmed · SIM-000124 · 15 Dec 2026, 10:44 UTC · payment advice recorded');
    expect(root.querySelector('.py-transfer-card__result mat-icon')!.getAttribute('aria-hidden')).toBe('true');
    TestBed.resetTestingModule();
    const vendor = setUp({ ...KESTREL, ...confirmed });
    expect(text(vendor.root.querySelector('.py-transfer-card__result--confirmed span')))
      .toBe('Confirmed · SIM-000124 · 15 Dec 2026, 10:44 UTC');
  });

  it('the long reference and the date-time each sit in their own nowrap element, so the line wraps only around them (T3.08 B-4)', () => {
    const { root } = setUp(payment({
      status: 'Confirmed', reference: 'SIM-UK-MOT-000123-4', confirmedAt: '2026-12-15T10:44:00Z', allowedActions: [],
    }));
    const line = root.querySelector('.py-transfer-card__result--confirmed > span')!;
    expect(line.textContent).toBe('Confirmed · SIM-UK-MOT-000123-4 · 15 Dec 2026, 10:44 UTC · payment advice recorded');
    const codes = [...line.querySelectorAll<HTMLElement>('.py-transfer-card__code')];
    expect(codes.map((c) => c.textContent)).toEqual(['SIM-UK-MOT-000123-4', '15 Dec 2026, 10:44 UTC']);
    for (const code of codes) expect(getComputedStyle(code).whiteSpace).toBe('nowrap');
  });

  it('after a simulated rejection shows "Failed · Simulated rejection"', () => {
    const { root } = setUp(payment({ status: 'Failed', allowedActions: ['Retry'] }));
    expect(text(root.querySelector('.py-transfer-card__result--failed span'))).toBe('Failed · Simulated rejection');
    expect([...root.querySelectorAll('button')].map((b) => text(b))).toEqual(['Retry…']);
  });

  it('a Failed payment with no linked retry offers "Retry…", which emits Retry (T9.16.2, code audit T9.17 item 8)', () => {
    const { root, host } = setUp(payment({ status: 'Failed', allowedActions: ['Retry'] }));
    const retry = root.querySelector<HTMLButtonElement>('.py-transfer-card__retry')!;
    expect(retry.disabled).toBe(false);
    expect(retry.hasAttribute('aria-describedby')).toBe(false);
    expect(root.querySelector('.py-transfer-card__retry-reason')).toBeNull();
    retry.click();
    expect(host.actions).toEqual(['Retry']);
  });

  it('"Retry…" is disabled with the server\'s reason as sent, described by it (DQ-3)', () => {
    const reason = 'Indemnity can be paid only on an approved claim. Approve the claim again to retry.';
    const { root, host } = setUp(payment({ status: 'Failed', allowedActions: [], retryUnavailableReason: reason }));
    const retry = root.querySelector<HTMLButtonElement>('.py-transfer-card__retry')!;
    expect(retry.disabled).toBe(true);
    const shown = root.querySelector('.py-transfer-card__retry-reason')!;
    expect(text(shown)).toBe(reason);
    expect(shown.id).toBe('py-transfer-card-retry-reason-4');
    expect(retry.getAttribute('aria-describedby')).toBe('py-transfer-card-retry-reason-4');
    retry.click();
    expect(host.actions).toEqual([]);
  });

  it('offers no Retry once the payment has a linked retry, when the server does not allow it, or when read-only', () => {
    expect(setUp(payment({ status: 'Failed', allowedActions: ['Retry'], retriedByPaymentNumber: 5 }))
      .root.querySelector('.py-transfer-card__retry')).toBeNull();
    TestBed.resetTestingModule();
    expect(setUp(payment({ status: 'Failed', allowedActions: [] })).root.querySelector('.py-transfer-card__retry')).toBeNull();
    TestBed.resetTestingModule();
    expect(setUp(payment({ status: 'Failed', allowedActions: ['Retry'] }), true)
      .root.querySelector('.py-transfer-card__retry')).toBeNull();
  });
});
