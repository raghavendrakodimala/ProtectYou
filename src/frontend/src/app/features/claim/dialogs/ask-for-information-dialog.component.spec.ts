import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { Injector } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { MatDialog, MatDialogRef, MatDialogState } from '@angular/material/dialog';
import { MatSnackBar } from '@angular/material/snack-bar';
import { provideRouter } from '@angular/router';
import { apiPaths } from '../../../core/api/api-paths';
import { IDEMPOTENCY_KEY_HEADER, IF_MATCH_HEADER } from '../../../core/command/idempotency';
import en from '../../../core/i18n/messages/en.json';
import { ClaimSummary, CostTypeFigures, Money } from '../../../core/models/api.models';
import { ReferenceStore } from '../../../core/reference/reference.store';
import { problemInterceptor } from '../../../core/session/problem.interceptor';
import { ClaimStore } from '../claim.store';
import { AskForInformationDialogComponent } from './ask-for-information-dialog.component';
import { ClaimDialogResult } from './claim-command-dialog';
import { moneyStub } from '../../../testing/reference-stub';

const CLAIM = 'UK-MOT-000123';
const URL = apiPaths.askForInformation(CLAIM);
const REASON = 'Need police report for theft';

const GBP = (amount: string): Money => ({ amount, currency: 'GBP' });
const figures = (): CostTypeFigures => ({
  reserve: GBP('0.00'), paid: GBP('0.00'), waiting: GBP('0.00'), outstanding: GBP('0.00'),
  availableToPay: GBP('0.00'), incurred: GBP('0.00'), floor: GBP('0.00'),
});

/** E11 fixture: an InAssessment claim of Adjuster A; business today 15 Dec 2026. */
function claimSummary(overrides: Partial<ClaimSummary> = {}): ClaimSummary {
  return {
    claimNumber: CLAIM, version: 7, businessToday: '2026-12-15', status: 'InAssessment', outcome: null, closure: null,
    assignee: { id: 'a-1', displayName: 'Adjuster A' }, followUpDate: null, reopenCount: 0,
    reportedAt: '2026-12-05T09:14:00Z', ageDays: 10,
    loss: { description: 'Theft', dateOfLoss: '2026-12-03', location: 'Leeds' },
    policy: {
      policyNumber: 'MOT-UK-778812', line: 'Motor', market: 'UK', currency: 'GBP', inceptionDate: '2026-01-01',
      expiryDate: '2026-12-31', cancellationDate: null, excess: GBP('500.00'), remainingExcess: GBP('500.00'),
      sumInsured: null, policyholderName: 'Jane Doe',
    },
    claimant: { id: '6f1c2a9e-3b4d-4e5f-8a7b-0c1d2e3f4a5b', name: 'Jane Doe', phone: '+44 7700 900123', email: 'jane.doe@example.test', address: '12 Elm Row' },
    riskObject: { kind: 'Vehicle', registration: 'AB12 CDE', make: 'Ford', model: 'Focus', address: null },
    financials: { indemnity: figures(), expense: figures(), total: figures() },
    sectionCounts: { payments: 0, documents: 0, messages: 0, fileNotes: 0, letters: 0 },
    flags: ['NoFollowUpDate'], coverageAlert: false, coverageOverridden: false, excessNotYetDeducted: null, surveyorAdvisory: false,
    allowedActions: ['AskForInformation', 'Approve', 'SetReserve', 'SetFollowUpDate', 'AddFileNote'],
    releaseOnClose: [], payments: [], lastChange: null,
    ...overrides,
  };
}

/** E03 stand-in: the reason rule 10–1000 and GBP with 2 minor units. */
const REFERENCE = {
  reasonRule: () => ({ min: 10, max: 1000 }),
  noteTextRule: () => ({ min: 1, max: 4000 }),
  messageTextRule: () => ({ min: 1, max: 4000 }),
  ...moneyStub((currency: string) => (currency === 'GBP' ? 2 : undefined)),
};

const problem = (status: number, code: string, detail: string) =>
  ({ type: 'about:blank', title: 'Title', status, detail, code, traceId: 'trace-7' });
const refuse = (req: TestRequest, status: number, code: string, detail: string) =>
  req.flush(problem(status, code, detail), { status, statusText: 'Error', headers: { 'Content-Type': 'application/problem+json' } });

describe('AskForInformationDialogComponent (D-02)', () => {
  let controller: HttpTestingController;
  let store: ClaimStore;
  let ref: MatDialogRef<AskForInformationDialogComponent, ClaimDialogResult>;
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
    controller.verify();
  });

  const settle = async () => {
    for (let i = 0; i < 3; i++) {
      await new Promise((resolve) => setTimeout(resolve));
      TestBed.tick();
    }
  };
  /** The page loaded the claim (E11) and D-02 is opened through its helper. */
  /**
   * Gate stability ruling (T9.14b): CDK autoFocus moves the dialog's initial focus after the open animation,
   * so the test acts only once that focus has landed inside this dialog (a user cannot act sooner).
   */
  const initialFocus = () => vi.waitFor(() => {
    TestBed.tick();
    expect(document.getElementById(ref.id)?.contains(document.activeElement)).toBe(true);
  });
  const open = async (summary = claimSummary()) => {
    store.claimNumber.set(CLAIM);
    TestBed.tick();
    controller.expectOne(apiPaths.claim(CLAIM)).flush(summary);
    await settle();
    ref = AskForInformationDialogComponent.open(TestBed.inject(MatDialog), { injector: TestBed.inject(Injector) });
    await settle();
    await initialFocus();
  };
  const pane = () => document.querySelector('.cdk-overlay-container app-ask-for-information-dialog') as HTMLElement;
  const text = (el: Element | null | undefined) => el?.textContent?.replace(/\s+/g, ' ').trim();
  const reasonInput = () => pane().querySelector('textarea') as HTMLTextAreaElement;
  const dateInput = () => pane().querySelector('app-follow-up-date-field input') as HTMLInputElement;
  const confirm = () => pane().querySelector('.py-status-dialog__confirm') as HTMLButtonElement;
  const cancel = () => pane().querySelector('.py-status-dialog__cancel') as HTMLButtonElement;
  const type = (input: HTMLInputElement | HTMLTextAreaElement, value: string) => {
    input.value = value;
    input.dispatchEvent(new Event('input'));
  };
  const fillValid = async (date = '22 Dec 2026') => {
    type(reasonInput(), REASON);
    type(dateInput(), date);
    await settle();
  };

  it('shows the title with the claim number, the lead, both fields, the helper and "* Required" (wireframe d-02)', async () => {
    await open();
    expect(text(pane().querySelector('[mat-dialog-title]'))).toBe('Ask for information UK-MOT-000123');
    expect(text(pane().querySelector('.py-status-dialog__lead'))).toBe(
      'The claim moves to Awaiting information until the information arrives.');
    const labels = [...pane().querySelectorAll('mat-label')].map((l) => text(l));
    expect(labels).toEqual([en.claim.dialogs.askForInformation.reason, en.claim.dialogs.followUpDate.label]);
    expect(text(pane().querySelector('app-follow-up-date-field mat-hint'))).toBe('Today or later (today is 15 Dec 2026, UTC)');
    expect(dateInput().required).toBe(true);
    expect(text(pane().querySelector('.py-status-dialog__required'))).toBe('* Required');
    expect(text(cancel())).toBe('Cancel');
    expect(text(confirm())).toBe('Ask for information');
    const container = document.querySelector('mat-dialog-container')!;
    expect(container.getAttribute('aria-labelledby')).toBe('py-ask-for-information-title');
    expect(container.getAttribute('aria-describedby')).toBe('py-ask-for-information-lead');
  });

  it('prefills the claim\'s follow-up date when it is today or later (OQ-UI-20)', async () => {
    await open(claimSummary({ followUpDate: '2026-12-20' }));
    expect(dateInput().value).toBe('20 Dec 2026');
  });

  it('leaves the date empty when the claim\'s follow-up date is before business today (OQ-UI-20)', async () => {
    await open(claimSummary({ followUpDate: '2026-12-10' }));
    expect(dateInput().value).toBe('');
  });

  it('a submit with errors shows the error summary with the count, focuses it and sends nothing (§9.7, AC-17.2)', async () => {
    await open();
    confirm().click();
    await settle();
    const summary = pane().querySelector('.py-error-summary') as HTMLElement;
    expect(summary.getAttribute('role')).toBe('alert');
    expect(text(summary.querySelector('.py-error-summary__title'))).toBe('✕ 2 fields need attention');
    expect([...summary.querySelectorAll('a')].map((a) => text(a))).toEqual([
      'Give a reason of 10–1000 characters.', 'A follow-up date is required.',
    ]);
    expect(document.activeElement).toBe(summary);
    const errors = [...pane().querySelectorAll('mat-error')].map((e) => text(e));
    expect(errors).toEqual(['Give a reason of 10–1000 characters.', 'A follow-up date is required.']);
    (summary.querySelectorAll('a')[1] as HTMLAnchorElement).click();
    expect(document.activeElement).toBe(dateInput());
    controller.expectNone(URL);
  });

  it('one remaining error is counted in the singular form', async () => {
    await open();
    type(reasonInput(), REASON);
    confirm().click();
    await settle();
    expect(text(pane().querySelector('.py-error-summary__title'))).toBe('✕ 1 field needs attention');
    controller.expectNone(URL);
  });

  it('a typed date before business today shows "The follow-up date must be today or later." (AC-17.3, EC-30)', async () => {
    await open();
    await fillValid('14 Dec 2026');
    confirm().click();
    await settle();
    expect(text(pane().querySelector('app-follow-up-date-field mat-error'))).toBe('The follow-up date must be today or later.');
    expect(text(pane().querySelector('.py-error-summary a'))).toBe('The follow-up date must be today or later.');
    controller.expectNone(URL);
  });

  it('sends E24 with If-Match and a key; the success applies the summary, shows the snackbar and closes', async () => {
    await open();
    await fillValid();
    confirm().click();
    const req = controller.expectOne(URL);
    expect(req.request.method).toBe('POST');
    expect(req.request.headers.get(IF_MATCH_HEADER)).toBe('"7"');
    expect(req.request.headers.get(IDEMPOTENCY_KEY_HEADER)).toBeTruthy();
    expect(req.request.body).toEqual({ reason: REASON, followUpDate: '2026-12-22' });
    const updated = claimSummary({ version: 8, status: 'AwaitingInformation', followUpDate: '2026-12-22' });
    req.flush(updated);
    await settle();
    expect(store.summary()).toEqual(updated);
    expect(store.baseVersion()).toBe(8);
    expect(snack).toHaveBeenCalledWith('Information requested. Follow-up 22 Dec 2026.', undefined,
      { duration: 5000, politeness: 'polite' });
    expect(ref.getState()).not.toBe(MatDialogState.OPEN);
  });

  it('while in flight: "Saving…", primary and Cancel disabled, aria-busy, Escape does not close (§3.3, M-07)', async () => {
    await open();
    await fillValid();
    confirm().click();
    await settle();
    expect(text(confirm())).toBe('Saving…');
    expect(confirm().disabled).toBe(true);
    expect(cancel().disabled).toBe(true);
    expect(pane().querySelector('mat-dialog-content')?.getAttribute('aria-busy')).toBe('true');
    expect(ref.disableClose).toBe(true);
    controller.expectOne(URL).flush(claimSummary({ version: 8, status: 'AwaitingInformation' }));
    await settle();
  });

  it('a refusal shows the server detail verbatim at the top, keeps the input, and the primary submits again', async () => {
    await open();
    await fillValid();
    confirm().click();
    refuse(controller.expectOne(URL), 409, 'INVALID_TRANSITION', "That step isn't allowed from Approved.");
    await settle();
    expect(text(pane().querySelector('.py-refusal-alert__text'))).toBe("That step isn't allowed from Approved.");
    expect(document.activeElement).toBe(pane().querySelector('.py-refusal-alert'));
    expect(reasonInput().value).toBe(REASON);
    expect(ref.getState()).toBe(MatDialogState.OPEN);
    confirm().click();
    const again = controller.expectOne(URL);
    expect(again.request.body).toEqual({ reason: REASON, followUpDate: '2026-12-22' });
    again.flush(claimSummary({ version: 8, status: 'AwaitingInformation' }));
    await settle();
  });

  it('NOT_ASSIGNEE offers "Take over…", which closes the dialog asking for D-08 (code audit T9.14 F2, T9.15b)', async () => {
    await open();
    await fillValid();
    confirm().click();
    refuse(controller.expectOne(URL), 403, 'NOT_ASSIGNEE', 'Only Adjuster B can change this claim.');
    await settle();
    expect(text(pane().querySelector('.py-refusal-alert__text'))).toBe('Only Adjuster B can change this claim.');
    const results: (ClaimDialogResult | undefined)[] = [];
    ref.afterClosed().subscribe((result) => results.push(result));
    (pane().querySelector('.py-refusal-alert__take-over') as HTMLButtonElement).click();
    await vi.waitFor(() => {
      TestBed.tick();
      expect(results).toEqual([{ next: 'TakeOver' }]);
    });
    controller.expectNone(URL);
    // The claim is read again so D-08 names the current assignee.
    controller.expectOne(apiPaths.claim(CLAIM)).flush(claimSummary({ version: 9 }));
  });

  it('STALE_VERSION shows the D-22 panel; Reload claim keeps the input; an action no longer allowed is said', async () => {
    await open();
    await fillValid();
    confirm().click();
    refuse(controller.expectOne(URL), 412, 'STALE_VERSION', 'Updated by Adjuster B at 10:15 UTC. Review the changes and try again.');
    await settle();
    expect(text(pane().querySelector('.py-stale-change__text'))).toBe(
      'Updated by Adjuster B at 10:15 UTC. Review the changes and try again.');
    (pane().querySelector('.py-stale-change__reload') as HTMLButtonElement).click();
    TestBed.tick();
    controller.expectOne(apiPaths.claim(CLAIM)).flush(claimSummary({ version: 9, status: 'AwaitingInformation', allowedActions: [] }));
    await settle();
    expect(text(pane().querySelector('.py-stale-change__text'))).toBe('This action is no longer available on the updated claim.');
    expect(reasonInput().value).toBe(REASON);
    expect(confirm().disabled).toBe(true);
  });

  it('after Reload claim with the action still allowed, the next submit sends the reloaded version', async () => {
    await open();
    await fillValid();
    confirm().click();
    refuse(controller.expectOne(URL), 412, 'STALE_VERSION', 'Updated by Adjuster B at 10:15 UTC. Review the changes and try again.');
    await settle();
    (pane().querySelector('.py-stale-change__reload') as HTMLButtonElement).click();
    TestBed.tick();
    controller.expectOne(apiPaths.claim(CLAIM)).flush(claimSummary({ version: 9 }));
    await settle();
    expect(confirm().disabled).toBe(false);
    confirm().click();
    const req = controller.expectOne(URL);
    expect(req.request.headers.get(IF_MATCH_HEADER)).toBe('"9"');
    req.flush(claimSummary({ version: 10, status: 'AwaitingInformation' }));
    await settle();
  });

  it('a 504 shows "Outcome not known yet." (not the detail) with the reference; Check status reuses the key (R1-14)', async () => {
    await open();
    await fillValid();
    confirm().click();
    const first = controller.expectOne(URL);
    const key = first.request.headers.get(IDEMPOTENCY_KEY_HEADER);
    refuse(first, 504, 'REQUEST_TIMEOUT', 'The request took too long. Use Check again.');
    await settle();
    expect(text(pane().querySelector('.py-unknown-outcome__message'))).toBe('Outcome not known yet.');
    expect(text(pane().querySelector('.py-unknown-outcome__reference'))).toBe('Reference: trace-7');
    expect(pane().textContent).not.toContain('The request took too long');
    expect(confirm().disabled).toBe(true);
    (pane().querySelector('.py-unknown-outcome__check') as HTMLButtonElement).click();
    const retry = controller.expectOne(URL);
    expect(retry.request.headers.get(IDEMPOTENCY_KEY_HEADER)).toBe(key);
    retry.flush(claimSummary({ version: 8, status: 'AwaitingInformation', followUpDate: '2026-12-22' }));
    await settle();
    expect(store.baseVersion()).toBe(8);
    expect(ref.getState()).not.toBe(MatDialogState.OPEN);
  });

  it('Cancel closes without a request', async () => {
    await open();
    cancel().click();
    await settle();
    expect(ref.getState()).not.toBe(MatDialogState.OPEN);
    controller.expectNone(URL);
  });
});
