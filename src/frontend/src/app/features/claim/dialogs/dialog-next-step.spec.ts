import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Injector } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { MatDialog } from '@angular/material/dialog';
import { provideRouter } from '@angular/router';
import { apiPaths } from '../../../core/api/api-paths';
import { ClaimSummary, CostTypeFigures, Money } from '../../../core/models/api.models';
import { ReferenceStore } from '../../../core/reference/reference.store';
import { problemInterceptor } from '../../../core/session/problem.interceptor';
import { ClaimStore } from '../claim.store';
import { ApproveDialogComponent } from './approve-dialog.component';
import { isDialogNextStep } from './claim-command-dialog';
import { openNextStep } from './dialog-next-step';
import { SetReserveDialogComponent } from './set-reserve-dialog.component';
import { TakeOverDialogComponent } from './take-over-dialog.component';
import { moneyStub } from '../../../testing/reference-stub';

const CLAIM = 'UK-MOT-000123';
const GBP = (amount: string): Money => ({ amount, currency: 'GBP' });
const figures = (): CostTypeFigures => ({
  reserve: GBP('0.00'), paid: GBP('0.00'), waiting: GBP('0.00'), outstanding: GBP('0.00'),
  availableToPay: GBP('0.00'), incurred: GBP('0.00'), floor: GBP('0.00'),
});

function claimSummary(): ClaimSummary {
  return {
    claimNumber: CLAIM, version: 7, businessToday: '2026-12-15', status: 'InAssessment', outcome: null, closure: null,
    assignee: { id: 'a-2', displayName: 'Adjuster B' }, followUpDate: null, reopenCount: 0,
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
    flags: [], coverageAlert: false, coverageOverridden: false, excessNotYetDeducted: null, surveyorAdvisory: false,
    allowedActions: ['TakeOver', 'Approve', 'SetReserve'], releaseOnClose: [], payments: [], lastChange: null,
  };
}

const REFERENCE = {
  reasonRule: () => ({ min: 10, max: 1000 }),
  noteTextRule: () => ({ min: 1, max: 4000 }),
  messageTextRule: () => ({ min: 1, max: 4000 }),
  ...moneyStub(() => 2),
};

describe('openNextStep (T9.14 review R1-2, R2-3)', () => {
  let dialog: MatDialog;

  beforeEach(async () => {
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
    dialog = TestBed.inject(MatDialog);
    const store = TestBed.inject(ClaimStore);
    store.claimNumber.set(CLAIM);
    TestBed.tick();
    TestBed.inject(HttpTestingController).expectOne(apiPaths.claim(CLAIM)).flush(claimSummary());
    await vi.waitFor(() => expect(store.summary()).toBeDefined());
  });

  afterEach(() => {
    dialog.closeAll();
    TestBed.inject(HttpTestingController).verify();
  });

  const takeOverDialogs = () => dialog.openDialogs.filter((d) => d.componentInstance instanceof TakeOverDialogComponent);

  it('TakeOver opens D-08 with the opener\'s injector, so it reads the page\'s ClaimStore', () => {
    const ref = openNextStep(dialog, TestBed.inject(Injector), { next: 'TakeOver' });
    expect(ref.componentInstance).toBeInstanceOf(TakeOverDialogComponent);
    expect(takeOverDialogs()).toHaveLength(1);
  });

  it('follows a chain: a further next step from the opened dialog opens the next dialog', async () => {
    const first = openNextStep(dialog, TestBed.inject(Injector), { next: 'TakeOver' });
    // D-08 refused (for example NOT_ASSIGNEE) and closed asking for Take over again (T9.15b binds that).
    first.close({ next: 'TakeOver' });
    await vi.waitFor(() => {
      TestBed.tick();
      expect(takeOverDialogs().filter((d) => d !== first)).toHaveLength(1);
    });
  });

  it('stops when the opened dialog closes with a summary or with nothing', async () => {
    const first = openNextStep(dialog, TestBed.inject(Injector), { next: 'TakeOver' });
    first.close(claimSummary());
    await vi.waitFor(() => {
      TestBed.tick();
      expect(dialog.openDialogs).toHaveLength(0);
    });
    const second = openNextStep(dialog, TestBed.inject(Injector), { next: 'TakeOver' });
    second.close();
    await vi.waitFor(() => {
      TestBed.tick();
      expect(dialog.openDialogs).toHaveLength(0);
    });
  });

  it('calls onOpened for every dialog it opens, chained ones included (code audit T9.14a item 10)', async () => {
    const opened: unknown[] = [];
    const first = openNextStep(dialog, TestBed.inject(Injector), { next: 'TakeOver' }, (ref) => opened.push(ref));
    expect(opened).toEqual([first]);
    first.close({ next: 'TakeOver' });
    await vi.waitFor(() => {
      TestBed.tick();
      expect(opened).toHaveLength(2);
    });
    expect(opened[1]).not.toBe(first);
    expect(takeOverDialogs()).toEqual([opened[1]]);
  });

  it('SetReserve opens D-09 on the step\'s cost type with the opener\'s injector (T9.16.1)', async () => {
    const ref = openNextStep(dialog, TestBed.inject(Injector), { next: 'SetReserve', costType: 'Expense' });
    expect(ref.componentInstance).toBeInstanceOf(SetReserveDialogComponent);
    await vi.waitFor(() => {
      TestBed.tick();
      const expense = document.querySelector('.py-set-reserve__cost-type-Expense input') as HTMLInputElement | null;
      expect(expense?.checked).toBe(true);
    });
  });

  it('D-04 → SetReserve → D-09: the INDEMNITY_OUTSTANDING_REQUIRED "Set reserve" opens D-09 on Indemnity (F-02)', async () => {
    const injector = TestBed.inject(Injector);
    const approve = ApproveDialogComponent.open(dialog, { injector });
    // The opener's dispatch, as the header does it: only a next step goes to openNextStep.
    approve.afterClosed().subscribe((result) => {
      if (isDialogNextStep(result)) openNextStep(dialog, injector, result);
    });
    const pane = () => document.querySelector('.cdk-overlay-container app-approve-dialog') as HTMLElement | null;
    await vi.waitFor(() => {
      TestBed.tick();
      expect(pane()?.querySelector('.py-status-dialog__confirm')).not.toBeNull();
    });
    (pane()!.querySelector('.py-status-dialog__confirm') as HTMLButtonElement).click();
    TestBed.inject(HttpTestingController).expectOne(apiPaths.approve(CLAIM)).flush(
      { type: 'about:blank', title: 'Title', status: 422, detail: 'Set an Indemnity reserve above what is already paid first.',
        code: 'INDEMNITY_OUTSTANDING_REQUIRED', traceId: 'trace-1' },
      { status: 422, statusText: 'Error', headers: { 'Content-Type': 'application/problem+json' } });
    await vi.waitFor(() => {
      TestBed.tick();
      expect(pane()?.querySelector('.py-refusal-alert__action')).not.toBeNull();
    });
    (pane()!.querySelector('.py-refusal-alert__action') as HTMLButtonElement).click();
    await vi.waitFor(() => {
      TestBed.tick();
      const reserve = dialog.openDialogs.find((d) => d.componentInstance instanceof SetReserveDialogComponent);
      expect(reserve).toBeDefined();
      const indemnity = document.querySelector('.py-set-reserve__cost-type-Indemnity input') as HTMLInputElement | null;
      expect(indemnity?.checked).toBe(true);
    });
  });
});
