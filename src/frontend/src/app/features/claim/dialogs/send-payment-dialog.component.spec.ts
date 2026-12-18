import { LiveAnnouncer } from '@angular/cdk/a11y';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { Injector } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { MatDialog, MatDialogRef } from '@angular/material/dialog';
import { MatSnackBar } from '@angular/material/snack-bar';
import { apiPaths } from '../../../core/api/api-paths';
import { ClaimSummary, CostTypeFigures, Money, PaymentSummary } from '../../../core/models/api.models';
import { ReferenceStore } from '../../../core/reference/reference.store';
import { SessionStore } from '../../../core/session/session.store';
import { ClaimStore } from '../claim.store';
import { SendPaymentDialogComponent } from './send-payment-dialog.component';
import { ClaimDialogResult } from './claim-command-dialog';
import { moneyStub } from '../../../testing/reference-stub';

const CLAIM = 'UK-MOT-000123';
const GBP = (amount: string): Money => ({ amount, currency: 'GBP' });
const figures = (): CostTypeFigures => ({
  reserve: GBP('0.00'), paid: GBP('0.00'), waiting: GBP('0.00'), outstanding: GBP('0.00'),
  availableToPay: GBP('0.00'), incurred: GBP('0.00'), floor: GBP('0.00'),
});

const payment = (overrides: Partial<PaymentSummary> = {}): PaymentSummary => ({
  paymentNumber: 4, costType: 'Indemnity', payeeType: 'Repairer', payeeId: 'r-1', payeeName: 'Northside Motors',
  payeeMaskedLabel: 'Account ****1234, synthetic', expenseLabel: null, gross: GBP('800.00'),
  excessApplied: GBP('0.00'), net: GBP('800.00'), status: 'Requested', awaitingApproval: false, requestedAt: '2026-12-15T09:30:00Z',
  confirmedAt: null, reference: null, retryOfPaymentNumber: null, retriedByPaymentNumber: null,
  allowedActions: ['Send', 'SimulateBankRejection', 'Cancel'], retryUnavailableReason: null, ...overrides,
});

const summary = (payments: PaymentSummary[] = [payment()], version = 11): ClaimSummary => ({
  claimNumber: CLAIM, version, businessToday: '2026-12-15', status: 'Approved', outcome: null, closure: null,
  assignee: { id: 'u-1', displayName: 'Adjuster A' }, followUpDate: null, reopenCount: 0,
  reportedAt: '2026-12-05T09:14:00Z', ageDays: 10, loss: { description: 'Collision', dateOfLoss: '2026-12-03', location: 'Leeds' },
  policy: {
    policyNumber: 'MOT-UK-778812', line: 'Motor', market: 'UK', currency: 'GBP', inceptionDate: '2026-01-01',
    expiryDate: '2026-12-31', cancellationDate: null, excess: GBP('500.00'), remainingExcess: GBP('0.00'),
    sumInsured: null, policyholderName: 'Jane Doe',
  },
  claimant: { id: '6f1c2a9e-3b4d-4e5f-8a7b-0c1d2e3f4a5b', name: 'Jane Doe', phone: '+44', email: 'jane@example.test', address: 'Leeds' },
  riskObject: { kind: 'Vehicle', registration: 'AB12 CDE', make: 'Ford', model: 'Focus', address: null },
  financials: { indemnity: figures(), expense: figures(), total: figures() },
  sectionCounts: { payments: payments.length, documents: 0, messages: 0, fileNotes: 0, letters: 0 },
  flags: [], coverageAlert: false, coverageOverridden: false, excessNotYetDeducted: null, surveyorAdvisory: false,
  allowedActions: ['OpenTransferPage'], releaseOnClose: [], payments, lastChange: null,
});

const REFERENCE = { ...moneyStub((currency: string) => (currency === 'GBP' ? 2 : undefined)) };

const problem = (status: number, code: string, detail: string, traceId = 'trace-1') =>
  ({ code, status, detail, traceId, extensions: {} });

describe('SendPaymentDialogComponent (D-11)', () => {
  let controller: HttpTestingController;
  let store: ClaimStore;
  let ref: MatDialogRef<SendPaymentDialogComponent, ClaimDialogResult>;
  let closedWith: (ClaimDialogResult | undefined)[];
  let announce: ReturnType<typeof vi.fn>;
  let snack: ReturnType<typeof vi.spyOn>;

  beforeEach(() => {
    announce = vi.fn().mockResolvedValue(undefined);
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(), provideHttpClientTesting(), ClaimStore,
        { provide: ReferenceStore, useValue: REFERENCE },
        { provide: LiveAnnouncer, useValue: { announce } },
      ],
    });
    TestBed.inject(SessionStore).signIn({
      accessToken: 't', expiresAt: '2999-01-01T00:00:00Z',
      user: { id: 'u-1', username: 'a', displayName: 'Adjuster A', role: 'Adjuster' },
    });
    controller = TestBed.inject(HttpTestingController);
    store = TestBed.inject(ClaimStore);
    snack = vi.spyOn(TestBed.inject(MatSnackBar), 'open');
    closedWith = [];
  });

  afterEach(() => {
    TestBed.inject(MatDialog).closeAll();
    controller.verify();
    sessionStorage.clear();
  });

  const text = (el: Element | null | undefined) => el?.textContent?.replace(/\s+/g, ' ').trim();
  const stable = async () => {
    await new Promise((resolve) => setTimeout(resolve));
    TestBed.tick();
  };
  const pane = () => document.querySelector('.cdk-overlay-container app-send-payment-dialog') as HTMLElement;
  const confirm = () => pane().querySelector<HTMLButtonElement>('.py-send-payment__confirm');
  const cancel = () => pane().querySelector<HTMLButtonElement>('.py-send-payment__cancel')!;
  const e34 = () => controller.expectOne((r) => r.method === 'POST' && r.url === apiPaths.paymentSend(CLAIM, 4));

  /**
   * Gate stability ruling (T9.14b): CDK autoFocus moves the dialog's initial focus after the open animation,
   * so the test acts only once that focus has landed inside this dialog (a user cannot act sooner).
   */
  const initialFocus = () => vi.waitFor(() => {
    TestBed.tick();
    expect(document.getElementById(ref.id)?.contains(document.activeElement)).toBe(true);
  });
  const open = async (claim = summary()) => {
    store.claimNumber.set(CLAIM);
    TestBed.tick();
    controller.expectOne(apiPaths.claim(CLAIM)).flush(claim);
    await stable();
    ref = SendPaymentDialogComponent.open(TestBed.inject(MatDialog), { injector: TestBed.inject(Injector), paymentNumber: 4 });
    ref.beforeClosed().subscribe((result) => closedWith.push(result));
    await stable();
    await initialFocus();
  };

  const send = async (): Promise<TestRequest> => {
    confirm()!.click();
    TestBed.tick();
    return e34();
  };

  it('opens through its helper with the shared configuration (R5-2)', () => {
    const dialog = TestBed.inject(MatDialog);
    const spy = vi.spyOn(dialog, 'open').mockReturnValue({} as never);
    SendPaymentDialogComponent.open(dialog, { injector: TestBed.inject(Injector), paymentNumber: 4 });
    expect(spy).toHaveBeenCalledWith(SendPaymentDialogComponent, {
      data: { injector: TestBed.inject(Injector), paymentNumber: 4 }, injector: TestBed.inject(Injector), width: '560px', maxWidth: '95vw', ariaLabelledBy: 'py-send-payment-title',
    });
  });

  it('confirms payee, masked account and the server figures; a repairer gets a payment advice', async () => {
    await open();
    expect(text(pane().querySelector('#py-send-payment-title'))).toBe('Send payment #4 (simulated)');
    expect(text(pane().querySelector('.py-send-payment__question')))
      .toBe('Send GBP 800.00 to Northside Motors · Account ****1234, synthetic?');
    expect(text(pane().querySelector('.py-send-payment__figures')))
      .toBe('Gross GBP 800.00 · Excess applied GBP 0.00 · Net GBP 800.00');
    expect(text(pane().querySelector('.py-send-payment__note')))
      .toBe('No real money moves. A payment advice will be recorded to Northside Motors.');
    expect(text(cancel())).toBe('Cancel');
    expect(text(confirm())).toBe('Send payment');
  });

  it('a vendor payee says that no letter is produced (AC-49.7)', async () => {
    await open(summary([payment({ payeeType: 'Vendor', payeeName: 'Kestrel Surveys', costType: 'Expense', expenseLabel: 'Surveyor' })]));
    expect(text(pane().querySelector('.py-send-payment__note')))
      .toBe('No real money moves. No letter is produced for vendor payments.');
  });

  it('sends E34 with If-Match and a key, shows "Sending…" with both buttons disabled, then applies the claim and shows the snackbar', async () => {
    await open();
    const req = await send();
    expect(req.request.body).toBeNull();
    expect(req.request.headers.get('If-Match')).toBe('"11"');
    expect(req.request.headers.get('Idempotency-Key')).toMatch(/^[0-9a-f-]{36}$/);
    await stable();
    expect(text(confirm())).toBe('Sending…');
    expect(confirm()!.disabled).toBe(true);
    expect(cancel().disabled).toBe(true);
    expect(pane().querySelector('mat-dialog-content')!.getAttribute('aria-busy')).toBe('true');
    expect(ref.disableClose).toBe(true);

    const sent = payment({ status: 'Confirmed', reference: 'SIM-000124', confirmedAt: '2026-12-15T10:44:00Z', allowedActions: [] });
    req.flush(summary([sent], 12));
    await stable();
    expect(store.baseVersion()).toBe(12);
    expect(store.payments()[0].status).toBe('Confirmed');
    expect(snack).toHaveBeenCalledTimes(1);
    expect(snack).toHaveBeenCalledWith('Payment #4 sent.', undefined, { duration: 5000, politeness: 'polite' });
    expect(announce).not.toHaveBeenCalled();
    expect(closedWith).toEqual([store.summary()]);
  });

  it('a 403 NOT_ASSIGNEE shows the server detail in place; the dialog stays open', async () => {
    await open();
    (await send()).flush(problem(403, 'NOT_ASSIGNEE', 'Only the assignee can do this.'), { status: 403, statusText: 'Forbidden' });
    await stable();
    expect(text(pane().querySelector('.py-refusal-alert__text'))).toBe('Only the assignee can do this.');
    expect(closedWith).toEqual([]);
  });

  it('after a 409 refusal the confirm step stays open and Send payment sends again with a new key (batch L)', async () => {
    await open();
    const first = await send();
    const firstKey = first.request.headers.get('Idempotency-Key');
    first.flush(problem(409, 'PAYMENT_INVALID_TRANSITION', 'This payment can no longer be sent.'), { status: 409, statusText: 'Conflict' });
    await stable();
    expect(text(pane().querySelector('.py-refusal-alert__text'))).toBe('This payment can no longer be sent.');
    expect(pane().querySelector('.py-unknown-outcome')).toBeNull();
    const second = await send();
    expect(second.request.headers.get('Idempotency-Key')).not.toBe(firstKey);
    second.flush(summary([payment({ status: 'Confirmed', allowedActions: [] })], 12));
    await stable();
    expect(closedWith).toEqual([store.summary()]);
  });

  it('a 429 keeps the key for the ordinary repeat', async () => {
    await open();
    const first = await send();
    const key = first.request.headers.get('Idempotency-Key');
    first.flush(problem(429, 'RATE_LIMITED', 'Too many requests. Wait a moment and try again.'), { status: 429, statusText: 'Too Many Requests' });
    await stable();
    const second = await send();
    expect(second.request.headers.get('Idempotency-Key')).toBe(key);
    second.flush(summary([payment({ status: 'Confirmed', allowedActions: [] })], 12));
    await stable();
  });

  it('a 412 shows the own-Send stale text in the stale panel; Reload claim reads E11 and keeps the dialog', async () => {
    await open();
    const ownSend = 'Payment #4 was already sent by you at 10:44 UTC. Reload the claim.';
    (await send()).flush(problem(412, 'STALE_VERSION', ownSend), { status: 412, statusText: 'Precondition Failed' });
    await stable();
    expect(text(pane().querySelector('.py-stale-change__text'))).toBe(ownSend);
    expect(pane().querySelector('.py-refusal-alert')).toBeNull();
    pane().querySelector<HTMLButtonElement>('.py-stale-change__reload')!.click();
    TestBed.tick();
    controller.expectOne(apiPaths.claim(CLAIM)).flush(summary([payment({ status: 'Confirmed', allowedActions: [] })], 12));
    await stable();
    expect(text(pane().querySelector('.py-stale-change__text'))).toBe('This action is no longer available on the updated claim.');
    expect(confirm()).toBeNull();
    expect(closedWith).toEqual([]);
  });

  for (const [status, code] of [[504, 'REQUEST_TIMEOUT'], [500, 'INTERNAL_ERROR']] as const) {
    it(`a ${status} shows "Outcome not known yet." (not the detail); Check status repeats the same key, never a new send`, async () => {
      await open();
      const first = await send();
      const key = first.request.headers.get('Idempotency-Key');
      first.flush(problem(status, code, 'The request took too long.', 'trace-9'), { status, statusText: code });
      await stable();
      expect(text(pane().querySelector('.py-unknown-outcome__message'))).toBe('Outcome not known yet.');
      expect(text(pane().querySelector('.py-unknown-outcome__reference'))).toBe('Reference: trace-9');
      expect(pane().textContent).not.toContain('The request took too long.');
      expect(confirm()).toBeNull();
      pane().querySelector<HTMLButtonElement>('.py-unknown-outcome__check')!.click();
      TestBed.tick();
      const repeat = e34();
      expect(repeat.request.headers.get('Idempotency-Key')).toBe(key);
      repeat.flush(summary([payment({ status: 'Confirmed', allowedActions: [] })], 12));
      await stable();
      expect(snack).toHaveBeenCalledWith('Payment #4 sent.', undefined, { duration: 5000, politeness: 'polite' });
      expect(announce).not.toHaveBeenCalled();
      expect(closedWith).toEqual([store.summary()]);
    });
  }

  it('closed while the outcome is unknown, it closes with nothing and reads the claim again itself (code audit T9.17 item 3)', async () => {
    await open();
    (await send()).error(new ProgressEvent('error'));
    await stable();
    expect(pane().querySelector('.py-unknown-outcome')).not.toBeNull();
    cancel().click();
    TestBed.tick();
    controller.expectOne(apiPaths.claim(CLAIM)).flush(summary([payment({ status: 'Confirmed', allowedActions: [] })], 12));
    await stable();
    expect(closedWith).toEqual([undefined]);
    expect(store.payments()[0].status).toBe('Confirmed');
  });

  it('Cancel before sending closes with nothing sent', async () => {
    await open();
    cancel().click();
    await stable();
    expect(closedWith).toEqual([undefined]);
  });
});
