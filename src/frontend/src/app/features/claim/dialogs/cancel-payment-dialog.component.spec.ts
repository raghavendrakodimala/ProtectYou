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
import { CancelPaymentDialogComponent } from './cancel-payment-dialog.component';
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

const REFERENCE = {
  ...moneyStub((currency: string) => (currency === 'GBP' ? 2 : undefined)),
  reasonRule: () => ({ min: 10, max: 1000 }),
};

const problem = (status: number, code: string, detail: string, traceId = 'trace-1') =>
  ({ code, status, detail, traceId, extensions: {} });

/** The ui-spec D-12 sample: net GBP 1,000.00 after excess GBP 500.00. */
const CLAIMANT = payment({
  paymentNumber: 4, payeeType: 'Claimant', payeeName: 'Jane Doe', gross: GBP('1500.00'), excessApplied: GBP('500.00'), net: GBP('1000.00'),
});

describe('CancelPaymentDialogComponent (D-12)', () => {
  let controller: HttpTestingController;
  let store: ClaimStore;
  let ref: MatDialogRef<CancelPaymentDialogComponent, ClaimDialogResult>;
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
  const pane = () => document.querySelector('.cdk-overlay-container app-cancel-payment-dialog') as HTMLElement;
  const confirm = () => pane().querySelector<HTMLButtonElement>('.py-cancel-payment__confirm');
  const keep = () => pane().querySelector<HTMLButtonElement>('.py-cancel-payment__keep')!;
  const reason = () => pane().querySelector<HTMLTextAreaElement>('textarea')!;
  const e36 = () => controller.expectOne((r) => r.method === 'POST' && r.url === apiPaths.paymentCancel(CLAIM, 4));

  /**
   * Gate stability ruling (T9.14b): CDK autoFocus moves the dialog's initial focus after the open animation,
   * so the test acts only once that focus has landed inside this dialog (a user cannot act sooner).
   */
  const initialFocus = () => vi.waitFor(() => {
    TestBed.tick();
    expect(document.getElementById(ref.id)?.contains(document.activeElement)).toBe(true);
  });
  const open = async (claim = summary([CLAIMANT])) => {
    store.claimNumber.set(CLAIM);
    TestBed.tick();
    controller.expectOne(apiPaths.claim(CLAIM)).flush(claim);
    await stable();
    ref = CancelPaymentDialogComponent.open(TestBed.inject(MatDialog), { injector: TestBed.inject(Injector), paymentNumber: 4 });
    ref.beforeClosed().subscribe((result) => closedWith.push(result));
    await stable();
    await initialFocus();
  };

  const type = async (value: string) => {
    reason().value = value;
    reason().dispatchEvent(new Event('input'));
    await stable();
  };

  const submit = async (): Promise<TestRequest> => {
    confirm()!.click();
    TestBed.tick();
    return e36();
  };

  it('opens through its helper with the shared configuration (R5-2)', () => {
    const dialog = TestBed.inject(MatDialog);
    const spy = vi.spyOn(dialog, 'open').mockReturnValue({} as never);
    CancelPaymentDialogComponent.open(dialog, { injector: TestBed.inject(Injector), paymentNumber: 4 });
    expect(spy).toHaveBeenCalledWith(CancelPaymentDialogComponent, {
      data: { injector: TestBed.inject(Injector), paymentNumber: 4 }, injector: TestBed.inject(Injector), width: '560px', maxWidth: '95vw', ariaLabelledBy: 'py-cancel-payment-title',
    });
  });

  it('shows the title, the server figures freed, the reason field and "Keep payment" / "Cancel payment" (AC-40.1)', async () => {
    await open();
    expect(text(pane().querySelector('#py-cancel-payment-title'))).toBe('Cancel payment #4');
    expect(text(pane().querySelector('.py-cancel-payment__summary')))
      .toBe('Cancelling frees net GBP 1,000.00 and gives back excess GBP 500.00.');
    expect(text(pane().querySelector('mat-label'))).toBe('Reason');
    expect(text(keep())).toBe('Keep payment');
    expect(text(confirm())).toBe('Cancel payment');
  });

  it('with a reason too short it sends nothing and the shared error summary takes focus, linking the field (code audit T9.17 item 11)', async () => {
    await open();
    await type('short');
    confirm()!.click();
    await stable();
    controller.expectNone(apiPaths.paymentCancel(CLAIM, 4));
    expect(pane().querySelector('app-dialog-error-summary')).not.toBeNull();
    const box = pane().querySelector<HTMLElement>('.py-error-summary')!;
    expect(box.getAttribute('role')).toBe('alert');
    expect(text(box.querySelector('.py-error-summary__title'))).toBe('✕ 1 field needs attention');
    await vi.waitFor(() => expect(document.activeElement).toBe(box));
    const link = box.querySelector<HTMLAnchorElement>('a')!;
    expect(link.getAttribute('href')).toBe('#py-cancel-payment-reason');
    link.click();
    expect(document.activeElement).toBe(reason());
  });

  it('posts E36 with the reason, If-Match and a key, then applies the returned claim and closes with done', async () => {
    await open();
    await type('Wrong invoice amount entered');
    const req = await submit();
    expect(req.request.body).toEqual({ reason: 'Wrong invoice amount entered' });
    expect(req.request.headers.get('If-Match')).toBe('"11"');
    expect(req.request.headers.get('Idempotency-Key')).toBeTruthy();
    await stable();
    expect(text(confirm())).toBe('Saving…');
    expect(keep().disabled).toBe(true);
    req.flush(summary([{ ...CLAIMANT, status: 'Cancelled', allowedActions: [] }], 12));
    await stable();
    expect(store.payments()[0].status).toBe('Cancelled');
    expect(closedWith).toEqual([store.summary()]);
  });

  it('a success shows only the snackbar "Payment #4 cancelled." (5 s, polite), no other announcement (ui-spec §3.3, D-12; T9.17b)', async () => {
    await open();
    expect(text(keep())).toBe('Keep payment');
    await type('Wrong invoice amount entered');
    (await submit()).flush(summary([{ ...CLAIMANT, status: 'Cancelled', allowedActions: [] }], 12));
    await stable();
    expect(snack).toHaveBeenCalledTimes(1);
    expect(snack).toHaveBeenCalledWith('Payment #4 cancelled.', undefined, { duration: 5000, politeness: 'polite' });
    expect(announce).not.toHaveBeenCalled();
    expect(closedWith).toEqual([store.summary()]);
  });

  it('a 422 refusal shows the server detail and the reason stays typed', async () => {
    await open();
    await type('Wrong invoice amount entered');
    (await submit()).flush(problem(422, 'REASON_LENGTH_INVALID', 'The reason must be 10 to 1000 characters.'),
      { status: 422, statusText: 'Unprocessable Entity' });
    await stable();
    expect(text(pane().querySelector('.py-refusal-alert__text'))).toBe('The reason must be 10 to 1000 characters.');
    expect(reason().value).toBe('Wrong invoice amount entered');
    expect(closedWith).toEqual([]);
  });

  it('a 412 shows the stale panel; Reload claim reads E11 and keeps the typed reason', async () => {
    await open();
    await type('Wrong invoice amount entered');
    (await submit()).flush(problem(412, 'STALE_VERSION', 'Updated by Adjuster B at 10:40 UTC. Review the changes and try again.'),
      { status: 412, statusText: 'Precondition Failed' });
    await stable();
    expect(text(pane().querySelector('.py-stale-change__text'))).toBe('Updated by Adjuster B at 10:40 UTC. Review the changes and try again.');
    pane().querySelector<HTMLButtonElement>('.py-stale-change__reload')!.click();
    TestBed.tick();
    controller.expectOne(apiPaths.claim(CLAIM)).flush(summary([CLAIMANT], 12));
    await stable();
    expect(reason().value).toBe('Wrong invoice amount entered');
    const again = await submit();
    expect(again.request.headers.get('If-Match')).toBe('"12"');
    again.flush(summary([{ ...CLAIMANT, status: 'Cancelled', allowedActions: [] }], 13));
    await stable();
    expect(closedWith).toEqual([store.summary()]);
  });

  it('a 504 shows the unknown outcome with Check status only; Check status repeats the same key', async () => {
    await open();
    await type('Wrong invoice amount entered');
    const first = await submit();
    const key = first.request.headers.get('Idempotency-Key');
    first.flush(problem(504, 'REQUEST_TIMEOUT', 'The request took too long.'), { status: 504, statusText: 'Gateway Timeout' });
    await stable();
    expect(text(pane().querySelector('.py-unknown-outcome__message'))).toBe('Outcome not known yet.');
    expect(confirm()).toBeNull();
    pane().querySelector<HTMLButtonElement>('.py-unknown-outcome__check')!.click();
    TestBed.tick();
    const repeat = e36();
    expect(repeat.request.headers.get('Idempotency-Key')).toBe(key);
    repeat.flush(summary([{ ...CLAIMANT, status: 'Cancelled', allowedActions: [] }], 12));
    await stable();
    expect(closedWith).toEqual([store.summary()]);
  });

  it('"Keep payment" closes with nothing sent', async () => {
    await open();
    keep().click();
    await stable();
    expect(closedWith).toEqual([undefined]);
  });
});
