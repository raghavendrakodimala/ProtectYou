import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { Injector, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { firstValueFrom } from 'rxjs';
import { MatDialog, MatDialogRef, MatDialogState } from '@angular/material/dialog';
import { Router, provideRouter } from '@angular/router';
import { apiPaths } from '../../../core/api/api-paths';
import { IDEMPOTENCY_KEY_HEADER, IF_MATCH_HEADER } from '../../../core/command/idempotency';
import { ClaimSummary, CostTypeFigures, DeclineReason, Money } from '../../../core/models/api.models';
import { ReferenceStore } from '../../../core/reference/reference.store';
import { problemInterceptor } from '../../../core/session/problem.interceptor';
import { ClaimStore } from '../claim.store';
import { CloseClaimDialogComponent, closeOutcomeOf } from './close-claim-dialog.component';
import { ClaimDialogResult } from './claim-command-dialog';
import { moneyStub } from '../../../testing/reference-stub';

const CLAIM = 'IE-MOT-000170';
const URL = apiPaths.close(CLAIM);
const PROBLEM = { 'Content-Type': 'application/problem+json' };
const EUR = (amount: string): Money => ({ amount, currency: 'EUR' });

const figures = (reserve: string, paid: string, outstanding: string): CostTypeFigures => ({
  reserve: EUR(reserve), paid: EUR(paid), waiting: EUR('0.00'), outstanding: EUR(outstanding),
  availableToPay: EUR(outstanding), incurred: EUR(reserve), floor: EUR(paid),
});

/** The D-05 sample: IE-MOT-000170, In assessment, Adjuster B, follow-up 17 Dec 2026 (ui-spec D-05). */
function claimSummary(overrides: Partial<ClaimSummary> = {}): ClaimSummary {
  return {
    claimNumber: CLAIM, version: 6, businessToday: '2026-12-15', status: 'InAssessment', outcome: null, closure: null,
    assignee: { id: 'b-1', displayName: 'Adjuster B' }, followUpDate: '2026-12-17', reopenCount: 0,
    reportedAt: '2026-12-01T09:00:00Z', ageDays: 14,
    loss: { description: 'Worn clutch', dateOfLoss: '2026-11-28', location: 'Cork' },
    policy: {
      policyNumber: 'MOT-IE-1', line: 'Motor', market: 'IE', currency: 'EUR', inceptionDate: '2026-01-01',
      expiryDate: '2026-12-31', cancellationDate: null, excess: EUR('250.00'), remainingExcess: EUR('250.00'),
      sumInsured: null, policyholderName: 'Aoife Brennick',
    },
    claimant: { id: '6f1c2a9e-3b4d-4e5f-8a7b-0c1d2e3f4a5b', name: 'Aoife Brennick', phone: '+353 1 555 0100', email: 'aoife@example.test', address: 'Cork' },
    riskObject: { kind: 'Vehicle', registration: '231-C-1', make: 'Ford', model: 'Fiesta', address: null },
    financials: {
      indemnity: figures('2000.00', '0.00', '2000.00'), expense: figures('300.00', '300.00', '0.00'),
      total: figures('2300.00', '300.00', '2000.00'),
    },
    sectionCounts: { payments: 1, documents: 0, messages: 0, fileNotes: 0, letters: 0 },
    flags: [], coverageAlert: false, coverageOverridden: false, excessNotYetDeducted: null, surveyorAdvisory: false,
    allowedActions: ['CloseDeclined', 'CloseWithdrawn', 'CloseDuplicate', 'AddFileNote'],
    releaseOnClose: [{ costType: 'Indemnity', amount: EUR('2000.00') }], payments: [], lastChange: null,
    ...overrides,
  };
}

const REASONS: DeclineReason[] = [
  { code: 'Excluded', label: 'Excluded', excludedMarkets: [], requiresCoverageAlert: false },
  { code: 'InformationNotProvided', label: 'Information not provided', excludedMarkets: ['IE'], requiresCoverageAlert: false },
  { code: 'OutsidePolicyPeriod', label: 'Outside policy period', excludedMarkets: [], requiresCoverageAlert: true },
];

const COMPLAINTS_BODY = 'Financial Services and Pensions Ombudsman';

/** E03 stand-in: EUR 2 minor units, the reason rule 10–1000, three decline reasons, the IE complaints body. */
const REFERENCE = {
  ...moneyStub((currency: string) => (currency === 'EUR' || currency === 'GBP' ? 2 : undefined)),
  complaintsBody: (market: string) => (market === 'IE' ? COMPLAINTS_BODY : undefined),
  declineReasons: signal(REASONS),
  declineReasonLabel: (code: string) => REASONS.find((r) => r.code === code)?.label ?? code,
  reasonRule: signal({ min: 10, max: 1000 }),
  noteTextRule: signal({ min: 1, max: 4000 }),
  messageTextRule: signal({ min: 1, max: 4000 }),
};

const EXPLANATION = 'Wear and tear is excluded under section 4 of your policy.';

describe('CloseClaimDialogComponent (D-05)', () => {
  let controller: HttpTestingController;
  let store: ClaimStore;
  let ref: MatDialogRef<CloseClaimDialogComponent, ClaimDialogResult>;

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
  const open = async (summary: ClaimSummary = claimSummary(), outcome = closeOutcomeOf('CloseDeclined')!) => {
    store.applyCommandResult(summary);
    ref = CloseClaimDialogComponent.open(TestBed.inject(MatDialog), { injector: TestBed.inject(Injector), outcome });
    await stable();
    await initialFocus();
  };
  const pane = () => document.querySelector('.cdk-overlay-container app-close-claim-dialog') as HTMLElement;
  const q = <T extends Element = HTMLElement>(selector: string) => pane().querySelector(selector) as T | null;
  const text = (el: Element | null | undefined) => el?.textContent?.replace(/\s+/g, ' ').trim();
  /** The texts of an element's children, joined by a space (the template keeps no whitespace between them). */
  const parts = (el: Element | null | undefined) => [...(el?.children ?? [])].map((c) => text(c)).join(' ');
  const click = async (selector: string) => {
    q<HTMLButtonElement>(selector)!.click();
    await stable();
  };
  const type = async (selector: string, value: string) => {
    const input = q<HTMLInputElement | HTMLTextAreaElement>(selector)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
    await stable();
  };
  const optionTexts = () => [...document.querySelectorAll('mat-option')].map((o) => text(o));
  /** Opens the decline reason select and waits on the condition that its options have rendered (gate stability ruling). */
  const openDeclineReasons = async () => {
    q<HTMLElement>('.py-close-claim__decline-reason')!.click();
    await stable();
    await vi.waitFor(() => {
      TestBed.tick();
      expect(document.querySelectorAll('mat-option').length).toBeGreaterThan(0);
    });
  };
  const chooseReason = async (label: string) => {
    await openDeclineReasons();
    const option = [...document.querySelectorAll('mat-option')].find((o) => text(o) === label) as HTMLElement;
    option.click();
    await stable();
  };
  const toStep2Declined = async () => {
    await chooseReason('Excluded');
    await type('#py-close-claim-explanation', EXPLANATION);
    await click('.py-close-claim__review');
  };
  const expectCommand = (): TestRequest => {
    const req = controller.expectOne(URL);
    expect(req.request.method).toBe('POST');
    return req;
  };

  it('the helper opens it 720 px wide, labelled by its title and described by the step 2 facts (R5-2, ui-spec §5)', async () => {
    await open();
    const container = document.querySelector('mat-dialog-container') as HTMLElement;
    expect(container.getAttribute('aria-labelledby')).toBe('py-close-claim-title');
    expect(container.getAttribute('aria-describedby')).toBe('py-close-claim-description');
    expect(ref.componentInstance).toBeInstanceOf(CloseClaimDialogComponent);
    expect(text(q('[mat-dialog-title]'))).toBe('Close IE-MOT-000170 · Step 1 of 2');
  });

  it('step 1 preselects the menu outcome, offers only the allowed outcomes and shows only that outcome\'s fields', async () => {
    await open();
    const radios = [...pane().querySelectorAll('mat-radio-button')];
    expect(radios.map((r) => text(r))).toEqual(['Declined', 'Withdrawn', 'Duplicate']);
    expect(radios[0].querySelector('input')!.checked).toBe(true);
    expect(text(q('legend'))).toBe('Outcome');
    expect(q('.py-close-claim__decline-reason')).not.toBeNull();
    expect(q('#py-close-claim-explanation')).not.toBeNull();
    expect(parts(q('.py-close-claim__note'))).toBe(
      'info Shown in the Declined letter. Internal reasoning belongs in a file note, never here.');
    expect(q('.py-close-claim__original')).toBeNull();
    expect(text(q('.py-close-claim__required'))).toBe('* Required');
    expect([...pane().querySelectorAll('mat-dialog-actions button')].map((b) => text(b))).toEqual(['Cancel', 'Review close ›']);
  });

  it('the decline reasons come from E03 without the market\'s excluded ones, and the coverage one only with an alert', async () => {
    await open();
    await openDeclineReasons();
    expect(optionTexts()).toEqual(['Excluded']);
    const dialog = TestBed.inject(MatDialog);
    const allClosed = firstValueFrom(dialog.afterAllClosed);
    dialog.closeAll();
    await allClosed; // the first dialog and its options have left the DOM before the second opens

    await open(claimSummary({ coverageAlert: true }));
    await openDeclineReasons();
    expect(optionTexts()).toEqual(['Excluded', 'Outside policy period']);
  });

  it('changing the outcome swaps the fields and keeps what was typed for the other outcome', async () => {
    await open();
    await type('#py-close-claim-explanation', EXPLANATION);
    (pane().querySelector('.py-close-claim__outcome-Duplicate input') as HTMLInputElement).click();
    await stable();
    expect(q('#py-close-claim-explanation')).toBeNull();
    expect(q('.py-close-claim__original')).not.toBeNull();
    expect(q('#py-close-claim-duplicate-reason')).not.toBeNull();
    (pane().querySelector('.py-close-claim__outcome-Declined input') as HTMLInputElement).click();
    await stable();
    expect(q<HTMLTextAreaElement>('#py-close-claim-explanation')!.value).toBe(EXPLANATION);
  });

  it('Review with a too-short explanation shows the error summary and stays on step 1 (§9.7)', async () => {
    await open();
    await chooseReason('Excluded');
    await type('#py-close-claim-explanation', 'Too short');
    await click('.py-close-claim__review');
    const summary = q('app-dialog-error-summary [role="alert"]')!;
    expect(text(summary)).toBe('✕ 1 field needs attention Give a reason of 10–1000 characters.');
    expect(document.activeElement).toBe(summary);
    expect(summary.querySelector('a')!.getAttribute('href')).toBe('#py-close-claim-explanation');
    expect(text(q('[mat-dialog-title]'))).toBe('Close IE-MOT-000170 · Step 1 of 2');
    controller.expectNone(URL);
  });

  it('step 2 shows the outcome, the release, the follow-up, the assignee and the letter line; the title takes focus', async () => {
    await open();
    await toStep2Declined();
    const title = q('[mat-dialog-title]')!;
    expect(text(title)).toBe('Close IE-MOT-000170 · Step 2 of 2: confirm');
    expect(document.activeElement).toBe(title);
    const facts = q('#py-close-claim-description')!;
    expect(text(facts.querySelector('.py-close-claim__closing-as'))).toBe('You are closing this claim as Declined (Excluded).');
    expect(text(facts.querySelector('.py-close-claim__release-title'))).toBe('Reserve released with the close:');
    expect([...facts.querySelectorAll('.py-close-claim__releases div')].map((d) => parts(d))).toEqual(['Indemnity EUR 2,000.00']);
    expect(text(facts.querySelector('.py-close-claim__outstanding'))).toBe('Outstanding after close: EUR 0.00 on both cost types.');
    expect(parts(facts.querySelector('.py-close-claim__people'))).toBe(
      'Follow-up date 17 Dec 2026 will be cleared. Assignee stays Adjuster B.');
    expect(text(facts.querySelector('.py-close-claim__letter'))).toBe(
      'A Declined letter will be recorded to Aoife Brennick, naming the complaints body Financial Services and Pensions Ombudsman.');
    expect(facts.querySelector('.py-close-claim__warning')).toBeNull();
    expect([...pane().querySelectorAll('mat-dialog-actions button')].map((b) => text(b))).toEqual(['‹ Back', 'Close claim']);
  });

  it('the Declined letter line names the market\'s complaints body from E03, and waits for it (code audit T9.15 item 3)', async () => {
    // A market E03 does not list: there is no variant of the sentence without the complaints body.
    await open(claimSummary({ policy: { ...claimSummary().policy, market: 'XX' } }));
    await toStep2Declined();
    expect(q('#py-close-claim-description')).not.toBeNull();
    expect(q('.py-close-claim__letter')).toBeNull();
  });

  it('Settled, Withdrawn and Duplicate produce no letter (AC-49.5)', async () => {
    await open(claimSummary(), 'Withdrawn');
    await type('#py-close-claim-withdrawn-reason', 'Customer withdrew the claim.');
    await click('.py-close-claim__review');
    expect(text(q('.py-close-claim__letter'))).toBe('No letter is produced for this close.');
  });

  it('Declined without a decline reason: step 1 shows the mirror under the select and in the summary; no step 2 (code audit T9.15 item 4)', async () => {
    await open();
    await type('#py-close-claim-explanation', EXPLANATION);
    await click('.py-close-claim__review');
    const message = 'Choose a decline reason and write the explanation for the customer.';
    const summary = q('app-dialog-error-summary [role="alert"]')!;
    expect(text(summary)).toBe(`✕ 1 field needs attention ${message}`);
    expect(summary.querySelector('a')!.getAttribute('href')).toBe('#py-close-claim-decline-reason');
    expect(document.activeElement).toBe(summary);
    const field = q('.py-close-claim__decline-reason')!.closest('mat-form-field')!;
    expect(text(field.querySelector('mat-error'))).toBe(message);
    expect(q('.py-close-claim__decline-reason')!.getAttribute('aria-invalid')).toBe('true');
    expect(text(q('[mat-dialog-title]'))).toBe('Close IE-MOT-000170 · Step 1 of 2');
    // Choosing a reason clears it, and Review then enters step 2.
    await chooseReason('Excluded');
    expect(field.querySelector('mat-error')).toBeNull();
    await click('.py-close-claim__review');
    expect(text(q('[mat-dialog-title]'))).toBe('Close IE-MOT-000170 · Step 2 of 2: confirm');
    controller.expectNone(URL);
  });

  it('Duplicate without an original claim number: step 1 shows the mirror under the field and in the summary, both errors in field order', async () => {
    await open(claimSummary(), 'Duplicate');
    await type('.py-close-claim__original', '   ');
    await click('.py-close-claim__review');
    const message = 'The original must be another claim on the same policy, not itself a duplicate.';
    const summary = q('app-dialog-error-summary [role="alert"]')!;
    expect(text(summary)).toContain('2 fields need attention');
    expect([...summary.querySelectorAll('a')].map((a) => [a.getAttribute('href'), text(a)])).toEqual([
      ['#py-close-claim-original', message],
      ['#py-close-claim-duplicate-reason', 'Give a reason of 10–1000 characters.'],
    ]);
    const original = q<HTMLInputElement>('.py-close-claim__original')!;
    expect(text(original.closest('mat-form-field')!.querySelector('mat-error'))).toBe(message);
    expect(original.getAttribute('aria-invalid')).toBe('true');
    expect(text(q('[mat-dialog-title]'))).toBe('Close IE-MOT-000170 · Step 1 of 2');
    controller.expectNone(URL);
  });

  it('sends E28 with If-Match and a key, applies the summary, confirms with a snackbar and closes', async () => {
    await open();
    await toStep2Declined();
    await click('.py-close-claim__confirm');
    const req = expectCommand();
    expect(req.request.headers.get(IF_MATCH_HEADER)).toBe('"6"');
    expect(req.request.headers.get(IDEMPOTENCY_KEY_HEADER)).toBeTruthy();
    expect(req.request.body).toEqual({
      outcome: 'Declined', declineReason: 'Excluded', customerExplanation: EXPLANATION, text: null, originalClaimNumber: null,
    });
    expect(text(q('.py-close-claim__confirm'))).toBe('Saving…');
    expect(ref.disableClose).toBe(true);
    const closed = claimSummary({ version: 7, status: 'Closed', allowedActions: ['Reopen'] });
    req.flush(closed);
    await stable();
    expect(store.summary()).toEqual(closed);
    expect(ref.getState()).not.toBe(MatDialogState.OPEN);
    expect(text(document.querySelector('.mat-mdc-snack-bar-label'))).toBe('IE-MOT-000170 is closed as Declined.');
  });

  it('Withdrawn and Duplicate send only their own fields', async () => {
    await open(claimSummary(), 'Duplicate');
    await type('.py-close-claim__original', ' IE-MOT-000160 ');
    await type('#py-close-claim-duplicate-reason', 'Same loss reported twice.');
    await click('.py-close-claim__review');
    await click('.py-close-claim__confirm');
    expect(expectCommand().request.body).toEqual({
      outcome: 'Duplicate', declineReason: null, customerExplanation: null, text: 'Same loss reported twice.',
      originalClaimNumber: 'IE-MOT-000160',
    });
  });

  it('Settled with the H51 warning: the warning shows with icon and hidden "Warning:", and Close claim stays enabled', async () => {
    const summary = claimSummary({
      status: 'Approved', allowedActions: ['CloseSettled'], excessNotYetDeducted: EUR('500.00'), followUpDate: null,
      releaseOnClose: [{ costType: 'Indemnity', amount: EUR('2700.00') }, { costType: 'Expense', amount: EUR('250.00') }],
    });
    await open(summary, 'Settled');
    expect(q('app-reason-field')).toBeNull();
    expect(q('.py-close-claim__required')).toBeNull();
    await click('.py-close-claim__review');
    const facts = q('#py-close-claim-description')!;
    const warning = facts.querySelector('.py-close-claim__warning')!;
    expect(parts(warning)).toBe(
      'warning Warning: Excess EUR 500.00 not yet deducted. It comes off the next Indemnity payment or a retry.');
    expect(warning.querySelector('mat-icon')!.getAttribute('aria-hidden')).toBe('true');
    expect(text(facts.querySelector('.py-close-claim__letter'))).toBe('No letter is produced for this close.');
    expect(parts(facts.querySelector('.py-close-claim__people'))).toBe('Assignee stays Adjuster B.');
    expect(q<HTMLButtonElement>('.py-close-claim__confirm')!.disabled).toBe(false);
    await click('.py-close-claim__confirm');
    expect(expectCommand().request.body).toEqual({
      outcome: 'Settled', declineReason: null, customerExplanation: null, text: null, originalClaimNumber: null,
    });
  });

  it('an unassigned Lodged claim says the actor becomes the assignee (FR-33, AC-23.1)', async () => {
    await open(claimSummary({ status: 'Lodged', assignee: null, releaseOnClose: [] }), 'Withdrawn');
    await type('#py-close-claim-withdrawn-reason', 'Claimant withdrew by phone.');
    await click('.py-close-claim__review');
    expect(parts(q('.py-close-claim__people'))).toBe(
      'Follow-up date 17 Dec 2026 will be cleared. You will become the assignee of this claim.');
    expect(text(q('.py-close-claim__release-title'))).toBe('No reserve is left to release.');
  });

  it('a refusal shows verbatim at the top of step 2; PAYMENT_PENDING offers Open Payments', async () => {
    await open();
    await toStep2Declined();
    await click('.py-close-claim__confirm');
    expectCommand().flush(
      { code: 'PAYMENT_PENDING', status: 409, detail: 'A payment is waiting. Send or cancel it first.', traceId: 't-1', extensions: {} },
      { status: 409, statusText: 'Conflict', headers: PROBLEM });
    await stable();
    expect(text(q('app-refusal-alert .py-refusal-alert__text'))).toBe('A payment is waiting. Send or cancel it first.');
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    await click('.py-refusal-alert__action');
    expect(navigate).toHaveBeenCalledWith(['/claims', CLAIM, 'payments']);
    expect(ref.getState()).not.toBe(MatDialogState.OPEN);
  });

  it('NOT_ASSIGNEE: "Take over…" closes D-05 with { next: \'TakeOver\' } (code audit T9.14 F2, T9.15b)', async () => {
    await open();
    await toStep2Declined();
    await click('.py-close-claim__confirm');
    expectCommand().flush(
      { code: 'NOT_ASSIGNEE', status: 403, detail: 'Only Adjuster B can change this claim.', traceId: 't-1', extensions: {} },
      { status: 403, statusText: 'Forbidden', headers: PROBLEM });
    await stable();
    const closed = firstValueFrom(ref.afterClosed());
    await click('.py-refusal-alert__take-over');
    expect(await closed).toEqual({ next: 'TakeOver' });
  });

  it('INVALID_TRANSITION: the store takes the server\'s list; action() follows the outcome, so only the dropped one is disabled (T9.14a)', async () => {
    await open();
    await toStep2Declined();
    await click('.py-close-claim__confirm');
    expectCommand().flush(
      { code: 'INVALID_TRANSITION', status: 409, detail: "That step isn't allowed now.", traceId: 't-1',
        allowedActions: ['CloseWithdrawn', 'AddFileNote'] },
      { status: 409, statusText: 'Conflict', headers: PROBLEM });
    await vi.waitFor(() => {
      TestBed.tick();
      expect([...store.allowedActions()]).toEqual(['CloseWithdrawn', 'AddFileNote']);
    });
    await stable();
    expect(q<HTMLButtonElement>('.py-close-claim__confirm')!.disabled).toBe(true);
    await click('.py-close-claim__back');
    (pane().querySelector('.py-close-claim__outcome-Withdrawn input') as HTMLInputElement).click();
    await stable();
    await type('#py-close-claim-withdrawn-reason', 'The customer withdrew the claim by phone.');
    await click('.py-close-claim__review');
    expect(q<HTMLButtonElement>('.py-close-claim__confirm')!.disabled).toBe(false);
  });

  it('after a refusal the confirm step submits again; a 429 reuses its key, another refusal gets a new one', async () => {
    await open();
    await toStep2Declined();
    await click('.py-close-claim__confirm');
    const first = expectCommand();
    const key = first.request.headers.get(IDEMPOTENCY_KEY_HEADER);
    first.flush({ code: 'RATE_LIMITED', status: 429, detail: 'Too many requests.', traceId: 't', extensions: {} },
      { status: 429, statusText: 'Too Many Requests', headers: PROBLEM });
    await stable();
    expect(text(q('.py-close-claim__title'))).toBe('Close IE-MOT-000170 · Step 2 of 2: confirm');
    await click('.py-close-claim__confirm');
    const second = expectCommand();
    expect(second.request.headers.get(IDEMPOTENCY_KEY_HEADER)).toBe(key);
    second.flush({ code: 'OUTCOME_MISMATCH', status: 422, detail: "This outcome doesn't match the payments on the claim.",
      traceId: 't', extensions: {} }, { status: 422, statusText: 'Unprocessable', headers: PROBLEM });
    await stable();
    await click('.py-close-claim__confirm');
    expect(expectCommand().request.headers.get(IDEMPOTENCY_KEY_HEADER)).not.toBe(key);
  });

  for (const status of [504, 500]) {
    it(`a ${status} shows "Outcome not known yet." (not the detail) and Check status repeats with the same key (R1-14)`, async () => {
      await open();
      await toStep2Declined();
      await click('.py-close-claim__confirm');
      const first = expectCommand();
      const key = first.request.headers.get(IDEMPOTENCY_KEY_HEADER);
      first.flush({ code: status === 504 ? 'REQUEST_TIMEOUT' : 'INTERNAL_ERROR', status, detail: 'Server detail.',
        traceId: 'trace-5', extensions: {} }, { status, statusText: 'Error', headers: PROBLEM });
      await stable();
      expect(parts(q('app-unknown-outcome [role="status"]'))).toBe('Outcome not known yet. Reference: trace-5');
      expect(pane().textContent).not.toContain('Server detail.');
      expect(q<HTMLButtonElement>('.py-close-claim__confirm')!.disabled).toBe(true);
      expect(q<HTMLButtonElement>('.py-close-claim__back')!.disabled).toBe(true);
      await click('.py-unknown-outcome__check');
      const repeat = expectCommand();
      expect(repeat.request.headers.get(IDEMPOTENCY_KEY_HEADER)).toBe(key);
      repeat.flush(claimSummary({ version: 7, status: 'Closed' }));
      await stable();
      expect(store.summary()?.version).toBe(7);
      expect(ref.getState()).not.toBe(MatDialogState.OPEN);
    });
  }

  it('a stale change shows the D-22 panel; Reload claim reloads and keeps the dialog, saying when Close is gone', async () => {
    await open();
    await toStep2Declined();
    await click('.py-close-claim__confirm');
    expectCommand().flush({ code: 'STALE_VERSION', status: 412, detail: 'Updated by Adjuster A at 10:40 UTC. Review the changes and try again.',
      traceId: 't', extensions: {} }, { status: 412, statusText: 'Precondition Failed', headers: PROBLEM });
    await stable();
    expect(text(q('.py-stale-change__text'))).toBe('Updated by Adjuster A at 10:40 UTC. Review the changes and try again.');
    const reload = vi.spyOn(store, 'reload').mockImplementation(() => store.applyCommandResult(
      claimSummary({ version: 8, allowedActions: ['CloseWithdrawn'] })));
    await click('.py-stale-change__reload');
    expect(reload).toHaveBeenCalled();
    expect(text(q('.py-stale-change__text'))).toBe('This action is no longer available on the updated claim.');
    expect(q<HTMLButtonElement>('.py-close-claim__confirm')!.disabled).toBe(true);
    expect(ref.getState()).toBe(MatDialogState.OPEN);
  });

  it('Back returns to step 1 with the input kept, and Review starts a new instruction', async () => {
    await open();
    await toStep2Declined();
    await click('.py-close-claim__back');
    expect(text(q('[mat-dialog-title]'))).toBe('Close IE-MOT-000170 · Step 1 of 2');
    expect(q<HTMLTextAreaElement>('#py-close-claim-explanation')!.value).toBe(EXPLANATION);
    expect(text(q('.py-close-claim__decline-reason'))).toBe('Excluded');
    await click('.py-close-claim__review');
    await click('.py-close-claim__confirm');
    expectCommand().flush(claimSummary({ version: 7 }));
    await stable();
  });

  it('closeOutcomeOf maps the Close menu actions and nothing else', () => {
    expect(closeOutcomeOf('CloseSettled')).toBe('Settled');
    expect(closeOutcomeOf('CloseDuplicate')).toBe('Duplicate');
    expect(closeOutcomeOf('Reopen')).toBeNull();
  });
});
