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
import { ClaimSummary, CostType, CostTypeFigures, Money, ReservePreview } from '../../../core/models/api.models';
import { ReferenceStore } from '../../../core/reference/reference.store';
import { problemInterceptor } from '../../../core/session/problem.interceptor';
import { ClaimStore } from '../claim.store';
import { ClaimDialogResult } from './claim-command-dialog';
import { SetReserveDialogComponent } from './set-reserve-dialog.component';
import { moneyStub } from '../../../testing/reference-stub';

const CLAIM = 'UK-MOT-000123';
const PREVIEW_URL = apiPaths.reservePreview(CLAIM);
const SAVE_URL = apiPaths.reserves(CLAIM);
const REASON = 'Supplementary repair estimate received';

const GBP = (amount: string): Money => ({ amount, currency: 'GBP' });
const figures = (reserve: string, floor: string): CostTypeFigures => ({
  reserve: GBP(reserve), paid: GBP('0.00'), waiting: GBP(floor), outstanding: GBP(reserve),
  availableToPay: GBP(reserve), incurred: GBP(reserve), floor: GBP(floor),
});

/** E11 fixture: the ui-spec D-09 sample (Indemnity 3,500.00, lowest allowed 1,800.00). */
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
    claimant: { id: '6f1c2a9e-3b4d-4e5f-8a7b-0c1d2e3f4a5b', name: 'Jane Doe', phone: '+44 7700 900123', email: 'jane.doe@example.test', address: '12 Elm Row' },
    riskObject: { kind: 'Vehicle', registration: 'AB12 CDE', make: 'Ford', model: 'Focus', address: null },
    financials: { indemnity: figures('3500.00', '1800.00'), expense: figures('500.00', '250.00'), total: figures('4000.00', '2050.00') },
    sectionCounts: { payments: 0, documents: 0, messages: 0, fileNotes: 0, letters: 0 },
    flags: [], coverageAlert: false, coverageOverridden: false, excessNotYetDeducted: null, surveyorAdvisory: false,
    allowedActions: ['SetReserve', 'AddFileNote'], releaseOnClose: [], payments: [], lastChange: null,
    ...overrides,
  };
}

const preview = (overrides: Partial<ReservePreview> = {}): ReservePreview => ({
  kind: 'Adjustment', delta: GBP('500.00'), newTotal: GBP('4000.00'), floor: GBP('1800.00'), noChange: false, ...overrides,
});

const REFERENCE = {
  reasonRule: () => ({ min: 10, max: 1000 }),
  noteTextRule: () => ({ min: 1, max: 4000 }),
  messageTextRule: () => ({ min: 1, max: 4000 }),
  ...moneyStub((currency: string) => (currency === 'GBP' ? 2 : undefined)),
};

const refuse = (req: TestRequest, status: number, code: string, detail: string) =>
  req.flush({ type: 'about:blank', title: 'Title', status, detail, code, traceId: 'trace-9' },
    { status, statusText: 'Error', headers: { 'Content-Type': 'application/problem+json' } });

describe('SetReserveDialogComponent (D-09)', () => {
  let controller: HttpTestingController;
  let store: ClaimStore;
  let ref: MatDialogRef<SetReserveDialogComponent, ClaimDialogResult>;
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

  /** Opens D-09 with fake timers, so the 300 ms debounce is stepped by the spec (LD-06). */
  const open = async (costType: CostType = 'Indemnity', summary = claimSummary()) => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout', 'setInterval', 'clearInterval', 'Date'] });
    store.applyCommandResult(summary);
    ref = SetReserveDialogComponent.open(TestBed.inject(MatDialog), { injector: TestBed.inject(Injector), costType });
    // Gate stability ruling (T9.14b): act only once the CDK initial focus has landed inside the dialog
    // (with fake timers, `vi.waitFor` advances the clock between its checks).
    await vi.waitFor(() => {
      TestBed.tick();
      expect(document.getElementById(ref.id)?.contains(document.activeElement)).toBe(true);
    });
  };
  /** Moves the fake clock and lets signals, effects and the HTTP stand-in catch up. */
  const advance = async (ms = 0) => {
    TestBed.tick();
    await vi.advanceTimersByTimeAsync(ms);
    TestBed.tick();
    await vi.advanceTimersByTimeAsync(0);
    TestBed.tick();
  };
  /** The dialog's close result, once its exit has finished (a condition wait; it steps the fake clock). */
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
  const pane = () => document.querySelector('.cdk-overlay-container app-set-reserve-dialog') as HTMLElement;
  const text = (el: Element | null | undefined) => el?.textContent?.replace(/\s+/g, ' ').trim();
  const primary = () => pane().querySelector('.py-status-dialog__confirm') as HTMLButtonElement;
  const type = (selector: string, value: string) => {
    const input = pane().querySelector(selector) as HTMLInputElement | HTMLTextAreaElement;
    input.value = value;
    input.dispatchEvent(new Event('input'));
  };
  const typeTotal = (value: string) => type('#py-set-reserve-new-total', value);
  const previewRequest = () => controller.expectOne({ url: PREVIEW_URL, method: 'POST' });
  /** Types a total and answers its preview. */
  const previewed = async (total: string, answer = preview()) => {
    typeTotal(total);
    await advance(300);
    previewRequest().flush(answer);
    await advance();
  };

  /** Opens D-09 and previews a new total of 4000.00. */
  async function previewedOpen() {
    await open();
    await previewed('4000.00');
  }

  it('shows the title, the cost type preselected, the current total and lowest allowed, and the buttons', async () => {
    await open();
    expect(text(pane().querySelector('[mat-dialog-title]'))).toBe('Set reserve UK-MOT-000123');
    expect((pane().querySelector('.py-set-reserve__cost-type-Indemnity input') as HTMLInputElement).checked).toBe(true);
    expect(text(pane().querySelector('.py-set-reserve__current'))).toBe('Current total GBP 3,500.00');
    expect(text(pane().querySelector('.py-set-reserve__floor'))).toBe('Lowest allowed GBP 1,800.00 (paid and waiting)');
    expect(pane().querySelector('#py-set-reserve-new-total')?.getAttribute('inputmode')).toBe('decimal');
    expect(text(primary())).toBe('Save reserve');
    expect(document.querySelector('mat-dialog-container')?.getAttribute('aria-describedby')).toBe('py-set-reserve-lead');
  });

  it('Expense shows the Expense figures', async () => {
    await open('Expense');
    expect(text(pane().querySelector('.py-set-reserve__current'))).toBe('Current total GBP 500.00');
    expect(text(pane().querySelector('.py-set-reserve__floor'))).toBe('Lowest allowed GBP 250.00 (paid and waiting)');
  });

  it('asks for the E21 preview 300 ms after the last keystroke, with no key and no If-Match (fake timers)', async () => {
    await open();
    typeTotal('4000.00');
    await advance(299);
    controller.expectNone(PREVIEW_URL);
    await advance(1);
    const req = previewRequest();
    expect(req.request.body).toEqual({ costType: 'Indemnity', newTotal: '4000.00' });
    expect(req.request.headers.has(IDEMPOTENCY_KEY_HEADER)).toBe(false);
    expect(req.request.headers.has(IF_MATCH_HEADER)).toBe(false);
    req.flush(preview());
    await advance();
    expect(text(pane().querySelector('.py-set-reserve__change'))).toBe('Change to be recorded: Adjustment +GBP 500.00');
  });

  it('a new input cancels the preview in flight; only the latest preview is shown (SA-06)', async () => {
    await open();
    typeTotal('4000.00');
    await advance(300);
    const first = previewRequest();
    typeTotal('4500.00');
    await advance(100);
    expect(first.cancelled).toBe(false);
    // The old figures are never shown for the new input.
    expect(pane().querySelector('.py-set-reserve__change')).toBeNull();
    await advance(200);
    expect(first.cancelled).toBe(true);
    const second = previewRequest();
    expect(second.request.body).toEqual({ costType: 'Indemnity', newTotal: '4500.00' });
    second.flush(preview({ delta: GBP('1000.00'), newTotal: GBP('4500.00') }));
    await advance();
    expect(text(pane().querySelector('.py-set-reserve__change'))).toBe('Change to be recorded: Adjustment +GBP 1,000.00');
  });

  it('changing the cost type asks again for that cost type', async () => {
    await previewedOpen();
    (pane().querySelector('.py-set-reserve__cost-type-Expense input') as HTMLInputElement).click();
    await advance(300);
    const req = previewRequest();
    expect(req.request.body).toEqual({ costType: 'Expense', newTotal: '4000.00' });
    req.flush(preview({ delta: GBP('3500.00') }));
    await advance();
  });

  it('asks for no preview while the total has not the server format (too many decimals)', async () => {
    await open();
    typeTotal('4000.123');
    await advance(600);
    controller.expectNone(PREVIEW_URL);
    expect(pane().querySelector('.py-set-reserve__change')).toBeNull();
  });

  it('the same total: "No change; nothing will be recorded." and Close replaces Save, sending nothing (AC-32.3, EC-15)', async () => {
    await open();
    await previewed('3500.00', preview({ kind: null, delta: null, newTotal: GBP('3500.00'), noChange: true }));
    expect(text(pane().querySelector('.py-set-reserve__change'))).toBe('No change; nothing will be recorded.');
    expect(text(primary())).toBe(en.common.close);
    const closed = firstValueFrom(ref.afterClosed());
    primary().click();
    expect(await closedWith(closed)).toBeUndefined();
    controller.expectNone(SAVE_URL);
  });

  it('a preview refusal shows the server detail in the change line (EC-14)', async () => {
    await open();
    typeTotal('1799.99');
    await advance(300);
    refuse(previewRequest(), 422, 'RESERVE_BELOW_FLOOR', "The reserve can't be lower than paid and waiting payments (GBP 1,800.00).");
    await advance();
    expect(text(pane().querySelector('.py-set-reserve__preview-failed')))
      .toBe("The reserve can't be lower than paid and waiting payments (GBP 1,800.00).");
    expect(pane().querySelector('.py-set-reserve__check-again')).toBeNull();
  });

  it('an empty submit lists both fields in the error summary and sends nothing', async () => {
    await open();
    primary().click();
    await advance();
    expect(text(pane().querySelector('.py-error-summary__title'))).toBe('✕ 2 fields need attention');
    controller.expectNone(SAVE_URL);
  });

  it('Save reserve sends E32 with If-Match and a key; the success applies, snackbar, closes with the summary', async () => {
    await previewedOpen();
    type('textarea', REASON);
    await advance();
    const closed = firstValueFrom(ref.afterClosed());
    primary().click();
    const req = controller.expectOne(SAVE_URL);
    expect(req.request.method).toBe('POST');
    expect(req.request.headers.get(IF_MATCH_HEADER)).toBe('"9"');
    expect(req.request.headers.get(IDEMPOTENCY_KEY_HEADER)).toBeTruthy();
    expect(req.request.body).toEqual({ costType: 'Indemnity', newTotal: '4000.00', reason: REASON });
    const saved = claimSummary({ version: 10, financials: { ...claimSummary().financials, indemnity: figures('4000.00', '1800.00') } });
    req.flush(saved);
    await advance();
    expect(store.summary()).toEqual(saved);
    expect(snack).toHaveBeenCalledWith('Indemnity reserve updated.', undefined, { duration: 5000, politeness: 'polite' });
    expect(await closedWith(closed)).toEqual(saved);
  });

  it('a save answered with the version unchanged says nothing was recorded', async () => {
    await previewedOpen();
    type('textarea', REASON);
    await advance();
    primary().click();
    controller.expectOne(SAVE_URL).flush(claimSummary());
    await advance();
    expect(snack).toHaveBeenCalledWith('Reserve unchanged; nothing was recorded.', undefined, { duration: 5000, politeness: 'polite' });
  });

  it('RESERVE_BELOW_FLOOR on save shows at the top and under the field; the dialog stays and Save sends again', async () => {
    await previewedOpen();
    type('textarea', REASON);
    await advance();
    primary().click();
    const first = controller.expectOne(SAVE_URL);
    const detail = "The reserve can't be lower than paid and waiting payments (GBP 1,800.00).";
    refuse(first, 422, 'RESERVE_BELOW_FLOOR', detail);
    await advance();
    expect(text(pane().querySelector('.py-refusal-alert__text'))).toBe(detail);
    expect(text(pane().querySelector('.py-set-reserve__field-refusal'))).toBe(detail);
    expect(ref.getState()).toBe(MatDialogState.OPEN);
    expect(primary().disabled).toBe(false);
    primary().click();
    const second = controller.expectOne(SAVE_URL);
    expect(second.request.headers.get(IDEMPOTENCY_KEY_HEADER)).not.toBe(first.request.headers.get(IDEMPOTENCY_KEY_HEADER));
    second.flush(claimSummary({ version: 10 }));
    await advance();
  });

  it('a 504 shows the unknown-outcome display, not the detail; Check status repeats with the same key (R1-14)', async () => {
    await previewedOpen();
    type('textarea', REASON);
    await advance();
    primary().click();
    const first = controller.expectOne(SAVE_URL);
    const key = first.request.headers.get(IDEMPOTENCY_KEY_HEADER);
    refuse(first, 504, 'REQUEST_TIMEOUT', 'The request took too long.');
    await advance();
    expect(text(pane().querySelector('.py-unknown-outcome__message'))).toBe(en.common.outcomeUnknown);
    expect(pane().textContent).not.toContain('The request took too long.');
    expect(primary().disabled).toBe(true);
    (pane().querySelector('.py-unknown-outcome__check') as HTMLButtonElement).click();
    const retry = controller.expectOne(SAVE_URL);
    expect(retry.request.headers.get(IDEMPOTENCY_KEY_HEADER)).toBe(key);
    retry.flush(claimSummary({ version: 10 }));
    await advance();
    expect(ref.getState()).not.toBe(MatDialogState.OPEN);
  });

  it('NOT_ASSIGNEE offers "Take over…", which closes asking for the TakeOver next step (D-08)', async () => {
    await previewedOpen();
    type('textarea', REASON);
    await advance();
    primary().click();
    refuse(controller.expectOne(SAVE_URL), 403, 'NOT_ASSIGNEE', 'Only Adjuster A can change this claim.');
    await advance();
    const closed = firstValueFrom(ref.afterClosed());
    (pane().querySelector('.py-refusal-alert__take-over') as HTMLButtonElement).click();
    expect(await closedWith(closed)).toEqual({ next: 'TakeOver' });
  });
});
