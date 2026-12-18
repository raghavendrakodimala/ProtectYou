import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { Injector, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { MatDialog, MatDialogRef, MatDialogState } from '@angular/material/dialog';
import { Router, provideRouter } from '@angular/router';
import { apiPaths } from '../../../core/api/api-paths';
import { IDEMPOTENCY_KEY_HEADER, IF_MATCH_HEADER } from '../../../core/command/idempotency';
import { ClaimSummary, CostTypeFigures, Money } from '../../../core/models/api.models';
import { ReferenceStore } from '../../../core/reference/reference.store';
import { problemInterceptor } from '../../../core/session/problem.interceptor';
import { ClaimStore } from '../claim.store';
import { ReopenDialogComponent } from './reopen-dialog.component';
import { ClaimDialogResult } from './claim-command-dialog';
import { moneyStub } from '../../../testing/reference-stub';

const CLAIM = 'UK-MOT-000101';
const URL = apiPaths.reopen(CLAIM);
const PROBLEM = { 'Content-Type': 'application/problem+json' };
const GBP = (amount: string): Money => ({ amount, currency: 'GBP' });

const figures = (paid: string): CostTypeFigures => ({
  reserve: GBP(paid), paid: GBP(paid), waiting: GBP('0.00'), outstanding: GBP('0.00'), availableToPay: GBP('0.00'),
  incurred: GBP(paid), floor: GBP(paid),
});

/** The D-07 sample: UK-MOT-000101, closed as Settled on 14 Dec 2026, last assignee Adjuster A (ui-spec D-07). */
function claimSummary(overrides: Partial<ClaimSummary> = {}): ClaimSummary {
  return {
    claimNumber: CLAIM, version: 6, businessToday: '2026-12-15', status: 'Closed', outcome: 'Settled',
    closure: {
      outcome: 'Settled', declineReason: null, customerExplanation: null, text: null, duplicateOfClaimNumber: null,
      closedAt: '2026-12-14T16:05:00Z',
    },
    assignee: { id: 'a-1', displayName: 'Adjuster A' }, followUpDate: null, reopenCount: 0,
    reportedAt: '2026-12-01T09:00:00Z', ageDays: 14,
    loss: { description: 'Rear-end collision', dateOfLoss: '2026-11-28', location: 'Leeds' },
    policy: {
      policyNumber: 'MOT-UK-1', line: 'Motor', market: 'UK', currency: 'GBP', inceptionDate: '2026-01-01',
      expiryDate: '2026-12-31', cancellationDate: null, excess: GBP('500.00'), remainingExcess: GBP('0.00'),
      sumInsured: null, policyholderName: 'Jane Doe',
    },
    claimant: { id: '6f1c2a9e-3b4d-4e5f-8a7b-0c1d2e3f4a5b', name: 'Jane Doe', phone: '+44 7700 900123', email: 'jane@example.test', address: 'Leeds' },
    riskObject: { kind: 'Vehicle', registration: 'AB12 CDE', make: 'Ford', model: 'Focus', address: null },
    financials: { indemnity: figures('1800.00'), expense: figures('250.00'), total: figures('2050.00') },
    sectionCounts: { payments: 2, documents: 0, messages: 0, fileNotes: 0, letters: 0 },
    flags: [], coverageAlert: false, coverageOverridden: false, excessNotYetDeducted: null, surveyorAdvisory: false,
    allowedActions: ['Reopen', 'AddFileNote'], releaseOnClose: [], payments: [], lastChange: null,
    ...overrides,
  };
}

const REFERENCE = {
  ...moneyStub((currency: string) => (currency === 'GBP' ? 2 : undefined)),
  reasonRule: signal({ min: 10, max: 1000 }),
  noteTextRule: signal({ min: 1, max: 4000 }),
  messageTextRule: signal({ min: 1, max: 4000 }),
};

const REASON = 'Complaint upheld, extra repair needed';

describe('ReopenDialogComponent (D-07)', () => {
  let controller: HttpTestingController;
  let store: ClaimStore;
  let ref: MatDialogRef<ReopenDialogComponent, ClaimDialogResult>;
  let navigate: ReturnType<typeof vi.spyOn>;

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
    navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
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
    ref = ReopenDialogComponent.open(TestBed.inject(MatDialog), { injector: TestBed.inject(Injector) });
    await stable();
    await initialFocus();
  };
  const pane = () => document.querySelector('.cdk-overlay-container app-reopen-dialog') as HTMLElement;
  const q = <T extends Element = HTMLElement>(selector: string) => pane().querySelector(selector) as T | null;
  const text = (el: Element | null | undefined) => el?.textContent?.replace(/\s+/g, ' ').trim();
  const click = async (selector: string) => {
    q<HTMLButtonElement>(selector)!.click();
    await stable();
  };
  const typeReason = async (value: string) => {
    const input = q<HTMLTextAreaElement>('#py-reopen-reason')!;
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
    expect(container.getAttribute('aria-labelledby')).toBe('py-reopen-title');
    expect(container.getAttribute('aria-describedby')).toBe('py-reopen-description');
  });

  it('shows the closure, the reason and what reopening does, with the figures of the claim view', async () => {
    await open();
    expect(text(q('[mat-dialog-title]'))).toBe('Reopen UK-MOT-000101');
    expect(text(q('#py-reopen-description'))).toBe('Closed as Settled on 14 Dec 2026 · last assignee Adjuster A.');
    expect(text(q('.py-reopen__after-title'))).toBe('After reopening:');
    expect([...pane().querySelectorAll('.py-reopen__after li')].map((li) => text(li))).toEqual([
      'the claim moves to In assessment and you become the assignee;',
      'each reserve stays at the amount already paid (Indemnity GBP 1,800.00, Expense GBP 250.00), so outstanding is ' +
        'GBP 0.00 until you set a new total;',
      'the excess is not reset (remaining excess GBP 0.00);',
      'the previous outcome stays in the history.',
    ]);
    expect(text(q('.py-reopen__required'))).toBe('* Required');
    expect([...pane().querySelectorAll('mat-dialog-actions button')].map((b) => text(b))).toEqual(['Cancel', 'Reopen claim']);
  });

  it('a claim closed without an assignee leaves out the last-assignee part', async () => {
    await open(claimSummary({ assignee: null }));
    expect(text(q('#py-reopen-description'))).toBe('Closed as Settled on 14 Dec 2026.');
  });

  it('an empty reason shows the error summary and sends nothing (§9.7)', async () => {
    await open();
    await click('.py-reopen__confirm');
    expect(text(q('app-dialog-error-summary [role="alert"]'))).toBe(
      '✕ 1 field needs attention Give a reason of 10–1000 characters.');
    controller.expectNone(URL);
  });

  it('sends E29 with the reason, applies the summary, confirms, closes and opens Financials (AC-24.2)', async () => {
    await open();
    await typeReason(REASON);
    await click('.py-reopen__confirm');
    const req = expectCommand();
    expect(req.request.body).toEqual({ reason: REASON });
    expect(req.request.headers.get(IF_MATCH_HEADER)).toBe('"6"');
    expect(req.request.headers.get(IDEMPOTENCY_KEY_HEADER)).toBeTruthy();
    expect(text(q('.py-reopen__confirm'))).toBe('Saving…');
    expect(ref.disableClose).toBe(true);
    const reopened = claimSummary({ version: 7, status: 'InAssessment', outcome: null, closure: null, reopenCount: 1 });
    req.flush(reopened);
    await stable();
    expect(store.summary()).toEqual(reopened);
    expect(ref.getState()).not.toBe(MatDialogState.OPEN);
    expect(text(document.querySelector('.mat-mdc-snack-bar-label'))).toBe('UK-MOT-000101 is reopened and assigned to you.');
    expect(navigate).toHaveBeenCalledWith(['/claims', CLAIM, 'financials']);
  });

  it('a refusal shows verbatim at the top and the button submits again', async () => {
    await open();
    await typeReason(REASON);
    await click('.py-reopen__confirm');
    expectCommand().flush({ code: 'INVALID_TRANSITION', status: 409, detail: "That step isn't allowed from In assessment.",
      traceId: 't', extensions: {} }, { status: 409, statusText: 'Conflict', headers: PROBLEM });
    await stable();
    expect(text(q('.py-refusal-alert__text'))).toBe("That step isn't allowed from In assessment.");
    await click('.py-reopen__confirm');
    expectCommand().flush(claimSummary({ version: 7, status: 'InAssessment' }));
    await stable();
  });

  it('INVALID_TRANSITION without Reopen: the store takes the server\'s list and the button is disabled (action(), T9.14a)', async () => {
    await open();
    await typeReason(REASON);
    await click('.py-reopen__confirm');
    expectCommand().flush({ code: 'INVALID_TRANSITION', status: 409, detail: "That step isn't allowed from In assessment.",
      traceId: 't', allowedActions: ['AddFileNote'] }, { status: 409, statusText: 'Conflict', headers: PROBLEM });
    await vi.waitFor(() => {
      TestBed.tick();
      expect([...store.allowedActions()]).toEqual(['AddFileNote']);
    });
    await stable();
    expect(q<HTMLButtonElement>('.py-reopen__confirm')!.disabled).toBe(true);
  });

  it('Cancel while the outcome is unknown closes the dialog and reads the claim again (base beforeClosed)', async () => {
    await open();
    await typeReason(REASON);
    await click('.py-reopen__confirm');
    expectCommand().flush({ code: 'REQUEST_TIMEOUT', status: 504, detail: 'Server detail.', traceId: 'trace-7' },
      { status: 504, statusText: 'Error', headers: PROBLEM });
    await stable();
    const reload = vi.spyOn(store, 'reload').mockImplementation(() => undefined);
    await click('.py-reopen__cancel');
    expect(reload).toHaveBeenCalledTimes(1);
    expect(ref.getState()).not.toBe(MatDialogState.OPEN);
    expect(navigate).not.toHaveBeenCalled();
  });

  for (const status of [504, 500]) {
    it(`a ${status} shows "Outcome not known yet." and Check status repeats with the same key (R1-14)`, async () => {
      await open();
      await typeReason(REASON);
      await click('.py-reopen__confirm');
      const first = expectCommand();
      first.flush({ code: status === 504 ? 'REQUEST_TIMEOUT' : 'INTERNAL_ERROR', status, detail: 'Server detail.',
        traceId: 'trace-7', extensions: {} }, { status, statusText: 'Error', headers: PROBLEM });
      await stable();
      expect(text(q('app-unknown-outcome .py-unknown-outcome__message'))).toBe('Outcome not known yet.');
      expect(text(q('app-unknown-outcome .py-unknown-outcome__reference'))).toBe('Reference: trace-7');
      expect(pane().textContent).not.toContain('Server detail.');
      expect(q<HTMLButtonElement>('.py-reopen__confirm')!.disabled).toBe(true);
      await click('.py-unknown-outcome__check');
      const repeat = expectCommand();
      expect(repeat.request.headers.get(IDEMPOTENCY_KEY_HEADER)).toBe(first.request.headers.get(IDEMPOTENCY_KEY_HEADER));
      repeat.flush(null, { status: 500, statusText: 'Error' });
      await stable();
    });
  }

  it('a stale change shows the D-22 panel; Reload claim keeps the dialog and the reason', async () => {
    await open();
    await typeReason(REASON);
    await click('.py-reopen__confirm');
    expectCommand().flush({ code: 'STALE_VERSION', status: 412, detail: 'Updated by Adjuster B at 10:40 UTC. Review the changes and try again.',
      traceId: 't', extensions: {} }, { status: 412, statusText: 'Precondition Failed', headers: PROBLEM });
    await stable();
    vi.spyOn(store, 'reload').mockImplementation(() => store.applyCommandResult(claimSummary({ version: 8 })));
    await click('.py-stale-change__reload');
    expect(ref.getState()).toBe(MatDialogState.OPEN);
    expect(q<HTMLTextAreaElement>('#py-reopen-reason')!.value).toBe(REASON);
    expect(q<HTMLButtonElement>('.py-reopen__confirm')!.disabled).toBe(false);
  });
});
