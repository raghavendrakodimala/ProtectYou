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
import { SimulateRejectionDialogComponent } from './simulate-rejection-dialog.component';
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

describe('SimulateRejectionDialogComponent (D-13)', () => {
  let controller: HttpTestingController;
  let store: ClaimStore;
  let ref: MatDialogRef<SimulateRejectionDialogComponent, ClaimDialogResult>;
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
  const pane = () => document.querySelector('.cdk-overlay-container app-simulate-rejection-dialog') as HTMLElement;
  const confirm = () => pane().querySelector<HTMLButtonElement>('.py-simulate-rejection__confirm');
  const keep = () => pane().querySelector<HTMLButtonElement>('.py-simulate-rejection__keep')!;
  const e35 = () => controller.expectOne((r) => r.method === 'POST' && r.url === apiPaths.paymentSimulateRejection(CLAIM, 4));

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
    ref = SimulateRejectionDialogComponent.open(TestBed.inject(MatDialog), { injector: TestBed.inject(Injector), paymentNumber: 4 });
    ref.beforeClosed().subscribe((result) => closedWith.push(result));
    await stable();
    await initialFocus();
  };

  const submit = async (): Promise<TestRequest> => {
    confirm()!.click();
    TestBed.tick();
    return e35();
  };

  it('opens through its helper with the shared configuration (R5-2)', () => {
    const dialog = TestBed.inject(MatDialog);
    const spy = vi.spyOn(dialog, 'open').mockReturnValue({} as never);
    SimulateRejectionDialogComponent.open(dialog, { injector: TestBed.inject(Injector), paymentNumber: 4 });
    expect(spy).toHaveBeenCalledWith(SimulateRejectionDialogComponent, {
      data: { injector: TestBed.inject(Injector), paymentNumber: 4 }, injector: TestBed.inject(Injector), width: '560px', maxWidth: '95vw', ariaLabelledBy: 'py-simulate-rejection-title',
    });
  });

  it('shows the demo-control text with the server amounts and "Keep payment" / "Simulate rejection"', async () => {
    await open();
    expect(text(pane().querySelector('#py-simulate-rejection-title'))).toBe('Simulate bank rejection (demo)');
    expect(text(pane().querySelector('.py-simulate-rejection__text'))).toBe(
      'Demo control. This marks payment #4 as Failed with reason Simulated rejection. Failed is final: to pay, ' +
      'request a new payment with Retry. The amount (GBP 800.00) and any excess it took (GBP 0.00) are freed.');
    expect(text(keep())).toBe('Keep payment');
    expect(text(confirm())).toBe('Simulate rejection');
  });

  it('posts E35 with no body, If-Match and a key, then applies the returned claim and closes with done', async () => {
    await open();
    const req = await submit();
    expect(req.request.body).toBeNull();
    expect(req.request.headers.get('If-Match')).toBe('"11"');
    expect(req.request.headers.get('Idempotency-Key')).toBeTruthy();
    await stable();
    expect(text(confirm())).toBe('Saving…');
    expect(confirm()!.disabled).toBe(true);
    expect(keep().disabled).toBe(true);
    req.flush(summary([payment({ status: 'Failed', allowedActions: ['Retry'] })], 12));
    await stable();
    expect(store.payments()[0].status).toBe('Failed');
    expect(closedWith).toEqual([store.summary()]);
  });

  it('a success shows only the snackbar "Payment #4 marked as Failed (simulated rejection)." (5 s, polite), no other announcement (ui-spec §3.3, D-13; T9.17b)', async () => {
    await open();
    expect(text(keep())).toBe('Keep payment');
    (await submit()).flush(summary([payment({ status: 'Failed', allowedActions: ['Retry'] })], 12));
    await stable();
    expect(snack).toHaveBeenCalledTimes(1);
    expect(snack).toHaveBeenCalledWith(
      'Payment #4 marked as Failed (simulated rejection).', undefined, { duration: 5000, politeness: 'polite' });
    expect(announce).not.toHaveBeenCalled();
    expect(closedWith).toEqual([store.summary()]);
  });

  it('a 409 refusal shows the server detail; the primary button sends again', async () => {
    await open();
    (await submit()).flush(problem(409, 'CLAIM_CLOSED', 'This claim is closed. Reopen it first.'), { status: 409, statusText: 'Conflict' });
    await stable();
    expect(text(pane().querySelector('.py-refusal-alert__text'))).toBe('This claim is closed. Reopen it first.');
    (await submit()).flush(summary([payment({ status: 'Failed', allowedActions: [] })], 12));
    await stable();
    expect(closedWith).toEqual([store.summary()]);
  });

  it('a 412 shows the stale panel; after the reload a payment no longer waiting is no longer available', async () => {
    await open();
    (await submit()).flush(problem(412, 'STALE_VERSION', 'Updated by Adjuster B at 10:40 UTC. Review the changes and try again.'),
      { status: 412, statusText: 'Precondition Failed' });
    await stable();
    pane().querySelector<HTMLButtonElement>('.py-stale-change__reload')!.click();
    TestBed.tick();
    controller.expectOne(apiPaths.claim(CLAIM)).flush(summary([payment({ status: 'Cancelled', allowedActions: [] })], 12));
    await stable();
    expect(text(pane().querySelector('.py-stale-change__text'))).toBe('This action is no longer available on the updated claim.');
    expect(confirm()).toBeNull();
  });

  it('a 500 shows the unknown outcome, not the detail; closing then reads the claim again (code audit T9.17 item 3)', async () => {
    await open();
    (await submit()).flush(problem(500, 'INTERNAL_ERROR', 'Something went wrong.'), { status: 500, statusText: 'Internal Server Error' });
    await stable();
    expect(text(pane().querySelector('.py-unknown-outcome__message'))).toBe('Outcome not known yet.');
    expect(pane().querySelector('.py-refusal-alert')).toBeNull();
    expect(confirm()).toBeNull();
    keep().click();
    TestBed.tick();
    controller.expectOne(apiPaths.claim(CLAIM)).flush(summary([payment({ status: 'Failed', allowedActions: [] })], 12));
    await stable();
    expect(closedWith).toEqual([undefined]);
  });
});
