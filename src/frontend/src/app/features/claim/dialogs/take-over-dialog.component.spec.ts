import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { Injector, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { firstValueFrom } from 'rxjs';
import { MatDialog, MatDialogRef, MatDialogState } from '@angular/material/dialog';
import { provideRouter } from '@angular/router';
import { apiPaths } from '../../../core/api/api-paths';
import { MessageKey } from '../../../core/i18n/message-key';
import { MessageService } from '../../../core/i18n/message.service';
import { IDEMPOTENCY_KEY_HEADER, IF_MATCH_HEADER } from '../../../core/command/idempotency';
import { ClaimSummary, CostType, CostTypeFigures, Money, PaymentSummary } from '../../../core/models/api.models';
import { ReferenceStore } from '../../../core/reference/reference.store';
import { problemInterceptor } from '../../../core/session/problem.interceptor';
import { ClaimStore } from '../claim.store';
import { TakeOverDialogComponent } from './take-over-dialog.component';
import { ClaimDialogResult } from './claim-command-dialog';
import { moneyStub } from '../../../testing/reference-stub';

const CLAIM = 'UK-MOT-000123';
const URL = apiPaths.takeOver(CLAIM);
const PROBLEM = { 'Content-Type': 'application/problem+json' };
const GBP = (amount: string): Money => ({ amount, currency: 'GBP' });

const figures = (): CostTypeFigures => ({
  reserve: GBP('3500.00'), paid: GBP('1800.00'), waiting: GBP('800.00'), outstanding: GBP('1700.00'),
  availableToPay: GBP('900.00'), incurred: GBP('3500.00'), floor: GBP('2600.00'),
});

const payment = (paymentNumber: number, costType: CostType, net: string, status: PaymentSummary['status']): PaymentSummary => ({
  paymentNumber, costType, payeeType: 'Repairer', payeeId: 'r-1', payeeName: 'Northside Motors', payeeMaskedLabel: null,
  expenseLabel: null, gross: GBP(net), excessApplied: GBP('0.00'), net: GBP(net), status, awaitingApproval: false, requestedAt: '2026-12-15T09:00:00Z',
  confirmedAt: null, reference: null, retryOfPaymentNumber: null, retriedByPaymentNumber: null, allowedActions: [],
  retryUnavailableReason: null,
});

/** The D-08 sample: UK-MOT-000123 assigned to Adjuster A, follow-up 20 Dec 2026, #4 and #5 waiting (ui-spec D-08). */
function claimSummary(overrides: Partial<ClaimSummary> = {}): ClaimSummary {
  return {
    claimNumber: CLAIM, version: 9, businessToday: '2026-12-15', status: 'Approved', outcome: null, closure: null,
    assignee: { id: 'a-1', displayName: 'Adjuster A' }, followUpDate: '2026-12-20', reopenCount: 0,
    reportedAt: '2026-12-05T09:14:00Z', ageDays: 10,
    loss: { description: 'Rear-end collision', dateOfLoss: '2026-12-03', location: 'Leeds' },
    policy: {
      policyNumber: 'MOT-UK-778812', line: 'Motor', market: 'UK', currency: 'GBP', inceptionDate: '2026-01-01',
      expiryDate: '2026-12-31', cancellationDate: null, excess: GBP('500.00'), remainingExcess: GBP('0.00'),
      sumInsured: null, policyholderName: 'Jane Doe',
    },
    claimant: { id: '6f1c2a9e-3b4d-4e5f-8a7b-0c1d2e3f4a5b', name: 'Jane Doe', phone: '+44 7700 900123', email: 'jane@example.test', address: 'Leeds' },
    riskObject: { kind: 'Vehicle', registration: 'AB12 CDE', make: 'Ford', model: 'Focus', address: null },
    financials: { indemnity: figures(), expense: figures(), total: figures() },
    sectionCounts: { payments: 5, documents: 0, messages: 0, fileNotes: 0, letters: 0 },
    flags: [], coverageAlert: false, coverageOverridden: false, excessNotYetDeducted: null, surveyorAdvisory: false,
    allowedActions: ['TakeOver', 'AddFileNote'], releaseOnClose: [],
    payments: [
      payment(5, 'Expense', '250.00', 'Requested'), payment(4, 'Indemnity', '800.00', 'Requested'),
      payment(3, 'Indemnity', '800.00', 'Failed'),
    ],
    lastChange: null,
    ...overrides,
  };
}

const REFERENCE = {
  ...moneyStub((currency: string) => (currency === 'GBP' ? 2 : undefined)),
  reasonRule: signal({ min: 10, max: 1000 }),
  noteTextRule: signal({ min: 1, max: 4000 }),
  messageTextRule: signal({ min: 1, max: 4000 }),
};

const REASON = 'Adjuster A on leave until 5 Jan 2027';

describe('TakeOverDialogComponent (D-08)', () => {
  let controller: HttpTestingController;
  let store: ClaimStore;
  let ref: MatDialogRef<TakeOverDialogComponent, ClaimDialogResult>;

  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]), provideHttpClient(withInterceptors([problemInterceptor])), provideHttpClientTesting(),
        ClaimStore, { provide: ReferenceStore, useValue: REFERENCE },
      ],
    });
    controller = TestBed.inject(HttpTestingController);
    store = TestBed.inject(ClaimStore);
  });

  afterEach(() => {
    TestBed.inject(MatDialog).closeAll();
    controller.verify();
  });

  const stable = async () => {
    await new Promise((resolve) => setTimeout(resolve));
    TestBed.tick();
  };
  /**
   * Gate stability ruling (T9.14b): CDK autoFocus moves the dialog's initial focus after the open animation,
   * so the test acts only once that focus has landed inside this dialog (a user cannot act sooner).
   */
  const initialFocus = () => vi.waitFor(() => {
    TestBed.tick();
    expect(document.getElementById(ref.id)?.contains(document.activeElement)).toBe(true);
  });
  const open = async (summary: ClaimSummary = claimSummary()) => {
    store.applyCommandResult(summary);
    ref = TakeOverDialogComponent.open(TestBed.inject(MatDialog), { injector: TestBed.inject(Injector) });
    await stable();
    await initialFocus();
  };
  const pane = () => document.querySelector('.cdk-overlay-container app-take-over-dialog') as HTMLElement;
  const q = <T extends Element = HTMLElement>(selector: string) => pane().querySelector(selector) as T | null;
  const text = (el: Element | null | undefined) => el?.textContent?.replace(/\s+/g, ' ').trim();
  const click = async (selector: string) => {
    q<HTMLButtonElement>(selector)!.click();
    await stable();
  };
  const typeReason = async (value: string) => {
    const input = q<HTMLTextAreaElement>('#py-take-over-reason')!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
    await stable();
  };
  const expectCommand = (): TestRequest => {
    const req = controller.expectOne(URL);
    expect(req.request.method).toBe('POST');
    return req;
  };

  it('the helper opens it labelled by its title and described by the lead (R5-2)', async () => {
    await open();
    const container = document.querySelector('mat-dialog-container') as HTMLElement;
    expect(container.getAttribute('aria-labelledby')).toBe('py-take-over-title');
    expect(container.getAttribute('aria-describedby')).toBe('py-take-over-description');
  });

  it('shows the assignee, the reason, what stays the same with the waiting payments, and the history line', async () => {
    await open();
    expect(text(q('[mat-dialog-title]'))).toBe('Take over UK-MOT-000123');
    expect(text(q('#py-take-over-description'))).toBe('Currently assigned to Adjuster A.');
    expect(text(q('.py-take-over__stays'))).toBe('What stays the same: follow-up date 20 Dec 2026 · reserves · 2 payments ' +
      'waiting (#5 Expense net GBP 250.00, #4 Indemnity net GBP 800.00). After taking over, you can send or cancel them.');
    expect(text(q('.py-take-over__former'))).toBe('The history will show Adjuster A as former assignee.');
    expect([...pane().querySelectorAll('mat-dialog-actions button')].map((b) => text(b))).toEqual(['Cancel', 'Take over claim']);
  });

  it('one waiting payment uses the singular forms; none and no follow-up date leave those parts out (§9.8)', async () => {
    await open(claimSummary({ payments: [payment(4, 'Indemnity', '800.00', 'Requested')] }));
    expect(text(q('.py-take-over__stays'))).toBe('What stays the same: follow-up date 20 Dec 2026 · reserves · 1 payment ' +
      'waiting (#4 Indemnity net GBP 800.00). After taking over, you can send or cancel it.');
    const dialog = TestBed.inject(MatDialog);
    const allClosed = firstValueFrom(dialog.afterAllClosed);
    dialog.closeAll();
    await allClosed; // the first dialog has left the DOM before the second opens
    await open(claimSummary({ payments: [], followUpDate: null }));
    expect(text(q('.py-take-over__stays'))).toBe('What stays the same: reserves.');
  });

  it('the part and list separators are display text from en.json, not constants (H52, ui-spec D-08 "Separators")', async () => {
    const m = TestBed.inject(MessageService);
    const t = m.t.bind(m);
    vi.spyOn(m, 't').mockImplementation((key: MessageKey, params?: Parameters<MessageService['t']>[1]) =>
      key === 'claim.dialogs.takeOver.partSeparator' ? ' / '
        : key === 'claim.dialogs.takeOver.listSeparator' ? ' + '
          : t(key, params));
    await open();
    expect(text(q('.py-take-over__stays'))).toBe('What stays the same: follow-up date 20 Dec 2026 / reserves / 2 payments ' +
      'waiting (#5 Expense net GBP 250.00 + #4 Indemnity net GBP 800.00). After taking over, you can send or cancel them.');
  });

  it('an empty reason shows the error summary and sends nothing (§9.7)', async () => {
    await open();
    await click('.py-take-over__confirm');
    expect(text(q('app-dialog-error-summary [role="alert"]'))).toBe(
      '✕ 1 field needs attention Give a reason of 10–1000 characters.');
    controller.expectNone(URL);
  });

  it('sends E30 with the reason, applies the summary, confirms and closes', async () => {
    await open();
    await typeReason(REASON);
    await click('.py-take-over__confirm');
    const req = expectCommand();
    expect(req.request.body).toEqual({ reason: REASON });
    expect(req.request.headers.get(IF_MATCH_HEADER)).toBe('"9"');
    expect(req.request.headers.get(IDEMPOTENCY_KEY_HEADER)).toBeTruthy();
    const taken = claimSummary({ version: 10, assignee: { id: 'b-1', displayName: 'Adjuster B' }, allowedActions: ['SetReserve'] });
    req.flush(taken);
    await stable();
    expect(store.summary()).toEqual(taken);
    expect(ref.getState()).not.toBe(MatDialogState.OPEN);
    expect(text(document.querySelector('.mat-mdc-snack-bar-label'))).toBe('You took over UK-MOT-000123. You are now the assignee.');
  });

  it('TAKE_OVER_NOT_ALLOWED shows verbatim at the top (EC-21)', async () => {
    await open();
    await typeReason(REASON);
    await click('.py-take-over__confirm');
    expectCommand().flush({ code: 'TAKE_OVER_NOT_ALLOWED', status: 409,
      detail: 'Only an open claim assigned to someone else can be taken over.', traceId: 't', extensions: {} },
    { status: 409, statusText: 'Conflict', headers: PROBLEM });
    await stable();
    expect(text(q('.py-refusal-alert__text'))).toBe('Only an open claim assigned to someone else can be taken over.');
    expect(ref.getState()).toBe(MatDialogState.OPEN);
    expect(q<HTMLButtonElement>('.py-take-over__confirm')!.disabled).toBe(false);
  });

  it('INVALID_TRANSITION without TakeOver: the store takes the server\'s list and the button is disabled (action(), T9.14a)', async () => {
    await open();
    await typeReason(REASON);
    await click('.py-take-over__confirm');
    expectCommand().flush({ code: 'INVALID_TRANSITION', status: 409, detail: "That step isn't allowed now.",
      traceId: 't', allowedActions: ['AddFileNote'] }, { status: 409, statusText: 'Conflict', headers: PROBLEM });
    await vi.waitFor(() => {
      TestBed.tick();
      expect([...store.allowedActions()]).toEqual(['AddFileNote']);
    });
    await stable();
    expect(q<HTMLButtonElement>('.py-take-over__confirm')!.disabled).toBe(true);
  });

  for (const status of [504, 500]) {
    it(`a ${status} shows "Outcome not known yet." and Check status repeats with the same key (R1-14)`, async () => {
      await open();
      await typeReason(REASON);
      await click('.py-take-over__confirm');
      const first = expectCommand();
      first.flush({ code: status === 504 ? 'REQUEST_TIMEOUT' : 'INTERNAL_ERROR', status, detail: 'Server detail.',
        traceId: 'trace-8', extensions: {} }, { status, statusText: 'Error', headers: PROBLEM });
      await stable();
      expect(text(q('app-unknown-outcome .py-unknown-outcome__message'))).toBe('Outcome not known yet.');
      expect(text(q('app-unknown-outcome .py-unknown-outcome__reference'))).toBe('Reference: trace-8');
      expect(pane().textContent).not.toContain('Server detail.');
      await click('.py-unknown-outcome__check');
      const repeat = expectCommand();
      expect(repeat.request.headers.get(IDEMPOTENCY_KEY_HEADER)).toBe(first.request.headers.get(IDEMPOTENCY_KEY_HEADER));
      repeat.flush(claimSummary({ version: 10 }));
      await stable();
      expect(ref.getState()).not.toBe(MatDialogState.OPEN);
    });
  }

  it('a stale change: after Reload claim without Take over, the panel says the action is gone', async () => {
    await open();
    await typeReason(REASON);
    await click('.py-take-over__confirm');
    expectCommand().flush({ code: 'STALE_VERSION', status: 412, detail: 'Updated by Adjuster A at 10:40 UTC. Review the changes and try again.',
      traceId: 't', extensions: {} }, { status: 412, statusText: 'Precondition Failed', headers: PROBLEM });
    await stable();
    vi.spyOn(store, 'reload').mockImplementation(() => store.applyCommandResult(claimSummary({ version: 11, allowedActions: [] })));
    await click('.py-stale-change__reload');
    expect(text(q('.py-stale-change__text'))).toBe('This action is no longer available on the updated claim.');
    expect(q<HTMLButtonElement>('.py-take-over__confirm')!.disabled).toBe(true);
  });
});
