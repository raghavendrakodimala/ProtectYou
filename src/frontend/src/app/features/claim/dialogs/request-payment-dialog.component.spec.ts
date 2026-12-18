import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { Injector } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { MatDialog, MatDialogRef, MatDialogState } from '@angular/material/dialog';
import { MatSnackBar } from '@angular/material/snack-bar';
import { provideRouter } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { apiPaths } from '../../../core/api/api-paths';
import { IDEMPOTENCY_KEY_HEADER, IF_MATCH_HEADER } from '../../../core/command/idempotency';
import en from '../../../core/i18n/messages/en.json';
import {
  ClaimSummary, CostTypeFigures, Money, PaymentPreview, PaymentSummary, Repairer, Vendor,
} from '../../../core/models/api.models';
import { ReferenceStore } from '../../../core/reference/reference.store';
import { problemInterceptor } from '../../../core/session/problem.interceptor';
import { ClaimStore } from '../claim.store';
import { ClaimDialogResult } from './claim-command-dialog';
import { RequestPaymentDialogComponent, RequestPaymentDialogData } from './request-payment-dialog.component';
import { moneyStub } from '../../../testing/reference-stub';

const CLAIM = 'UK-MOT-000123';
const PREVIEW_URL = apiPaths.paymentPreview(CLAIM);
const SAVE_URL = apiPaths.payments(CLAIM);
const CLAIMANT_ID = '6f1c2a9e-3b4d-4e5f-8a7b-0c1d2e3f4a5b';

const GBP = (amount: string): Money => ({ amount, currency: 'GBP' });
const figures = (available: string): CostTypeFigures => ({
  reserve: GBP(available), paid: GBP('0.00'), waiting: GBP('0.00'), outstanding: GBP(available),
  availableToPay: GBP(available), incurred: GBP(available), floor: GBP('0.00'),
});

/** The ui-spec S-08c failed payment #2: Expense to Kestrel Surveys, Surveyor, 250.00, retryable. */
const FAILED_2: PaymentSummary = {
  paymentNumber: 2, costType: 'Expense', payeeType: 'Vendor', payeeId: 'v-7', payeeName: 'Kestrel Surveys',
  payeeMaskedLabel: null, expenseLabel: 'Surveyor', gross: GBP('250.00'), excessApplied: GBP('0.00'), net: GBP('250.00'),
  status: 'Failed', awaitingApproval: false, requestedAt: '2026-12-12T10:00:00Z', confirmedAt: null, reference: null, retryOfPaymentNumber: null,
  retriedByPaymentNumber: null, allowedActions: ['Retry'], retryUnavailableReason: null,
};

const REQUESTED = (paymentNumber: number, overrides: Partial<PaymentSummary> = {}): PaymentSummary => ({
  ...FAILED_2, paymentNumber, status: 'Requested', allowedActions: ['Send', 'Cancel'], ...overrides,
});

/** E11 fixture: the ui-spec D-10 sample (Indemnity available 3,000.00, remaining excess 500.00). */
function claimSummary(overrides: Partial<ClaimSummary> = {}): ClaimSummary {
  return {
    claimNumber: CLAIM, version: 9, businessToday: '2026-12-15', status: 'Approved', outcome: null, closure: null,
    assignee: { id: 'a-1', displayName: 'Adjuster A' }, followUpDate: null, reopenCount: 0,
    reportedAt: '2026-12-05T09:14:00Z', ageDays: 10,
    loss: { description: 'Collision', dateOfLoss: '2026-12-03', location: 'Leeds' },
    policy: {
      policyNumber: 'MOT-UK-778812', line: 'Motor', market: 'UK', currency: 'GBP', inceptionDate: '2026-01-01',
      expiryDate: '2026-12-31', cancellationDate: null, excess: GBP('500.00'), remainingExcess: GBP('500.00'),
      sumInsured: null, policyholderName: 'Jane Doe',
    },
    claimant: { id: CLAIMANT_ID, name: 'Jane Doe', phone: '+44 7700 900123', email: 'jane.doe@example.test', address: '12 Elm Row' },
    riskObject: { kind: 'Vehicle', registration: 'AB12 CDE', make: 'Ford', model: 'Focus', address: null },
    financials: { indemnity: figures('3000.00'), expense: figures('500.00'), total: figures('3500.00') },
    sectionCounts: { payments: 1, documents: 0, messages: 0, fileNotes: 0, letters: 0 },
    flags: [], coverageAlert: false, coverageOverridden: false, excessNotYetDeducted: null, surveyorAdvisory: false,
    allowedActions: ['RequestIndemnityPayment', 'RequestExpensePayment', 'AddFileNote'], releaseOnClose: [],
    payments: [FAILED_2], lastChange: null,
    ...overrides,
  };
}

const REPAIRERS: Repairer[] = [{ id: 'r-1', name: 'Northside Motors', type: 'MotorRepairer', market: 'UK' }];
const VENDORS: Vendor[] = [{ id: 'v-7', name: 'Kestrel Surveys', type: 'Surveyor', market: 'UK' }];

const preview = (overrides: Partial<PaymentPreview> = {}): PaymentPreview => ({
  gross: GBP('1500.00'), excessApplied: GBP('500.00'), net: GBP('1000.00'), remainingExcessAfter: GBP('0.00'),
  availableToPayAfter: GBP('1500.00'), requiresApproval: false, approvalThreshold: null, ...overrides,
});

const REFERENCE = {
  reasonRule: () => ({ min: 10, max: 1000 }),
  ...moneyStub((currency: string) => (currency === 'GBP' ? 2 : undefined)),
};

const refuse = (req: TestRequest, status: number, code: string, detail: string) =>
  req.flush({ type: 'about:blank', title: 'Title', status, detail, code, traceId: 'trace-9' },
    { status, statusText: 'Error', headers: { 'Content-Type': 'application/problem+json' } });

describe('RequestPaymentDialogComponent (D-10)', () => {
  let controller: HttpTestingController;
  let store: ClaimStore;
  let ref: MatDialogRef<RequestPaymentDialogComponent, ClaimDialogResult>;
  let snack: ReturnType<typeof vi.spyOn>;

  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(withInterceptors([problemInterceptor])),
        provideHttpClientTesting(),
        ClaimStore,
        { provide: ReferenceStore, useValue: REFERENCE },
      ],
    });
    controller = TestBed.inject(HttpTestingController);
    store = TestBed.inject(ClaimStore);
    snack = vi.spyOn(TestBed.inject(MatSnackBar), 'open');
  });

  afterEach(() => {
    TestBed.inject(MatDialog).closeAll();
    vi.useRealTimers();
    controller.verify();
  });

  /** Opens D-10 with fake timers (installed first), so the 300 ms debounce is stepped by the spec (LD-06). */
  const open = async (data: Omit<RequestPaymentDialogData, 'injector'> = { costType: 'Indemnity' }, summary = claimSummary()) => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout', 'setInterval', 'clearInterval', 'Date'] });
    store.applyCommandResult(summary);
    ref = RequestPaymentDialogComponent.open(TestBed.inject(MatDialog), { injector: TestBed.inject(Injector), ...data });
    // Act only once the CDK initial focus has landed inside the dialog (gate stability ruling, T9.14b).
    await vi.waitFor(() => {
      TestBed.tick();
      expect(document.getElementById(ref.id)?.contains(document.activeElement)).toBe(true);
    });
  };
  const advance = async (ms = 0) => {
    TestBed.tick();
    await vi.advanceTimersByTimeAsync(ms);
    TestBed.tick();
    await vi.advanceTimersByTimeAsync(0);
    TestBed.tick();
  };
  const closedWith = async (closed: Promise<ClaimDialogResult | undefined>) => {
    const box: { done: boolean; value?: ClaimDialogResult } = { done: false };
    void closed.then((value) => {
      box.done = true;
      box.value = value;
    });
    await vi.waitFor(() => {
      TestBed.tick();
      expect(box.done).toBe(true);
    });
    return box.value;
  };
  const pane = () => document.querySelector('.cdk-overlay-container app-request-payment-dialog') as HTMLElement;
  const text = (el: Element | null | undefined) => el?.textContent?.replace(/\s+/g, ' ').trim();
  const q = <T extends HTMLElement = HTMLElement>(selector: string) => pane().querySelector(selector) as T | null;
  const click = async (selector: string) => {
    q(selector)!.click();
    await advance();
  };
  const typeGross = async (value: string) => {
    const input = q<HTMLInputElement>('#py-request-payment-gross')!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
    await advance();
  };
  /** Opens the payee select and chooses the option with this label. */
  const choosePayee = async (label: string) => {
    q('.py-request-payment__payee .mat-mdc-select-trigger')!.click();
    await advance();
    const option = [...document.querySelectorAll<HTMLElement>('mat-option')].find((o) => text(o) === label)!;
    option.click();
    await advance();
  };
  const previewRequest = () => controller.expectOne({ url: PREVIEW_URL, method: 'POST' });
  const saveRequest = () => controller.expectOne({ url: SAVE_URL, method: 'POST' });
  const vendorsRequest = () => controller.expectOne((r) => r.url === apiPaths.vendors && r.params.get('market') === 'UK');
  const title = () => text(q('[mat-dialog-title]'));
  const confirmButton = () => q<HTMLButtonElement>('.py-request-payment__confirm')!;

  /** Indemnity to the claimant, 1500.00, previewed and on step 2. */
  const atConfirmStep = async (answer = preview()) => {
    await open();
    await click('.py-request-payment__payee-type-Claimant input');
    await typeGross('1500.00');
    await advance(300);
    previewRequest().flush(answer);
    await advance();
    await click('.py-request-payment__review');
  };

  it('step 1: the title, the cost types the server allows, the payee types of the cost type and the balances as sent', async () => {
    await open();
    expect(title()).toBe('Request payment UK-MOT-000123 · Step 1 of 2');
    expect(q<HTMLInputElement>('.py-request-payment__cost-type-Indemnity input')!.checked).toBe(true);
    expect(q('.py-request-payment__cost-type-Expense')).not.toBeNull();
    expect(q('.py-request-payment__payee-type-Claimant')).not.toBeNull();
    expect(q('.py-request-payment__payee-type-Repairer')).not.toBeNull();
    expect(q('.py-request-payment__payee-type-Vendor')).toBeNull();
    expect(q('.py-request-payment__expense-label')).toBeNull();
    expect(text(q('.py-request-payment__available'))).toBe('Available to pay (Indemnity) GBP 3,000.00');
    expect(text(q('.py-request-payment__remaining-excess'))).toBe('Remaining excess GBP 500.00');
    expect(q('#py-request-payment-gross')?.getAttribute('inputmode')).toBe('decimal');
    expect(document.querySelector('mat-dialog-container')?.getAttribute('aria-describedby')).toBe('py-request-payment-lead');
    expect(q('.py-request-payment__retry-banner')).toBeNull();
  });

  it('a Claimant payee posts the claim summary\'s claimant.id to E22 and E33; the id is never shown (T9.16 D-10 claimant payee ruling)', async () => {
    await open();
    await click('.py-request-payment__payee-type-Claimant input');
    expect(text(q('.py-request-payment__payee'))).toBe('Jane Doe (Claimant)');
    await typeGross('1500.00');
    await advance(299);
    controller.expectNone(PREVIEW_URL);
    await advance(1);
    const req = previewRequest();
    expect(req.request.body).toEqual({
      costType: 'Indemnity', payeeType: 'Claimant', payeeId: CLAIMANT_ID, expenseLabel: null, grossAmount: '1500.00',
      retryOfPaymentNumber: null,
    });
    expect(req.request.headers.has(IDEMPOTENCY_KEY_HEADER)).toBe(false);
    expect(req.request.headers.has(IF_MATCH_HEADER)).toBe(false);
    req.flush(preview());
    await advance();
    await click('.py-request-payment__review');
    expect(pane().textContent).not.toContain(CLAIMANT_ID);
    confirmButton().click();
    await advance();
    const save = saveRequest();
    expect(save.request.body).toEqual({
      costType: 'Indemnity', payeeType: 'Claimant', payeeId: CLAIMANT_ID, expenseLabel: null, grossAmount: '1500.00',
      retryOfPaymentNumber: null,
    });
    expect(save.request.headers.get(IF_MATCH_HEADER)).toBe('"9"');
    expect(save.request.headers.get(IDEMPOTENCY_KEY_HEADER)).toBeTruthy();
    const closed = firstValueFrom(ref.afterClosed());
    const response = claimSummary({ version: 10, payments: [REQUESTED(3, { costType: 'Indemnity', payeeType: 'Claimant' }), FAILED_2] });
    save.flush(response);
    expect(await closedWith(closed)).toEqual(response);
    expect(store.summary()?.version).toBe(10);
    expect(snack).toHaveBeenCalledWith('Payment #3 requested.', undefined, { duration: 5000, politeness: 'polite' });
  });

  it('a Repairer payee comes from E04 of the claim\'s market and sends the repairer\'s id', async () => {
    await open();
    controller.expectNone(apiPaths.repairers);
    await click('.py-request-payment__payee-type-Repairer input');
    controller.expectOne((r) => r.url === apiPaths.repairers && r.params.get('market') === 'UK').flush(REPAIRERS);
    await advance();
    expect(text(q('.py-request-payment__payee'))).not.toContain('Northside');
    await choosePayee('Northside Motors (Repairer)');
    await typeGross('800.00');
    await advance(300);
    const req = previewRequest();
    expect(req.request.body).toMatchObject({ payeeType: 'Repairer', payeeId: 'r-1', grossAmount: '800.00' });
    req.flush(preview({ gross: GBP('800.00') }));
    await advance();
  });

  it('Expense: the payee type is Vendor only, from E05; the expense label is sent; step 2 says "(no excess on Expense)"', async () => {
    await open({ costType: 'Expense' });
    vendorsRequest().flush(VENDORS);
    await advance();
    expect(q<HTMLInputElement>('.py-request-payment__payee-type-Vendor input')!.checked).toBe(true);
    expect(q('.py-request-payment__payee-type-Claimant')).toBeNull();
    expect(text(q('.py-request-payment__available'))).toBe('Available to pay (Expense) GBP 500.00');
    await choosePayee('Kestrel Surveys (Vendor)');
    q('.py-request-payment__expense-label .mat-mdc-select-trigger')!.click();
    await advance();
    [...document.querySelectorAll<HTMLElement>('mat-option')].find((o) => text(o) === 'Surveyor')!.click();
    await advance();
    await typeGross('250.00');
    await advance(300);
    const req = previewRequest();
    expect(req.request.body).toEqual({
      costType: 'Expense', payeeType: 'Vendor', payeeId: 'v-7', expenseLabel: 'Surveyor', grossAmount: '250.00',
      retryOfPaymentNumber: null,
    });
    req.flush(preview({ gross: GBP('250.00'), excessApplied: GBP('0.00'), net: GBP('250.00'), availableToPayAfter: GBP('250.00') }));
    await advance();
    await click('.py-request-payment__review');
    expect(text(q('.py-request-payment__to'))).toBe('Expense to Kestrel Surveys (Vendor)');
    expect(text(q('.py-request-payment__excess-note'))).toBe('(no excess on Expense)');
  });

  it('retry mode: pre-filled from the failed payment, with its banner and title; sends retryOfPaymentNumber and the failed payeeId', async () => {
    await open({ retryOfPaymentNumber: 2 });
    vendorsRequest().flush(VENDORS);
    await advance();
    expect(title()).toBe('Retry payment #2 · Step 1 of 2');
    expect(text(q('.py-request-payment__retry-banner'))).toBe('This new payment will be linked to failed payment #2.');
    expect(q('.py-request-payment__retry-banner')!.id).toBe('py-request-payment-lead');
    expect(q<HTMLInputElement>('.py-request-payment__cost-type-Expense input')!.checked).toBe(true);
    expect(q<HTMLInputElement>('.py-request-payment__payee-type-Vendor input')!.checked).toBe(true);
    expect(text(q('.py-request-payment__payee'))).toBe('Kestrel Surveys (Vendor)');
    expect(text(q('.py-request-payment__expense-label'))).toBe('Surveyor');
    expect(q<HTMLInputElement>('#py-request-payment-gross')!.value).toBe('250.00');
    await advance(300);
    const body = {
      costType: 'Expense', payeeType: 'Vendor', payeeId: 'v-7', expenseLabel: 'Surveyor', grossAmount: '250.00',
      retryOfPaymentNumber: 2,
    };
    const req = previewRequest();
    expect(req.request.body).toEqual(body);
    req.flush(preview({ gross: GBP('250.00'), excessApplied: GBP('0.00'), net: GBP('250.00') }));
    await advance();
    await click('.py-request-payment__review');
    expect(title()).toBe('Retry payment #2 · Step 2 of 2: confirm');
    confirmButton().click();
    await advance();
    const save = saveRequest();
    expect(save.request.body).toEqual(body);
    const closed = firstValueFrom(ref.afterClosed());
    save.flush(claimSummary({ version: 10, payments: [REQUESTED(5, { retryOfPaymentNumber: 2 }), { ...FAILED_2, retriedByPaymentNumber: 5 }] }));
    await closedWith(closed);
    expect(snack).toHaveBeenCalledWith('Payment #5 requested.', undefined, { duration: 5000, politeness: 'polite' });
  });

  it('step 2 shows the figures only from the E22 preview; Confirm stays disabled until the preview of this input answers', async () => {
    await open();
    await click('.py-request-payment__payee-type-Claimant input');
    await typeGross('1500.00');
    await click('.py-request-payment__review');
    expect(title()).toBe('Request payment UK-MOT-000123 · Step 2 of 2: confirm');
    expect(text(q('.py-request-payment__to'))).toBe('Indemnity to Jane Doe (Claimant)');
    expect(text(q('.py-request-payment__preview-loading'))).toBe(en.claim.dialogs.requestPayment.previewLoading);
    expect(q('.py-request-payment__net')).toBeNull();
    expect(confirmButton().disabled).toBe(true);
    await advance(300);
    // Server figures that no client arithmetic would give (BF-05): they are shown as sent.
    previewRequest().flush(preview({
      gross: GBP('1500.00'), excessApplied: GBP('123.45'), net: GBP('999.99'), remainingExcessAfter: GBP('7.00'),
      availableToPayAfter: GBP('42.00'),
    }));
    await advance();
    expect(text(q('.py-request-payment__gross'))).toBe('GBP 1,500.00');
    expect(text(q('.py-request-payment__excess'))).toBe('GBP 123.45 (remaining excess after this: GBP 7.00)');
    expect(text(q('.py-request-payment__net'))).toBe('GBP 999.99');
    expect(text(q('.py-request-payment__available-after'))).toBe('Available to pay after this request: GBP 42.00');
    expect(text(q('.py-request-payment__requested-note'))).toBe(en.claim.dialogs.requestPayment.requestedNote);
    expect(confirmButton().disabled).toBe(false);
    expect(text(confirmButton())).toBe('Confirm request');
  });

  it('step 2 shows the approval notice only when the E22 preview says the payment requires approval (Stretch 2, D-10)', async () => {
    await open();
    await click('.py-request-payment__payee-type-Claimant input');
    await typeGross('6500.00');
    await click('.py-request-payment__review');
    await advance(300);
    previewRequest().flush(preview({
      gross: GBP('6500.00'), net: GBP('6000.00'), requiresApproval: true, approvalThreshold: GBP('5000.00'),
    }));
    await advance();
    expect(text(q('.py-request-payment__approval-notice'))).toBe(en.claim.dialogs.requestPayment.approvalNotice);
    expect(text(q('.py-request-payment__approval-notice'))).toBe('This payment will need Claims Manager approval before it can be sent.');
  });

  it('step 2 shows no approval notice for a payment below the threshold', async () => {
    await open();
    await click('.py-request-payment__payee-type-Claimant input');
    await typeGross('1500.00');
    await click('.py-request-payment__review');
    await advance(300);
    previewRequest().flush(preview());
    await advance();
    expect(q('.py-request-payment__approval-notice')).toBeNull();
  });

  it('‹ Back keeps the input and records nothing; a new Review starts a new instruction (new key)', async () => {
    await atConfirmStep();
    await click('.py-request-payment__back');
    expect(title()).toBe('Request payment UK-MOT-000123 · Step 1 of 2');
    expect(q<HTMLInputElement>('.py-request-payment__payee-type-Claimant input')!.checked).toBe(true);
    expect(q<HTMLInputElement>('#py-request-payment-gross')!.value).toBe('1500.00');
    controller.expectNone(SAVE_URL);
    await click('.py-request-payment__review');
    confirmButton().click();
    await advance();
    const first = saveRequest();
    const key = first.request.headers.get(IDEMPOTENCY_KEY_HEADER);
    refuse(first, 422, 'PAYEE_NOT_ALLOWED', 'This payee cannot be paid on this claim.');
    await advance();
    expect(text(q('.py-refusal-alert__text'))).toBe('This payee cannot be paid on this claim.');
    await click('.py-request-payment__back');
    await click('.py-request-payment__review');
    confirmButton().click();
    await advance();
    const second = saveRequest();
    expect(second.request.headers.get(IDEMPOTENCY_KEY_HEADER)).not.toBe(key);
    second.flush(claimSummary({ version: 10 }));
    await advance();
  });

  it('a 429 keeps the key: Confirm again repeats with the same key (ui-spec §10.4)', async () => {
    await atConfirmStep();
    confirmButton().click();
    await advance();
    const first = saveRequest();
    const key = first.request.headers.get(IDEMPOTENCY_KEY_HEADER);
    refuse(first, 429, 'RATE_LIMITED', 'Too many requests. Try again in a moment.');
    await advance();
    expect(confirmButton().disabled).toBe(false);
    confirmButton().click();
    await advance();
    const second = saveRequest();
    expect(second.request.headers.get(IDEMPOTENCY_KEY_HEADER)).toBe(key);
    second.flush(claimSummary({ version: 10 }));
    await advance();
    expect(ref.getState()).not.toBe(MatDialogState.OPEN);
  });

  it('a 504 shows the unknown outcome; Check status repeats with the same key, and Back is disabled (R1-14)', async () => {
    await atConfirmStep();
    confirmButton().click();
    await advance();
    const first = saveRequest();
    const key = first.request.headers.get(IDEMPOTENCY_KEY_HEADER);
    refuse(first, 504, 'REQUEST_TIMEOUT', 'The request took too long.');
    await advance();
    expect(text(q('.py-unknown-outcome__message'))).toBe(en.common.outcomeUnknown);
    expect(pane().textContent).not.toContain('The request took too long.');
    expect(confirmButton().disabled).toBe(true);
    expect(q<HTMLButtonElement>('.py-request-payment__back')!.disabled).toBe(true);
    await click('.py-unknown-outcome__check');
    const retry = saveRequest();
    expect(retry.request.headers.get(IDEMPOTENCY_KEY_HEADER)).toBe(key);
    retry.flush(claimSummary({ version: 10 }));
    await advance();
    expect(ref.getState()).not.toBe(MatDialogState.OPEN);
  });

  it('PAYMENT_EXCEEDS_OUTSTANDING from the preview offers "Set reserve", which closes asking for D-09 on this cost type', async () => {
    await open();
    await click('.py-request-payment__payee-type-Claimant input');
    await typeGross('9000.00');
    await advance(300);
    refuse(previewRequest(), 422, 'PAYMENT_EXCEEDS_OUTSTANDING', 'The payment is more than the Indemnity available to pay.');
    await advance();
    await click('.py-request-payment__review');
    expect(text(q('.py-refusal-alert__text'))).toBe('The payment is more than the Indemnity available to pay.');
    expect(confirmButton().disabled).toBe(true);
    const closed = firstValueFrom(ref.afterClosed());
    const action = q<HTMLButtonElement>('.py-refusal-alert__action')!;
    expect(text(action)).toBe('Set reserve');
    action.click();
    expect(await closedWith(closed)).toEqual({ next: 'SetReserve', costType: 'Indemnity' });
  });

  it('NOT_ASSIGNEE on E33 offers "Take over…", which closes asking for the TakeOver next step (D-08)', async () => {
    await atConfirmStep();
    confirmButton().click();
    await advance();
    refuse(saveRequest(), 403, 'NOT_ASSIGNEE', 'Only Adjuster A can change this claim.');
    await advance();
    const closed = firstValueFrom(ref.afterClosed());
    q<HTMLButtonElement>('.py-refusal-alert__take-over')!.click();
    expect(await closedWith(closed)).toEqual({ next: 'TakeOver' });
  });

  it('Review right after the last keystroke, before any change detection, goes to step 2 (keyboard Enter in Edge)', async () => {
    await open();
    await click('.py-request-payment__payee-type-Claimant input');
    const input = q<HTMLInputElement>('#py-request-payment-gross')!;
    input.value = '1.00';
    input.dispatchEvent(new Event('input'));
    q('.py-request-payment__review')!.click(); // no tick between the input and the activation
    await advance();
    expect(title()).toBe('Request payment UK-MOT-000123 · Step 2 of 2: confirm');
    expect(pane().querySelector('.py-error-summary li')).toBeNull();
    await advance(300);
    previewRequest().flush(preview());
    await advance();
  });

  it('Review with no payee shows "Choose a payee." in the error summary and stays on step 1 (§9.7)', async () => {
    await open();
    await typeGross('1500.00');
    await click('.py-request-payment__review');
    expect(title()).toBe('Request payment UK-MOT-000123 · Step 1 of 2');
    expect([...pane().querySelectorAll('.py-error-summary li')].map((li) => text(li))).toEqual(['Choose a payee.']);
    expect(text(q('mat-error'))).toBe('Choose a payee.');
    await advance(300);
    controller.expectNone(PREVIEW_URL);
  });
  describe('copy and accessibility (T9.16a; ui-spec D-10, §9.7, §13 "Code audit T9.16 follow-up")', () => {
    const costTypeGroup = () => q('mat-radio-group[aria-labelledby="py-request-payment-cost-type"]')!;
    const payeeTypeGroup = () => q('mat-radio-group[aria-labelledby="py-request-payment-payee-type"]')!;

    it('the two changed texts have their ruled values, and no other key changes', () => {
      const texts = en.claim.dialogs.requestPayment;
      expect(texts.expenseLabelHint).toBe('Shown with the cost type, as in Expense · Surveyor');
      expect(texts.payeesLoadFailed).toBe("Couldn't load the payees. Close this dialog and try again.");
      // Every other D-10 text is as built (confirmed by the ruling).
      expect(texts.costTypeHint).toBe('Indemnity only on an approved claim');
      expect(texts.payeeTypeHint).toBe('Expense: Vendor only');
      expect(texts.payeeHint).toBe('Only payees in market {market} are listed');
      expect(texts.payeeRequired).toBe('Choose a payee.');
      expect(texts.expenseLabelNone).toBe('None');
      expect(texts.previewLoading).toBe('Working out the figures…');
      expect(texts.previewFailed).toBe("Couldn't work out the figures.");
    });

    it('Indemnity offered (Approved): no cost type hint and no description on the cost type group; the payee type hint describes its group', async () => {
      await open();
      expect(q('.py-request-payment__cost-type-hint')).toBeNull();
      expect(pane().textContent).not.toContain(en.claim.dialogs.requestPayment.costTypeHint);
      expect(costTypeGroup().hasAttribute('aria-describedby')).toBe(false);
      const payeeTypeHint = q('.py-request-payment__payee-type-hint')!;
      expect(text(payeeTypeHint)).toBe('Expense: Vendor only');
      expect(payeeTypeGroup().getAttribute('aria-describedby')).toBe(payeeTypeHint.id);
      expect(payeeTypeHint.id).toBe('py-request-payment-payee-type-hint');
    });

    it('Indemnity not offered (InAssessment): the cost type hint shows and describes the cost type group; the expense label hint has the new text', async () => {
      await open({ costType: 'Expense' }, claimSummary({ status: 'InAssessment', allowedActions: ['RequestExpensePayment', 'AddFileNote'] }));
      vendorsRequest().flush(VENDORS);
      await advance();
      expect(q('.py-request-payment__cost-type-Indemnity')).toBeNull();
      const costTypeHint = q('.py-request-payment__cost-type-hint')!;
      expect(text(costTypeHint)).toBe('Indemnity only on an approved claim');
      expect(costTypeGroup().getAttribute('aria-describedby')).toBe(costTypeHint.id);
      expect(costTypeHint.id).toBe('py-request-payment-cost-type-hint');
      expect(payeeTypeGroup().getAttribute('aria-describedby')).toBe('py-request-payment-payee-type-hint');
      const expenseField = q('.py-request-payment__expense-label')!.closest('mat-form-field')!;
      expect(text(expenseField.querySelector('mat-hint'))).toBe('Shown with the cost type, as in Expense · Surveyor');
    });

    it('payees that fail to load show the new text in a role="alert" line', async () => {
      await open({ costType: 'Expense' });
      vendorsRequest().flush(null, { status: 503, statusText: 'Service Unavailable' });
      await advance();
      const failed = q('.py-request-payment__payees-failed')!;
      expect(text(failed)).toBe("Couldn't load the payees. Close this dialog and try again.");
      expect(failed.getAttribute('role')).toBe('alert');
    });

    it('the step 2 figures area is a polite live region, aria-busy only while the figures are worked out', async () => {
      await open();
      await click('.py-request-payment__payee-type-Claimant input');
      await typeGross('1500.00');
      await click('.py-request-payment__review');
      const region = () => q('.py-request-payment__preview')!;
      expect(region().getAttribute('aria-live')).toBe('polite');
      expect(region().getAttribute('aria-busy')).toBe('true');
      expect(region().querySelector('.py-request-payment__preview-loading')).not.toBeNull();
      await advance(300);
      previewRequest().flush(preview());
      await advance();
      expect(region().getAttribute('aria-live')).toBe('polite');
      expect(region().hasAttribute('aria-busy')).toBe(false);
      expect(region().querySelector('.py-request-payment__figures')).not.toBeNull();
      expect(region().querySelector('.py-request-payment__available-after')).not.toBeNull();
    });

    it('a preview failure shows "Couldn\'t work out the figures." inside the live region, not busy', async () => {
      await open();
      await click('.py-request-payment__payee-type-Claimant input');
      await typeGross('1500.00');
      await click('.py-request-payment__review');
      await advance(300);
      previewRequest().error(new ProgressEvent('error'));
      await advance();
      const region = q('.py-request-payment__preview')!;
      expect(text(region.querySelector('.py-request-payment__preview-failed'))).toBe("Couldn't work out the figures.");
      expect(region.querySelector('.py-request-payment__check-again')).not.toBeNull();
      expect(region.getAttribute('aria-live')).toBe('polite');
      expect(region.hasAttribute('aria-busy')).toBe(false);
    });
  });
});
