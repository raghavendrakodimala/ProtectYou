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
import { FollowUpDateDialogComponent } from './follow-up-date-dialog.component';
import { ClaimDialogResult } from './claim-command-dialog';
import { moneyStub } from '../../../testing/reference-stub';

const CLAIM = 'UK-MOT-000123';
const URL = apiPaths.followUpDate(CLAIM);

const GBP = (amount: string): Money => ({ amount, currency: 'GBP' });
const figures = (): CostTypeFigures => ({
  reserve: GBP('0.00'), paid: GBP('0.00'), waiting: GBP('0.00'), outstanding: GBP('0.00'),
  availableToPay: GBP('0.00'), incurred: GBP('0.00'), floor: GBP('0.00'),
});

/** E11 fixture: an InAssessment claim of Adjuster A; business today 15 Dec 2026. */
function claimSummary(overrides: Partial<ClaimSummary> = {}): ClaimSummary {
  return {
    claimNumber: CLAIM, version: 3, businessToday: '2026-12-15', status: 'InAssessment', outcome: null, closure: null,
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
    financials: { indemnity: figures(), expense: figures(), total: figures() },
    sectionCounts: { payments: 0, documents: 0, messages: 0, fileNotes: 0, letters: 0 },
    flags: ['NoFollowUpDate'], coverageAlert: false, coverageOverridden: false, excessNotYetDeducted: null, surveyorAdvisory: false,
    allowedActions: ['AskForInformation', 'Approve', 'SetFollowUpDate', 'AddFileNote'],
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
  req.flush({ type: 'about:blank', title: 'Title', status, detail, code, traceId: 'trace-18' },
    { status, statusText: 'Error', headers: { 'Content-Type': 'application/problem+json' } });

describe('FollowUpDateDialogComponent (D-18)', () => {
  let controller: HttpTestingController;
  let store: ClaimStore;
  let ref: MatDialogRef<FollowUpDateDialogComponent, ClaimDialogResult>;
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
    ref = FollowUpDateDialogComponent.open(TestBed.inject(MatDialog), { injector: TestBed.inject(Injector) });
    await settle();
    await initialFocus();
  };
  const pane = () => document.querySelector('.cdk-overlay-container app-follow-up-date-dialog') as HTMLElement;
  const text = (el: Element | null | undefined) => el?.textContent?.replace(/\s+/g, ' ').trim();
  const dateInput = () => pane().querySelector('input') as HTMLInputElement;
  const confirm = () => pane().querySelector('.py-status-dialog__confirm') as HTMLButtonElement;
  const typeDate = async (value: string) => {
    dateInput().value = value;
    dateInput().dispatchEvent(new Event('input'));
    await settle();
  };

  it('shows the title, the date field with its helper and calendar button, and no reason field (AC-26.1)', async () => {
    await open();
    expect(text(pane().querySelector('[mat-dialog-title]'))).toBe('Set follow-up date UK-MOT-000123');
    expect(text(pane().querySelector('mat-label'))).toBe('Follow-up date');
    expect(text(pane().querySelector('mat-hint'))).toBe('Today or later (today is 15 Dec 2026, UTC)');
    expect(pane().querySelector('textarea')).toBeNull();
    expect(pane().querySelector('mat-datepicker-toggle button')?.getAttribute('aria-label')).toBe(en.common.datepicker.openCalendar);
    expect([...pane().querySelectorAll('mat-dialog-actions button')].map((b) => text(b))).toEqual(['Cancel', 'Set follow-up date']);
    expect(document.querySelector('mat-dialog-container')?.getAttribute('aria-labelledby')).toBe('py-follow-up-date-title');
  });

  it('starts with the claim\'s current follow-up date when it is today or later, shown as "20 Dec 2026"', async () => {
    await open(claimSummary({ followUpDate: '2026-12-20' }));
    expect(dateInput().value).toBe('20 Dec 2026');
  });

  it('an empty date shows "A follow-up date is required." and sends nothing', async () => {
    await open();
    confirm().click();
    await settle();
    expect(text(pane().querySelector('mat-error'))).toBe('A follow-up date is required.');
    expect(text(pane().querySelector('.py-error-summary__title'))).toBe('✕ 1 field needs attention');
    controller.expectNone(URL);
  });

  it('a past date (business today, not the browser date) shows the EC-30 message and sends nothing', async () => {
    await open();
    await typeDate('14 Dec 2026');
    confirm().click();
    await settle();
    expect(text(pane().querySelector('mat-error'))).toBe('The follow-up date must be today or later.');
    controller.expectNone(URL);
  });

  it('business today itself is allowed: sends E31 with If-Match; the success applies, snackbar, closes', async () => {
    await open();
    await typeDate('15 Dec 2026');
    confirm().click();
    const req = controller.expectOne(URL);
    expect(req.request.headers.get(IF_MATCH_HEADER)).toBe('"3"');
    expect(req.request.headers.get(IDEMPOTENCY_KEY_HEADER)).toBeTruthy();
    expect(req.request.body).toEqual({ followUpDate: '2026-12-15' });
    const updated = claimSummary({ version: 4, followUpDate: '2026-12-15', flags: [] });
    req.flush(updated);
    await settle();
    expect(store.summary()).toEqual(updated);
    expect(snack).toHaveBeenCalledWith('Follow-up date set to 15 Dec 2026.', undefined, { duration: 5000, politeness: 'polite' });
    expect(ref.getState()).not.toBe(MatDialogState.OPEN);
  });

  it('FOLLOW_UP_DATE_IN_PAST from the server shows its detail verbatim at the top', async () => {
    await open();
    await typeDate('22 Dec 2026');
    confirm().click();
    refuse(controller.expectOne(URL), 422, 'FOLLOW_UP_DATE_IN_PAST', 'The follow-up date must be today or later.');
    await settle();
    expect(text(pane().querySelector('.py-refusal-alert__text'))).toBe('The follow-up date must be today or later.');
    expect(ref.getState()).toBe(MatDialogState.OPEN);
  });

  it('a 504 shows the unknown-outcome display with the reference; Check status repeats with the same key', async () => {
    await open();
    await typeDate('22 Dec 2026');
    confirm().click();
    const first = controller.expectOne(URL);
    const key = first.request.headers.get(IDEMPOTENCY_KEY_HEADER);
    refuse(first, 504, 'REQUEST_TIMEOUT', 'The request took too long. Use Check again.');
    await settle();
    expect(text(pane().querySelector('.py-unknown-outcome__message'))).toBe('Outcome not known yet.');
    expect(text(pane().querySelector('.py-unknown-outcome__reference'))).toBe('Reference: trace-18');
    (pane().querySelector('.py-unknown-outcome__check') as HTMLButtonElement).click();
    const retry = controller.expectOne(URL);
    expect(retry.request.headers.get(IDEMPOTENCY_KEY_HEADER)).toBe(key);
    retry.flush(claimSummary({ version: 4, followUpDate: '2026-12-22' }));
    await settle();
    expect(snack).toHaveBeenCalledWith('Follow-up date set to 22 Dec 2026.', undefined, { duration: 5000, politeness: 'polite' });
  });
});
