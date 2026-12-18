import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { Injector } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { MatDialog, MatDialogRef, MatDialogState } from '@angular/material/dialog';
import { MatSnackBar } from '@angular/material/snack-bar';
import { provideRouter } from '@angular/router';
import { apiPaths } from '../../../core/api/api-paths';
import { IDEMPOTENCY_KEY_HEADER, IF_MATCH_HEADER } from '../../../core/command/idempotency';
import { ClaimSummary, CostTypeFigures, Money } from '../../../core/models/api.models';
import { ReferenceStore } from '../../../core/reference/reference.store';
import { problemInterceptor } from '../../../core/session/problem.interceptor';
import { ClaimStore } from '../claim.store';
import { BackToAssessmentDialogComponent } from './back-to-assessment-dialog.component';
import { ClaimDialogResult } from './claim-command-dialog';
import { moneyStub } from '../../../testing/reference-stub';

const CLAIM = 'UK-MOT-000123';
const URL = apiPaths.backToAssessment(CLAIM);
const REASON = 'New evidence on liability received';

const GBP = (amount: string): Money => ({ amount, currency: 'GBP' });
const figures = (): CostTypeFigures => ({
  reserve: GBP('0.00'), paid: GBP('0.00'), waiting: GBP('0.00'), outstanding: GBP('0.00'),
  availableToPay: GBP('0.00'), incurred: GBP('0.00'), floor: GBP('0.00'),
});

/** E11 fixture: an Approved claim of Adjuster A. */
function claimSummary(overrides: Partial<ClaimSummary> = {}): ClaimSummary {
  return {
    claimNumber: CLAIM, version: 12, businessToday: '2026-12-15', status: 'Approved', outcome: null, closure: null,
    assignee: { id: 'a-1', displayName: 'Adjuster A' }, followUpDate: '2026-12-20', reopenCount: 0,
    reportedAt: '2026-12-05T09:14:00Z', ageDays: 10,
    loss: { description: 'Collision', dateOfLoss: '2026-12-03', location: 'Leeds' },
    policy: {
      policyNumber: 'MOT-UK-778812', line: 'Motor', market: 'UK', currency: 'GBP', inceptionDate: '2026-01-01',
      expiryDate: '2026-12-31', cancellationDate: null, excess: GBP('500.00'), remainingExcess: GBP('500.00'),
      sumInsured: null, policyholderName: 'Jane Doe',
    },
    claimant: { id: '6f1c2a9e-3b4d-4e5f-8a7b-0c1d2e3f4a5b', name: 'Jane Doe', phone: '+44 7700 900123', email: 'jane.doe@example.test', address: '12 Elm Row' },
    riskObject: { kind: 'Vehicle', registration: 'AB12 CDE', make: 'Ford', model: 'Focus', address: null },
    financials: { indemnity: figures(), expense: figures(), total: figures() },
    sectionCounts: { payments: 0, documents: 0, messages: 0, fileNotes: 0, letters: 0 },
    flags: [], coverageAlert: false, coverageOverridden: false, excessNotYetDeducted: null, surveyorAdvisory: false,
    allowedActions: ['BackToAssessment', 'SetReserve', 'SetFollowUpDate', 'CloseSettled', 'AddFileNote'],
    releaseOnClose: [], payments: [], lastChange: null,
    ...overrides,
  };
}

const REFERENCE = {
  reasonRule: () => ({ min: 10, max: 1000 }),
  noteTextRule: () => ({ min: 1, max: 4000 }),
  messageTextRule: () => ({ min: 1, max: 4000 }),
  ...moneyStub((currency: string) => (currency === 'GBP' ? 2 : undefined)),
};

const refuse = (req: TestRequest, status: number, code: string, detail: string) =>
  req.flush({ type: 'about:blank', title: 'Title', status, detail, code, traceId: 'trace-6' },
    { status, statusText: 'Error', headers: { 'Content-Type': 'application/problem+json' } });

describe('BackToAssessmentDialogComponent (D-06)', () => {
  let controller: HttpTestingController;
  let store: ClaimStore;
  let ref: MatDialogRef<BackToAssessmentDialogComponent, ClaimDialogResult>;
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
  /**
   * Gate stability ruling (T9.14b): CDK autoFocus moves the dialog's initial focus after the open animation,
   * so the test acts only once that focus has landed inside this dialog (a user cannot act sooner).
   */
  const initialFocus = () => vi.waitFor(() => {
    TestBed.tick();
    expect(document.getElementById(ref.id)?.contains(document.activeElement)).toBe(true);
  });
  const open = async (summary = claimSummary()) => {
    store.applyCommandResult(summary);
    ref = BackToAssessmentDialogComponent.open(TestBed.inject(MatDialog), { injector: TestBed.inject(Injector) });
    await settle();
    await initialFocus();
  };
  const pane = () => document.querySelector('.cdk-overlay-container app-back-to-assessment-dialog') as HTMLElement;
  const text = (el: Element | null | undefined) => el?.textContent?.replace(/\s+/g, ' ').trim();
  const confirm = () => pane().querySelector('.py-status-dialog__confirm') as HTMLButtonElement;
  const typeReason = async (value: string) => {
    const input = pane().querySelector('textarea') as HTMLTextAreaElement;
    input.value = value;
    input.dispatchEvent(new Event('input'));
    await settle();
  };

  it('shows the title, the lead, the required Reason and the buttons', async () => {
    await open();
    expect(text(pane().querySelector('[mat-dialog-title]'))).toBe('Back to assessment UK-MOT-000123');
    expect(text(pane().querySelector('.py-status-dialog__lead'))).toBe('The claim moves back to In assessment.');
    expect(text(pane().querySelector('mat-label'))).toBe('Reason');
    expect(text(pane().querySelector('mat-hint'))).toBe('10–1000 characters');
    expect(text(pane().querySelector('.py-status-dialog__required'))).toBe('* Required');
    expect([...pane().querySelectorAll('button')].map((b) => text(b))).toEqual(['Cancel', 'Move back to assessment']);
  });

  it('a short reason shows the summary and sends nothing (FR-39)', async () => {
    await open();
    await typeReason('Too short');
    confirm().click();
    await settle();
    expect(text(pane().querySelector('.py-error-summary a'))).toBe('Give a reason of 10–1000 characters.');
    controller.expectNone(URL);
  });

  it('sends E27 ReasonRequest with If-Match; the success applies, snackbar, closes', async () => {
    await open();
    await typeReason(REASON);
    confirm().click();
    const req = controller.expectOne(URL);
    expect(req.request.headers.get(IF_MATCH_HEADER)).toBe('"12"');
    expect(req.request.body).toEqual({ reason: REASON });
    const back = claimSummary({ version: 13, status: 'InAssessment', allowedActions: ['Approve'] });
    req.flush(back);
    await settle();
    expect(store.summary()).toEqual(back);
    expect(snack).toHaveBeenCalledWith('UK-MOT-000123 is back In assessment.', undefined, { duration: 5000, politeness: 'polite' });
    expect(ref.getState()).not.toBe(MatDialogState.OPEN);
  });

  it('PAYMENT_PENDING shows the server detail verbatim; a 429 keeps the key for the next submit', async () => {
    await open();
    await typeReason(REASON);
    confirm().click();
    refuse(controller.expectOne(URL), 409, 'PAYMENT_PENDING', 'A payment is waiting to be sent. Send or cancel it first.');
    await settle();
    expect(text(pane().querySelector('.py-refusal-alert__text'))).toBe('A payment is waiting to be sent. Send or cancel it first.');
    confirm().click();
    const rateLimited = controller.expectOne(URL);
    const key = rateLimited.request.headers.get(IDEMPOTENCY_KEY_HEADER);
    refuse(rateLimited, 429, 'RATE_LIMITED', 'Too many requests. Wait a moment and try again.');
    await settle();
    expect(text(pane().querySelector('.py-refusal-alert__text'))).toBe('Too many requests. Wait a moment and try again.');
    confirm().click();
    const again = controller.expectOne(URL);
    expect(again.request.headers.get(IDEMPOTENCY_KEY_HEADER)).toBe(key);
    again.flush(claimSummary({ version: 13, status: 'InAssessment' }));
    await settle();
  });

  it('a network failure shows the unknown-outcome display without a reference line', async () => {
    await open();
    await typeReason(REASON);
    confirm().click();
    controller.expectOne(URL).error(new ProgressEvent('error'), { status: 0, statusText: '' });
    await settle();
    expect(text(pane().querySelector('.py-unknown-outcome__message'))).toBe('Outcome not known yet.');
    expect(pane().querySelector('.py-unknown-outcome__reference')).toBeNull();
    expect(confirm().disabled).toBe(true);
  });
});
