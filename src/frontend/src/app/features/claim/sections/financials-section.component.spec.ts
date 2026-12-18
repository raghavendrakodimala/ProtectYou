import { CUSTOM_ELEMENTS_SCHEMA, Component, Injector, inject } from '@angular/core';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { MatDialog, MatDialogRef } from '@angular/material/dialog';
import { By } from '@angular/platform-browser';
import { NavigationExtras, Router, RouterOutlet, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { apiPaths } from '../../../core/api/api-paths';
import {
  ClaimSummary, CostTypeFigures, Money, PaymentSummary, ReserveMovement, Session,
} from '../../../core/models/api.models';
import { ReferenceStore } from '../../../core/reference/reference.store';
import { SessionStore } from '../../../core/session/session.store';
import { Subject } from 'rxjs';
import { ClaimStore } from '../claim.store';
import { ClaimDialogResult } from '../dialogs/claim-command-dialog';
import { SetReserveDialogComponent } from '../dialogs/set-reserve-dialog.component';
import { TakeOverDialogComponent } from '../dialogs/take-over-dialog.component';
import { FinancialsSectionComponent } from './financials-section.component';
import { moneyStub } from '../../../testing/reference-stub';

const CLAIM = 'UK-MOT-000123';
const GBP = (amount: string): Money => ({ amount, currency: 'GBP' });

const figures = (reserve: string, waiting: string, floor: string): CostTypeFigures => ({
  reserve: GBP(reserve), paid: GBP('0.00'), waiting: GBP(waiting), outstanding: GBP(reserve),
  availableToPay: GBP(reserve), incurred: GBP(reserve), floor: GBP(floor),
});

const payment = (paymentNumber: number, costType: PaymentSummary['costType'], status: PaymentSummary['status']): PaymentSummary => ({
  paymentNumber, costType, payeeType: 'Claimant', payeeId: 'p', payeeName: 'Jane Doe', payeeMaskedLabel: null,
  expenseLabel: null, gross: GBP('100.00'), excessApplied: GBP('0.00'), net: GBP('100.00'), status,
  awaitingApproval: false, requestedAt: '2026-12-10T10:00:00Z', confirmedAt: null, reference: null, retryOfPaymentNumber: null,
  retriedByPaymentNumber: null, allowedActions: [], retryUnavailableReason: null,
});

/** E11 fixture typed by `api.models.ts`. */
function claimSummary(overrides: Partial<ClaimSummary> = {}): ClaimSummary {
  return {
    claimNumber: CLAIM, version: 7, businessToday: '2026-12-15', status: 'Approved', outcome: null, closure: null,
    assignee: { id: 'a-1', displayName: 'Adjuster A' }, followUpDate: '2026-12-20', reopenCount: 0,
    reportedAt: '2026-12-05T09:14:00Z', ageDays: 10,
    loss: { description: 'Rear-end collision', dateOfLoss: '2026-12-03', location: 'Leeds' },
    policy: {
      policyNumber: 'MOT-UK-778812', line: 'Motor', market: 'UK', currency: 'GBP', inceptionDate: '2026-01-01',
      expiryDate: '2026-12-31', cancellationDate: null, excess: GBP('500.00'), remainingExcess: GBP('0.00'),
      sumInsured: null, policyholderName: 'Jane Doe',
    },
    claimant: { id: '6f1c2a9e-3b4d-4e5f-8a7b-0c1d2e3f4a5b', name: 'Jane Doe', phone: '+44', email: 'jane@example.test', address: 'Leeds' },
    riskObject: { kind: 'Vehicle', registration: 'AB12 CDE', make: 'Ford', model: 'Focus', address: null },
    financials: {
      indemnity: figures('3500.00', '800.00', '1800.00'), expense: figures('500.00', '250.00', '250.00'),
      total: figures('4000.00', '1050.00', '2050.00'),
    },
    sectionCounts: { payments: 3, documents: 0, messages: 0, fileNotes: 0, letters: 0 },
    flags: [], coverageAlert: false, coverageOverridden: false, excessNotYetDeducted: null, surveyorAdvisory: false,
    allowedActions: ['SetReserve'], releaseOnClose: [],
    payments: [payment(1, 'Indemnity', 'Requested'), payment(2, 'Expense', 'Requested'), payment(3, 'Indemnity', 'Confirmed')],
    lastChange: null,
    ...overrides,
  };
}

const movement = (id: string, delta: string, total: string, kind: ReserveMovement['kind'], reason: string | null): ReserveMovement => ({
  id, costType: 'Indemnity', kind, delta: GBP(delta), resultingTotal: GBP(total), reason,
  actor: { id: 'a-1', displayName: 'Adjuster A' }, occurredAt: '2026-12-12T11:02:00Z',
});

const MOVEMENTS: ReserveMovement[] = [
  movement('m-3', '-500.00', '3000.00', 'Adjustment', 'Revised estimate'),
  movement('m-2', '500.00', '3500.00', 'Adjustment', null),
  movement('m-1', '3000.00', '3000.00', 'Initial', 'Repair estimate received'),
];

const REFERENCE = {
  ...moneyStub((currency: string) => (currency === 'GBP' ? 2 : undefined)),
  declineReasonLabel: (code: string) => code,
  documentTypeLabel: (code: string) => code,
};

const problem = (status: number, code: string, detail: string) => ({ code, status, detail, traceId: 'trace-1', extensions: {} });

const session = (role: 'Adjuster' | 'Manager'): Session => ({
  accessToken: 'token', expiresAt: '2999-01-01T00:00:00Z',
  user: { id: 'u-1', username: 'user', displayName: 'User', role },
});

/**
 * The page frame stand-in: provides the store, and stands in for the page header's claim `h1` (the
 * focus fallback after a dialog, ui-spec §5).
 */
@Component({
  standalone: true,
  imports: [FinancialsSectionComponent],
  providers: [ClaimStore],
  schemas: [CUSTOM_ELEMENTS_SCHEMA],
  template: '<app-claim-header><header><h1 class="py-claim-header__number" tabindex="-1">UK-MOT-000123</h1></header></app-claim-header><app-financials-section />',
})
class Frame {
  readonly store = inject(ClaimStore);
}

describe('FinancialsSectionComponent (S-08b)', () => {
  let controller: HttpTestingController;

  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting(),
        { provide: ReferenceStore, useValue: REFERENCE }],
    });
    controller = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    controller.verify();
    sessionStorage.clear();
  });

  const text = (el: Element | null | undefined) => el?.textContent?.replace(/\s+/g, ' ').trim();

  /** Renders the section, loads E11 with `summary` and returns the pending E13 request. */
  const render = async (summary = claimSummary(), role: 'Adjuster' | 'Manager' = 'Adjuster') => {
    TestBed.inject(SessionStore).signIn(session(role));
    const fixture = TestBed.createComponent(Frame);
    fixture.componentInstance.store.claimNumber.set(CLAIM);
    TestBed.tick();
    controller.expectOne(apiPaths.claim(CLAIM)).flush(summary);
    await new Promise((resolve) => setTimeout(resolve)); // not whenStable: the section request will be pending
    TestBed.tick();
    const root = fixture.nativeElement as HTMLElement;
    return { fixture, root, frame: fixture.componentInstance, e13: () => controller.expectOne(apiPaths.reserveMovements(CLAIM)) };
  };

  it('shows the balances from the claim view: money table, excess, waiting per cost type and the reserve floor', async () => {
    const { fixture, root, frame, e13 } = await render();
    e13().flush(MOVEMENTS);
    await fixture.whenStable();
    expect(frame.store.openedSections().has('financials')).toBe(true);
    expect(text(root.querySelector('h2'))).toBe('Balances (GBP)');
    expect(root.querySelector('app-money-table')).not.toBeNull();
    expect(text(root.querySelector('.py-financials__excess'))).toBe('Policy excess GBP 500.00');
    expect(text(root.querySelector('.py-financials__remaining'))).toBe('Remaining excess GBP 0.00');
    expect(text(root.querySelector('.py-financials__waiting')))
      .toBe('Waiting to be sent: Indemnity GBP 800.00 (1) · Expense GBP 250.00 (1)');
    expect(text(root.querySelector('.py-financials__floor')))
      .toBe('Lowest reserve allowed (paid and waiting): Indemnity GBP 1,800.00 · Expense GBP 250.00');
    expect(root.querySelector('.py-financials__not-deducted')).toBeNull();
  });

  it('marks the remaining excess "not yet deducted" while the server sends the H51 warning', async () => {
    const { fixture, root, e13 } = await render(claimSummary({
      excessNotYetDeducted: GBP('500.00'),
      policy: { ...claimSummary().policy, remainingExcess: GBP('500.00') },
    }));
    e13().flush(MOVEMENTS);
    await fixture.whenStable();
    expect(text(root.querySelector('.py-financials__remaining'))).toBe('Remaining excess GBP 500.00 warning not yet deducted');
    expect(root.querySelector('.py-financials__not-deducted mat-icon')?.getAttribute('aria-hidden')).toBe('true');
  });

  it('lists E13 movements in the server order with signed changes (§8.4) and no edit control', async () => {
    const { fixture, root, e13 } = await render();
    e13().flush(MOVEMENTS);
    await fixture.whenStable();
    const headers = [...root.querySelectorAll('.py-financials__table th')].map((th) => text(th));
    expect(headers).toEqual(['When (UTC)', 'Cost type', 'Movement', 'Change', 'Resulting total', 'Reason', 'By']);
    const rows = [...root.querySelectorAll('.py-financials__row')].map((tr) => [...tr.querySelectorAll('td')].map((td) => text(td)));
    expect(rows).toEqual([
      ['12 Dec 2026, 11:02 UTC', 'Indemnity', 'Adjustment', '−GBP 500.00', 'GBP 3,000.00', 'Revised estimate', 'Adjuster A'],
      ['12 Dec 2026, 11:02 UTC', 'Indemnity', 'Adjustment', '+GBP 500.00', 'GBP 3,500.00', '—not applicable', 'Adjuster A'],
      ['12 Dec 2026, 11:02 UTC', 'Indemnity', 'Initial', '+GBP 3,000.00', 'GBP 3,000.00', 'Repair estimate received', 'Adjuster A'],
    ]);
    expect(root.querySelectorAll('.py-financials__table button, .py-financials__table input')).toHaveLength(0);
    const region = root.querySelector('.py-financials__table')!.parentElement!;
    expect(region.getAttribute('role')).toBe('region');
    expect(region.getAttribute('tabindex')).toBe('0');
    expect(region.getAttribute('aria-label')).toBe('Reserve movements, newest first');
  });

  it('shows "No reserve set yet." with Set reserve when allowed; both buttons open D-09 on Indemnity (T9.16.1)', async () => {
    const open = vi.spyOn(SetReserveDialogComponent, 'open')
      .mockReturnValue({ afterClosed: () => new Subject() } as unknown as MatDialogRef<never>);
    const { fixture, root, frame, e13 } = await render();
    e13().flush([]);
    await fixture.whenStable();
    expect(text(root.querySelector('.py-financials__empty'))).toBe('No reserve set yet.');
    const buttons = root.querySelectorAll<HTMLButtonElement>('.py-action-SetReserve');
    expect(buttons).toHaveLength(2);
    expect(text(buttons[1])).toBe('Set reserve');
    buttons[0].click();
    buttons[1].click();
    expect(open).toHaveBeenCalledTimes(2);
    for (const [matDialog, data] of open.mock.calls as [MatDialog, { injector: Injector; costType: string }][]) {
      expect(matDialog).toBe(TestBed.inject(MatDialog));
      expect(data.costType).toBe('Indemnity');
      expect(data.injector.get(ClaimStore)).toBe(frame.store);
    }
  });

  describe('focus after D-09 (code audit T9.14a item 10, ui-spec §5)', () => {
    /** Stands in for focus inside an open dialog (the dialogs themselves are stubbed). */
    let inDialog: HTMLButtonElement;
    beforeEach(() => {
      inDialog = document.createElement('button');
      document.body.appendChild(inDialog);
    });
    afterEach(() => inDialog.remove());

    const settle = async () => {
      for (let i = 0; i < 3; i++) {
        await new Promise((resolve) => setTimeout(resolve));
        TestBed.tick();
      }
    };

    /** Opens D-09 from the empty-state button; returns its close subject. */
    const openFromEmptyState = async () => {
      const closed = new Subject<ClaimDialogResult | undefined>();
      vi.spyOn(SetReserveDialogComponent, 'open').mockReturnValue({ afterClosed: () => closed } as unknown as MatDialogRef<never>);
      const rendered = await render();
      rendered.e13().flush([]);
      await rendered.fixture.whenStable();
      const trigger = rendered.root.querySelectorAll<HTMLButtonElement>('.py-action-SetReserve')[1];
      trigger.focus();
      trigger.click();
      inDialog.focus(); // D-09 has taken focus
      return { ...rendered, trigger, closed };
    };

    it('Cancel: focus goes back to the trigger when it is still there', async () => {
      const { trigger, closed } = await openFromEmptyState();
      inDialog.blur(); // the CDK restore left focus on the body
      closed.next(undefined);
      await settle();
      expect(document.activeElement).toBe(trigger);
    });

    it('a saved first reserve removes the empty-state trigger: focus goes to the claim h1', async () => {
      const { root, fixture, frame, closed } = await openFromEmptyState();
      frame.store.applyCommandResult(claimSummary({ version: 8 }));
      TestBed.tick();
      controller.expectOne(apiPaths.reserveMovements(CLAIM)).flush(MOVEMENTS);
      await fixture.whenStable();
      expect(root.querySelector('.py-financials__empty')).toBeNull();
      inDialog.blur();
      closed.next(claimSummary({ version: 8 }));
      await settle();
      expect(document.activeElement).toBe(root.querySelector('h1.py-claim-header__number'));
    });

    it('D-09 → (NOT_ASSIGNEE) D-08: openNextStep with this section\'s injector; focus moves only after the last close', async () => {
      const { trigger, frame, closed } = await openFromEmptyState();
      const takeOverClosed = new Subject<ClaimDialogResult | undefined>();
      const takeOver = vi.spyOn(TakeOverDialogComponent, 'open')
        .mockReturnValue({ afterClosed: () => takeOverClosed } as unknown as MatDialogRef<never>);
      closed.next({ next: 'TakeOver' });
      await settle();
      expect(takeOver).toHaveBeenCalledTimes(1);
      const [, data] = takeOver.mock.calls[0] as [MatDialog, { injector: Injector }];
      expect(data.injector.get(ClaimStore)).toBe(frame.store);
      expect(document.activeElement).toBe(inDialog); // focus never moves while a dialog is open
      inDialog.blur();
      takeOverClosed.next(claimSummary({ version: 8 }));
      await settle();
      expect(document.activeElement).toBe(trigger);
    });
  });

  it('shows no Set reserve to the Manager or when the server does not allow it', async () => {
    const { fixture, root, e13 } = await render(claimSummary(), 'Manager');
    e13().flush([]);
    await fixture.whenStable();
    expect(root.querySelector('.py-action-SetReserve')).toBeNull();
  });

  it('reads E13 again after a versioned command', async () => {
    const { fixture, frame, e13 } = await render();
    e13().flush(MOVEMENTS);
    await fixture.whenStable();
    frame.store.applyCommandResult(claimSummary({ version: 8 }));
    TestBed.tick();
    e13().flush(MOVEMENTS);
    await fixture.whenStable();
  });

  it('does not read E13 again after an append (appends never touch reserves, code audit T9.12 item 1)', async () => {
    const { fixture, frame, e13 } = await render();
    e13().flush(MOVEMENTS);
    await fixture.whenStable();
    frame.store.applyAppend([], { fileNotes: 1 });
    TestBed.tick();
    await fixture.whenStable();
    controller.expectNone(apiPaths.reserveMovements(CLAIM));
  });

  describe('a failed read (QH54-05)', () => {
    for (const [status, code] of [[429, 'RATE_LIMITED'], [504, 'REQUEST_TIMEOUT']] as const) {
      it(`${status} ${code} shows the server's detail with Check again, which reads E13 again`, async () => {
        const { fixture, root, e13 } = await render();
        e13().flush(problem(status, code, 'Try again.'), { status, statusText: code });
        await fixture.whenStable();
        expect(text(root.querySelector('.py-refusal-alert__text'))).toBe('Try again.');
        const action = root.querySelector<HTMLButtonElement>('.py-refusal-alert__action');
        expect(text(action)).toBe('Check again');
        action!.click();
        TestBed.tick();
        e13().flush(MOVEMENTS);
        await fixture.whenStable();
        expect(root.querySelector('.py-refusal-alert')).toBeNull();
        expect(root.querySelectorAll('.py-financials__row')).toHaveLength(3);
      });
    }

    it('a network failure shows the fallback text with Check again', async () => {
      const { fixture, root, e13 } = await render();
      e13().error(new ProgressEvent('error'));
      await fixture.whenStable();
      expect(text(root.querySelector('.py-refusal-alert__text'))).toBe("Couldn't load the reserve movements.");
      root.querySelector<HTMLButtonElement>('.py-refusal-alert__action')!.click();
      TestBed.tick();
      e13().flush([]);
      await fixture.whenStable();
      expect(text(root.querySelector('.py-financials__empty'))).toBe('No reserve set yet.');
    });

    it('a 403 refusal shows its detail without Check again', async () => {
      const { fixture, root, e13 } = await render();
      e13().flush(problem(403, 'ROLE_NOT_PERMITTED', 'Not for you.'), { status: 403, statusText: 'Forbidden' });
      await fixture.whenStable();
      expect(text(root.querySelector('.py-refusal-alert__text'))).toBe('Not for you.');
      expect(root.querySelector('.py-refusal-alert__action')).toBeNull();
    });
  });
});

/** The claim page frame for routed sections: provides the store and an outlet (History focus hint). */
@Component({ standalone: true, imports: [RouterOutlet], providers: [ClaimStore], template: '<router-outlet />' })
class FocusFrame {
  readonly store = inject(ClaimStore);
  constructor() {
    this.store.claimNumber.set(CLAIM);
  }
}

@Component({ standalone: true, template: '' })
class Blank {}

describe('FinancialsSectionComponent focus from History (AC-15.2, AC-15.3, ui-spec S-08b)', () => {
  let controller: HttpTestingController;
  let scroll: ReturnType<typeof vi.fn<(arg?: boolean | ScrollIntoViewOptions) => void>>;
  const hint = (ref: string, kind = 'ReserveMovement'): NavigationExtras => ({ state: { pyFocus: { kind, ref } } });

  beforeEach(() => {
    sessionStorage.clear();
    scroll = vi.fn<(arg?: boolean | ScrollIntoViewOptions) => void>();
    Element.prototype.scrollIntoView = scroll;
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{
          path: 'c', component: FocusFrame,
          children: [{ path: 'blank', component: Blank }, { path: 'financials', component: FinancialsSectionComponent }],
        }]),
        provideHttpClient(), provideHttpClientTesting(), { provide: ReferenceStore, useValue: REFERENCE },
      ],
    });
    controller = TestBed.inject(HttpTestingController);
    TestBed.inject(SessionStore).signIn(session('Adjuster'));
  });

  afterEach(() => {
    controller.verify();
    delete (Element.prototype as Partial<Element>).scrollIntoView;
    vi.restoreAllMocks();
    sessionStorage.clear();
  });

  /** Loads the claim page frame, then opens Financials with `extras` (as a History link would); E13 is left pending. */
  const arrive = async (extras: NavigationExtras) => {
    const harness = await RouterTestingHarness.create('/c/blank');
    await vi.waitFor(() => {
      TestBed.tick();
      controller.expectOne(apiPaths.claim(CLAIM)).flush(claimSummary());
    });
    await harness.fixture.whenStable();
    await TestBed.inject(Router).navigateByUrl('/c/financials', extras);
    const e13 = await vi.waitFor(() => {
      TestBed.tick();
      return controller.expectOne(apiPaths.reserveMovements(CLAIM));
    });
    const section = harness.fixture.debugElement.query(By.directive(FinancialsSectionComponent));
    return {
      harness, e13, root: section.nativeElement as HTMLElement,
      component: section.componentInstance as FinancialsSectionComponent, store: section.injector.get(ClaimStore),
    };
  };

  it('focuses the movement row once E13 has loaded and scrolls it into view', async () => {
    const { harness, e13, root } = await arrive(hint('m-2'));
    expect(document.activeElement).toBe(document.body);
    e13.flush(MOVEMENTS);
    await harness.fixture.whenStable();
    const row = root.querySelector<HTMLElement>('#py-movement-m-2')!;
    expect(row.matches('tr.py-financials__row')).toBe(true);
    expect(row.getAttribute('tabindex')).toBe('-1');
    expect(document.activeElement).toBe(row);
    expect(scroll).toHaveBeenCalledExactlyOnceWith({ block: 'nearest' });
    expect(scroll.mock.contexts[0]).toBe(row);
  });

  it('renders every movement row with its id and tabindex="-1", with or without a hint', async () => {
    const { harness, e13, root } = await arrive({});
    e13.flush(MOVEMENTS);
    await harness.fixture.whenStable();
    const rows = [...root.querySelectorAll('tr.py-financials__row')];
    expect(rows.map((r) => r.id)).toEqual(['py-movement-m-3', 'py-movement-m-2', 'py-movement-m-1']);
    expect(rows.every((r) => r.getAttribute('tabindex') === '-1')).toBe(true);
    expect(document.activeElement).toBe(document.body);
    expect(scroll).not.toHaveBeenCalled();
  });

  it('focuses nothing for a movement not in the list, with no alert and no console error', async () => {
    const error = vi.spyOn(console, 'error');
    const { harness, e13, root } = await arrive(hint('m-404'));
    e13.flush(MOVEMENTS);
    await harness.fixture.whenStable();
    expect(document.activeElement).toBe(document.body);
    expect(root.querySelector('app-refusal-alert')).toBeNull();
    expect(scroll).not.toHaveBeenCalled();
    expect(error).not.toHaveBeenCalled();
  });

  it('ignores a hint of another kind', async () => {
    const { harness, e13 } = await arrive(hint('m-2', 'Payment'));
    e13.flush(MOVEMENTS);
    await harness.fixture.whenStable();
    expect(document.activeElement).toBe(document.body);
    expect(scroll).not.toHaveBeenCalled();
  });

  it('ignores a replaceUrl: true navigation (a reload)', async () => {
    const { harness, e13 } = await arrive({ ...hint('m-2'), replaceUrl: true });
    e13.flush(MOVEMENTS);
    await harness.fixture.whenStable();
    expect(document.activeElement).toBe(document.body);
    expect(scroll).not.toHaveBeenCalled();
  });

  it('never moves focus again on a later re-read', async () => {
    const { harness, e13, root, store } = await arrive(hint('m-2'));
    e13.flush(MOVEMENTS);
    await harness.fixture.whenStable();
    expect(document.activeElement).toBe(root.querySelector('#py-movement-m-2'));
    (document.activeElement as HTMLElement).blur();
    store.applyCommandResult(claimSummary({ version: 8 }));
    TestBed.tick();
    controller.expectOne(apiPaths.reserveMovements(CLAIM)).flush(MOVEMENTS);
    await harness.fixture.whenStable();
    expect(document.activeElement).toBe(document.body);
    expect(scroll).toHaveBeenCalledTimes(1);
  });

  it('drops the hint on a failed E13 read and shows the usual alert', async () => {
    const { harness, e13, root, component } = await arrive(hint('m-2'));
    e13.flush(problem(500, 'INTERNAL_ERROR', 'Something went wrong.'), { status: 500, statusText: 'Server Error' });
    await harness.fixture.whenStable();
    expect(root.querySelector('app-refusal-alert')).not.toBeNull();
    expect(document.activeElement).toBe(document.body);
    component.movementsResource.reload();
    TestBed.tick();
    controller.expectOne(apiPaths.reserveMovements(CLAIM)).flush(MOVEMENTS);
    await harness.fixture.whenStable();
    expect(root.querySelector('#py-movement-m-2')).not.toBeNull();
    expect(document.activeElement).toBe(document.body);
    expect(scroll).not.toHaveBeenCalled();
  });
});
