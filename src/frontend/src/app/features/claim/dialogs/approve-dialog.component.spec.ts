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
import { ClaimSummary, CostTypeFigures, Money } from '../../../core/models/api.models';
import { ReferenceStore } from '../../../core/reference/reference.store';
import { problemInterceptor } from '../../../core/session/problem.interceptor';
import { ClaimStore } from '../claim.store';
import { ApproveDialogComponent } from './approve-dialog.component';
import { ClaimDialogResult } from './claim-command-dialog';
import { moneyStub } from '../../../testing/reference-stub';

const CLAIM = 'UK-MOT-000150';
const URL = apiPaths.approve(CLAIM);
const OVERRIDE = 'Policyholder paid renewal on time; bank delay';

const GBP = (amount: string): Money => ({ amount, currency: 'GBP' });
const figures = (): CostTypeFigures => ({
  reserve: GBP('0.00'), paid: GBP('0.00'), waiting: GBP('0.00'), outstanding: GBP('0.00'),
  availableToPay: GBP('0.00'), incurred: GBP('0.00'), floor: GBP('0.00'),
});

/** E11 fixture: an InAssessment claim; the sample of ui-spec D-04 (date of loss after expiry). */
function claimSummary(overrides: Partial<ClaimSummary> = {}): ClaimSummary {
  return {
    claimNumber: CLAIM, version: 4, businessToday: '2026-12-15', status: 'InAssessment', outcome: null, closure: null,
    assignee: { id: 'a-1', displayName: 'Adjuster A' }, followUpDate: null, reopenCount: 0,
    reportedAt: '2026-12-05T09:14:00Z', ageDays: 10,
    loss: { description: 'Collision', dateOfLoss: '2026-12-01', location: 'Leeds' },
    policy: {
      policyNumber: 'MOT-UK-778812', line: 'Motor', market: 'UK', currency: 'GBP', inceptionDate: '2025-12-01',
      expiryDate: '2026-11-30', cancellationDate: null, excess: GBP('500.00'), remainingExcess: GBP('500.00'),
      sumInsured: null, policyholderName: 'Jane Doe',
    },
    claimant: { id: '6f1c2a9e-3b4d-4e5f-8a7b-0c1d2e3f4a5b', name: 'Jane Doe', phone: '+44 7700 900123', email: 'jane.doe@example.test', address: '12 Elm Row' },
    riskObject: { kind: 'Vehicle', registration: 'AB12 CDE', make: 'Ford', model: 'Focus', address: null },
    financials: { indemnity: figures(), expense: figures(), total: figures() },
    sectionCounts: { payments: 0, documents: 0, messages: 0, fileNotes: 0, letters: 0 },
    flags: [], coverageAlert: false, coverageOverridden: false, excessNotYetDeducted: null, surveyorAdvisory: false,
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

const refuse = (req: TestRequest, status: number, code: string, detail: string) =>
  req.flush({ type: 'about:blank', title: 'Title', status, detail, code, traceId: 'trace-4' },
    { status, statusText: 'Error', headers: { 'Content-Type': 'application/problem+json' } });

describe('ApproveDialogComponent (D-04)', () => {
  let controller: HttpTestingController;
  let store: ClaimStore;
  let ref: MatDialogRef<ApproveDialogComponent, ClaimDialogResult>;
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
    ref = ApproveDialogComponent.open(TestBed.inject(MatDialog), { injector: TestBed.inject(Injector) });
    await settle();
    await initialFocus();
  };
  const pane = () => document.querySelector('.cdk-overlay-container app-approve-dialog') as HTMLElement;
  const text = (el: Element | null | undefined) => el?.textContent?.replace(/\s+/g, ' ').trim();
  const confirm = () => pane().querySelector('.py-status-dialog__confirm') as HTMLButtonElement;
  const type = (input: HTMLTextAreaElement, value: string) => {
    input.value = value;
    input.dispatchEvent(new Event('input'));
  };

  describe('without a coverage alert', () => {
    it('has no field: only the letter sentence with the policy excess and the buttons; focus starts on the primary', async () => {
      await open();
      expect(text(pane().querySelector('[mat-dialog-title]'))).toBe('Approve UK-MOT-000150');
      expect(pane().querySelector('textarea')).toBeNull();
      expect(pane().querySelector('.py-approve__alert')).toBeNull();
      expect(pane().querySelector('.py-status-dialog__required')).toBeNull();
      expect(text(pane().querySelector('.py-approve__letter'))).toBe(
        'Approving records an Approved letter to the claimant stating the policy excess (GBP 500.00).');
      expect([...pane().querySelectorAll('button')].map((b) => text(b))).toEqual(['Cancel', 'Approve claim']);
      expect(confirm().hasAttribute('cdkFocusInitial')).toBe(true);
      expect(document.querySelector('mat-dialog-container')?.getAttribute('aria-describedby')).toBe('py-approve-lead');
    });

    it('sends E26 with coverageOverrideReason null; the success applies, snackbar, closes', async () => {
      await open();
      confirm().click();
      const req = controller.expectOne(URL);
      expect(req.request.headers.get(IF_MATCH_HEADER)).toBe('"4"');
      expect(req.request.headers.get(IDEMPOTENCY_KEY_HEADER)).toBeTruthy();
      expect(req.request.body).toEqual({ coverageOverrideReason: null });
      const approved = claimSummary({ version: 5, status: 'Approved' });
      req.flush(approved);
      await settle();
      expect(store.summary()).toEqual(approved);
      expect(snack).toHaveBeenCalledWith('UK-MOT-000150 is approved.', undefined, { duration: 5000, politeness: 'polite' });
      expect(ref.getState()).not.toBe(MatDialogState.OPEN);
    });

    it('INDEMNITY_OUTSTANDING_REQUIRED shows the server detail verbatim at the top and keeps the dialog open', async () => {
      await open();
      confirm().click();
      refuse(controller.expectOne(URL), 422, 'INDEMNITY_OUTSTANDING_REQUIRED',
        'Set an Indemnity reserve above what is already paid first.');
      await settle();
      expect(text(pane().querySelector('.py-refusal-alert__text'))).toBe('Set an Indemnity reserve above what is already paid first.');
      expect(ref.getState()).toBe(MatDialogState.OPEN);
      expect(confirm().disabled).toBe(false);
    });

    it('INDEMNITY_OUTSTANDING_REQUIRED offers "Set reserve", which closes asking for D-09 on Indemnity (F-02, F1)', async () => {
      await open();
      confirm().click();
      refuse(controller.expectOne(URL), 422, 'INDEMNITY_OUTSTANDING_REQUIRED',
        'Set an Indemnity reserve above what is already paid first.');
      await settle();
      const action = pane().querySelector('.py-refusal-alert__action') as HTMLButtonElement;
      expect(text(action)).toBe('Set reserve');
      const closed = firstValueFrom(ref.afterClosed());
      action.click();
      expect(await closed).toEqual({ next: 'SetReserve', costType: 'Indemnity' });
    });

    it('another refusal offers no "Set reserve"', async () => {
      await open();
      confirm().click();
      refuse(controller.expectOne(URL), 409, 'INVALID_TRANSITION', "That step isn't allowed from Approved.");
      await settle();
      expect(text(pane().querySelector('.py-refusal-alert__text'))).toBe("That step isn't allowed from Approved.");
      expect(pane().querySelector('.py-refusal-alert__action')).toBeNull();
    });

    it('a 500 shows the unknown-outcome display, not the detail; Check status repeats with the same key', async () => {
      await open();
      confirm().click();
      const first = controller.expectOne(URL);
      const key = first.request.headers.get(IDEMPOTENCY_KEY_HEADER);
      refuse(first, 500, 'INTERNAL_ERROR', 'Something went wrong on our side.');
      await settle();
      expect(text(pane().querySelector('.py-unknown-outcome__message'))).toBe('Outcome not known yet.');
      expect(text(pane().querySelector('.py-unknown-outcome__check'))).toBe(en.common.checkStatus);
      expect(pane().textContent).not.toContain('Something went wrong on our side.');
      (pane().querySelector('.py-unknown-outcome__check') as HTMLButtonElement).click();
      const retry = controller.expectOne(URL);
      expect(retry.request.headers.get(IDEMPOTENCY_KEY_HEADER)).toBe(key);
      retry.flush(claimSummary({ version: 5, status: 'Approved' }));
      await settle();
      expect(ref.getState()).not.toBe(MatDialogState.OPEN);
    });
  });

  describe('with a coverage alert (US-31, A-T9.11b)', () => {
    it('shows the S-08a sentence with the dates, the hint and the required override reason', async () => {
      await open(claimSummary({ coverageAlert: true, flags: ['CoverageAlert'] }));
      const alert = pane().querySelector('.py-approve__alert')!;
      expect(text(alert.querySelector('.py-approve__alert-title'))).toBe('warning Coverage alert');
      expect(alert.querySelector('mat-icon')?.getAttribute('aria-hidden')).toBe('true');
      expect(text(alert.querySelector('.py-approve__alert-text'))).toBe(
        'The date of loss, 1 Dec 2026, is outside the policy cover. Policy period: 1 Dec 2025 – 30 Nov 2026.');
      expect(alert.querySelector('.py-approve__alert-cancelled')).toBeNull();
      expect(text(alert.querySelector('.py-approve__alert-hint'))).toBe(
        'You can still approve. A coverage override reason is required.');
      expect(text(pane().querySelector('mat-label'))).toBe('Coverage override reason');
      expect(text(pane().querySelector('.py-status-dialog__required'))).toBe('* Required');
      expect(confirm().hasAttribute('cdkFocusInitial')).toBe(false);
    });

    it('adds "Policy cancelled on {date}." when the policy has a cancellation date', async () => {
      await open(claimSummary({
        coverageAlert: true, policy: { ...claimSummary().policy, cancellationDate: '2026-11-15' },
      }));
      expect(text(pane().querySelector('.py-approve__alert-cancelled'))).toBe('Policy cancelled on 15 Nov 2026.');
    });

    it('an empty override reason shows the summary and the field error, and sends nothing (F-02)', async () => {
      await open(claimSummary({ coverageAlert: true }));
      confirm().click();
      await settle();
      expect(text(pane().querySelector('.py-error-summary__title'))).toBe('✕ 1 field needs attention');
      expect(text(pane().querySelector('mat-error'))).toBe('Give a reason of 10–1000 characters.');
      controller.expectNone(URL);
    });

    it('sends the override reason', async () => {
      await open(claimSummary({ coverageAlert: true }));
      type(pane().querySelector('textarea') as HTMLTextAreaElement, OVERRIDE);
      await settle();
      confirm().click();
      const req = controller.expectOne(URL);
      expect(req.request.body).toEqual({ coverageOverrideReason: OVERRIDE });
      req.flush(claimSummary({ version: 5, status: 'Approved', coverageAlert: true, coverageOverridden: true }));
      await settle();
      expect(ref.getState()).not.toBe(MatDialogState.OPEN);
    });
  });
});
