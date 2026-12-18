import { Component, Injector, inject } from '@angular/core';
import { Location } from '@angular/common';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideLocationMocks } from '@angular/common/testing';
import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { NavigationExtras, Router, RouterOutlet, provideRouter, withComponentInputBinding } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { MatDialog } from '@angular/material/dialog';
import { Subject, config } from 'rxjs';
import { apiPaths } from '../../../core/api/api-paths';
import {
  ClaimSummary, CostTypeFigures, Money, PaymentDetail, PaymentSummary, Role,
} from '../../../core/models/api.models';
import { ReferenceStore } from '../../../core/reference/reference.store';
import { SessionStore } from '../../../core/session/session.store';
import { ClaimPageComponent } from '../claim-page.component';
import { ClaimStore } from '../claim.store';
import { CancelPaymentDialogComponent } from '../dialogs/cancel-payment-dialog.component';
import { ClaimDialogResult } from '../dialogs/claim-command-dialog';
import { FileNoteDialogComponent } from '../dialogs/file-note-dialog.component';
import { TakeOverDialogComponent } from '../dialogs/take-over-dialog.component';
import { RequestPaymentDialogComponent } from '../dialogs/request-payment-dialog.component';
import { PaymentsSectionComponent } from './payments-section.component';
import { moneyStub } from '../../../testing/reference-stub';

const CLAIM = 'UK-MOT-000123';
const GBP = (amount: string): Money => ({ amount, currency: 'GBP' });

const figures = (): CostTypeFigures => ({
  reserve: GBP('0.00'), paid: GBP('0.00'), waiting: GBP('0.00'), outstanding: GBP('0.00'),
  availableToPay: GBP('0.00'), incurred: GBP('0.00'), floor: GBP('0.00'),
});

const payment = (paymentNumber: number, overrides: Partial<PaymentSummary> = {}): PaymentSummary => ({
  paymentNumber, costType: 'Indemnity', payeeType: 'Claimant', payeeId: 'p', payeeName: 'Jane Doe',
  payeeMaskedLabel: null, expenseLabel: null, gross: GBP('1500.00'), excessApplied: GBP('500.00'), net: GBP('1000.00'),
  status: 'Requested', awaitingApproval: false, requestedAt: '2026-12-13T10:00:00Z', confirmedAt: null, reference: null,
  retryOfPaymentNumber: null, retriedByPaymentNumber: null, allowedActions: [], retryUnavailableReason: null,
  ...overrides,
});

const KESTREL: Partial<PaymentSummary> = {
  costType: 'Expense', payeeType: 'Vendor', payeeName: 'Kestrel Surveys', expenseLabel: 'Surveyor',
  gross: GBP('250.00'), excessApplied: GBP('0.00'), net: GBP('250.00'),
};

/** The ui-spec S-08c sample: #5 retry of #2, #3 confirmed, #2 failed and retried, #1 cancelled. */
const PAYMENTS: PaymentSummary[] = [
  payment(5, { ...KESTREL, retryOfPaymentNumber: 2, allowedActions: ['Cancel'] }),
  payment(3, {
    status: 'Confirmed', confirmedAt: '2026-12-13T10:05:00Z', reference: 'SIM-000123',
    payeeMaskedLabel: 'Account ****1234, synthetic', allowedActions: ['RecordAsMadeInError'],
  }),
  payment(2, { ...KESTREL, status: 'Failed', retriedByPaymentNumber: 5 }),
  payment(1, { ...KESTREL, status: 'Cancelled' }),
];

const DETAILS: PaymentDetail[] = [
  { payment: PAYMENTS[0], failureReason: null, cancelReason: null, history: [
    { from: null, to: 'Requested', actor: { id: 'a', displayName: 'Adjuster A' }, occurredAt: '2026-12-14T16:00:00Z', reason: null, reference: null },
  ] },
  { payment: PAYMENTS[1], failureReason: null, cancelReason: null, history: [
    { from: null, to: 'Requested', actor: { id: 'a', displayName: 'Adjuster A' }, occurredAt: '2026-12-13T10:00:00Z', reason: null, reference: null },
    { from: 'Requested', to: 'Confirmed', actor: { id: 'a', displayName: 'Adjuster A' }, occurredAt: '2026-12-13T10:05:00Z', reason: null, reference: 'SIM-000123' },
  ] },
  { payment: PAYMENTS[2], failureReason: 'SimulatedRejection', cancelReason: null, history: [] },
  { payment: PAYMENTS[3], failureReason: null, cancelReason: 'Wrong invoice amount entered', history: [
    { from: 'Requested', to: 'Cancelled', actor: { id: 'a', displayName: 'Adjuster A' }, occurredAt: '2026-12-09T12:00:00Z', reason: 'Wrong invoice amount entered', reference: null },
  ] },
];

function claimSummary(overrides: Partial<ClaimSummary> = {}): ClaimSummary {
  return {
    claimNumber: CLAIM, version: 7, businessToday: '2026-12-15', status: 'Approved', outcome: null, closure: null,
    assignee: { id: 'u-1', displayName: 'U' }, followUpDate: null, reopenCount: 0, reportedAt: '2026-12-05T09:14:00Z',
    ageDays: 10, loss: { description: 'Collision', dateOfLoss: '2026-12-03', location: 'Leeds' },
    policy: {
      policyNumber: 'MOT-UK-778812', line: 'Motor', market: 'UK', currency: 'GBP', inceptionDate: '2026-01-01',
      expiryDate: '2026-12-31', cancellationDate: null, excess: GBP('500.00'), remainingExcess: GBP('0.00'),
      sumInsured: null, policyholderName: 'Jane Doe',
    },
    claimant: { id: '6f1c2a9e-3b4d-4e5f-8a7b-0c1d2e3f4a5b', name: 'Jane Doe', phone: '+44', email: 'jane@example.test', address: 'Leeds' },
    riskObject: { kind: 'Vehicle', registration: 'AB12 CDE', make: 'Ford', model: 'Focus', address: null },
    financials: { indemnity: figures(), expense: figures(), total: figures() },
    sectionCounts: { payments: 4, documents: 0, messages: 0, fileNotes: 0, letters: 0 },
    flags: [], coverageAlert: false, coverageOverridden: false, excessNotYetDeducted: null, surveyorAdvisory: false,
    allowedActions: ['RequestIndemnityPayment', 'OpenTransferPage'], releaseOnClose: [], payments: PAYMENTS,
    lastChange: null,
    ...overrides,
  };
}

const REFERENCE = {
  ...moneyStub((currency: string) => (currency === 'GBP' ? 2 : undefined)),
  declineReasonLabel: (code: string) => code,
  documentTypeLabel: (code: string) => code,
};

const problem = (status: number, code: string, detail: string) => ({ code, status, detail, traceId: 'trace-1', extensions: {} });

@Component({ standalone: true, template: '' })
class Blank {}

/** A frame whose outlet renders whatever E11 does (the claim page renders its outlet only with a summary). */
@Component({ standalone: true, imports: [RouterOutlet], providers: [ClaimStore], template: '<router-outlet />' })
class FocusFrame {
  readonly store = inject(ClaimStore);
  constructor() {
    this.store.claimNumber.set(CLAIM);
  }
}

describe('PaymentsSectionComponent (S-08c)', () => {
  let controller: HttpTestingController;

  const setUp = (role: Role = 'Adjuster') => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          {
            path: 'claims/:claimNumber',
            component: ClaimPageComponent,
            children: [
              { path: 'payments', component: PaymentsSectionComponent },
              { path: 'history', component: Blank },
            ],
          },
          { path: 'claims/:claimNumber/transfer', component: Blank },
          {
            path: 'frame', component: FocusFrame,
            children: [{ path: 'blank', component: Blank }, { path: 'payments', component: PaymentsSectionComponent }],
          },
        ], withComponentInputBinding()),
        provideHttpClient(), provideHttpClientTesting(),
        { provide: ReferenceStore, useValue: REFERENCE },
      ],
    });
    TestBed.inject(SessionStore).signIn({
      accessToken: 't', expiresAt: '2999-01-01T00:00:00Z', user: { id: 'u-1', username: 'u', displayName: 'U', role },
    });
    controller = TestBed.inject(HttpTestingController);
  };

  afterEach(() => {
    controller.verify();
    sessionStorage.clear();
    vi.restoreAllMocks();
  });

  const text = (el: Element | null | undefined) => el?.textContent?.replace(/\s+/g, ' ').trim();
  const e14 = () => controller.expectOne(apiPaths.payments(CLAIM));

  /** Opens the Payments section, answers E11 and leaves E14 pending. */
  const open = async (summary = claimSummary()) => {
    const harness = await RouterTestingHarness.create();
    await TestBed.inject(Router).navigateByUrl(`/claims/${CLAIM}/payments`);
    TestBed.tick();
    controller.expectOne(apiPaths.claim(CLAIM)).flush(summary);
    await new Promise((resolve) => setTimeout(resolve));
    TestBed.tick();
    harness.detectChanges();
    const section = harness.fixture.debugElement.query(By.directive(PaymentsSectionComponent));
    return {
      harness,
      root: harness.routeNativeElement as HTMLElement,
      section: section.componentInstance as PaymentsSectionComponent,
      store: section.injector.get(ClaimStore),
    };
  };

  const answer = async (harness: RouterTestingHarness, details: PaymentDetail[] = DETAILS) => {
    e14().flush(details);
    await harness.fixture.whenStable();
  };

  const openMenu = async (harness: RouterTestingHarness, root: HTMLElement, paymentNumber: number) => {
    root.querySelector<HTMLButtonElement>(`[data-payment-number="${paymentNumber}"] .py-payments__menu`)!.click();
    await harness.fixture.whenStable();
    const panels = document.querySelectorAll<HTMLElement>('.mat-mdc-menu-panel');
    return panels[panels.length - 1]; // the one just opened; closed panels may still be leaving
  };

  it('lists the claim payments with E14 sub-rows: linked retry, failure and cancel reasons (FR-68, AC-41.1)', async () => {
    setUp();
    const { harness, root, store } = await open();
    await answer(harness);
    expect(store.openedSections().has('payments')).toBe(true);
    const headers = [...root.querySelectorAll('.py-payments__table thead th')].map((th) => text(th));
    expect(headers).toEqual(['#Payment number', 'Status', 'Cost type', 'Payee', 'Gross', 'Excess', 'Net',
      'Requested (UTC)', 'Confirmed (UTC)', 'Reference', 'Actions']);
    const cells = (n: number) => [...root.querySelectorAll(`[data-payment-number="${n}"] .py-payments__row > *`)]
      .slice(1, 11).map((c) => text(c.querySelector('.py-chip__text') ?? c)); // the chip's icon ligature is not text
    expect(cells(5)).toEqual(['5', 'Requested', 'Expense · Surveyor', 'Kestrel Surveys (Vendor)', 'GBP 250.00',
      'GBP 0.00', 'GBP 250.00', '13 Dec 2026, 10:00 UTC', '—not applicable',
      '—not applicable']);
    expect(cells(3)).toEqual(['3', 'Confirmed', 'Indemnity', 'Jane Doe (Claimant) Account ****1234, synthetic',
      'GBP 1,500.00', 'GBP 500.00', 'GBP 1,000.00', '13 Dec 2026, 10:00 UTC', '13 Dec 2026, 10:05 UTC', 'SIM-000123']);
    const notes = (n: number) => [...root.querySelectorAll(`[data-payment-number="${n}"] .py-payments__notes li`)].map((li) => text(li));
    expect(notes(5)).toEqual(['Retry of #2']);
    expect(notes(3)).toEqual([]);
    expect(notes(2)).toEqual(['Simulated rejection', 'Retried as #5']);
    expect(notes(1)).toEqual(['Cancel reason: Wrong invoice amount entered']);
    expect(root.querySelectorAll('.py-payments__table input')).toHaveLength(0);
  });

  it('offers the row actions the server allows, Retry disabled with the server reason, and View history', async () => {
    setUp();
    const cancelClosed = new Subject<ClaimDialogResult | undefined>();
    const cancelDialog = vi.spyOn(CancelPaymentDialogComponent, 'open')
      .mockReturnValue({ afterClosed: () => cancelClosed.asObservable() } as never);
    const takeOver = vi.spyOn(TakeOverDialogComponent, 'open').mockReturnValue({ afterClosed: () => new Subject().asObservable() } as never);
    const noteDialog = vi.spyOn(FileNoteDialogComponent, 'open')
      .mockReturnValue({ afterClosed: () => new Subject<ClaimDialogResult | undefined>().asObservable() } as never);
    const failed = payment(6, { status: 'Failed', retryUnavailableReason: 'Indemnity can be paid only on an approved claim. Approve the claim again to retry.' });
    const { harness, root, section, store } = await open(claimSummary({ payments: [...PAYMENTS, failed, payment(7, { ...KESTREL, status: 'Failed', allowedActions: ['Retry'] })] }));
    await answer(harness);
    const retryClosed = new Subject<ClaimDialogResult | undefined>();
    const requestDialog = vi.spyOn(RequestPaymentDialogComponent, 'open')
      .mockReturnValue({ afterClosed: () => retryClosed.asObservable() } as never);

    let panel = await openMenu(harness, root, 5);
    expect([...panel.querySelectorAll('[mat-menu-item]')].map((i) => text(i))).toEqual(['Cancel payment…', 'View history']);
    panel.querySelector<HTMLButtonElement>('.py-payment-action-Cancel')!.click();
    // T9.17, T9.17a (code audit T9.12 item 2, R5-2): D-12 opens from the section through its helper, with
    // the section's injector, which resolves the page's store; a next-step result goes to openNextStep.
    const [dialog, data] = cancelDialog.mock.calls[0] as unknown as [MatDialog, { injector: Injector; paymentNumber: number }];
    expect(dialog).toBe(TestBed.inject(MatDialog));
    expect(data.paymentNumber).toBe(5);
    expect(data.injector.get(ClaimStore)).toBe(store);
    cancelClosed.next({ next: 'TakeOver' });
    expect(takeOver).toHaveBeenCalledTimes(1);
    await harness.fixture.whenStable();

    panel = await openMenu(harness, root, 3);
    expect([...panel.querySelectorAll('[mat-menu-item]')].map((i) => text(i))).toEqual(['Record as made in error…', 'View history']);
    expect(panel.querySelector('.py-payments__view-history')?.getAttribute('href')).toBe(`/claims/${CLAIM}/history`);
    panel.querySelector<HTMLButtonElement>('.py-payment-action-RecordAsMadeInError')!.click();
    // T9.18 (FR-72, US-42; R5-2): D-17 opens through its helper, pre-filled from the row's reference, with the
    // section's injector (which reaches the page's ClaimStore); nothing is emitted.
    expect(noteDialog).toHaveBeenCalledTimes(1);
    const [matDialog, noteData] = noteDialog.mock.calls[0];
    expect(matDialog).toBe(TestBed.inject(MatDialog));
    expect(noteData.madeInErrorReference).toBe('SIM-000123');
    expect(noteData.injector.get(ClaimStore)).toBe(store);
    await harness.fixture.whenStable();

    panel = await openMenu(harness, root, 6);
    const disabled = panel.querySelector<HTMLButtonElement>('.py-payments__retry-unavailable')!;
    expect(disabled.disabled).toBe(true);
    expect(text(disabled)).toBe('Retry… Indemnity can be paid only on an approved claim. Approve the claim again to retry.');
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
    await harness.fixture.whenStable();

    panel = await openMenu(harness, root, 7);
    panel.querySelector<HTMLButtonElement>('.py-payment-action-Retry:not([disabled])')!.click();
    // T9.16.2 (FR-65, AC-39.4; R5-2): Retry opens D-10 in retry mode through its helper, linked to the
    // failed payment, with the section's injector; a next-step result goes to openNextStep.
    expect(requestDialog).toHaveBeenCalledTimes(1);
    const [retryMatDialog, retryData] = requestDialog.mock.calls[0];
    expect(retryMatDialog).toBe(TestBed.inject(MatDialog));
    expect(retryData.retryOfPaymentNumber).toBe(7);
    expect(retryData.costType).toBeUndefined();
    expect(retryData.injector.get(ClaimStore)).toBe(store);
    retryClosed.next({ next: 'TakeOver' });
    expect(takeOver).toHaveBeenCalledTimes(2);
    expect(cancelDialog).toHaveBeenCalledTimes(1);
    // Code audit T9.12 item 2: every row action opens its dialog; the section has no output to emit on.
    expect('paymentAction' in section).toBe(false);
    expect('action' in section).toBe(false);
  });

  it('focus after D-12 (header rule, T9.14a item 10, T9.15b): still while a chained dialog is open, then the row menu button once the menu item has gone', async () => {
    setUp();
    const first = new Subject<ClaimDialogResult | undefined>();
    const second = new Subject<ClaimDialogResult | undefined>();
    vi.spyOn(CancelPaymentDialogComponent, 'open').mockReturnValue({ afterClosed: () => first.asObservable() } as never);
    const takeOver = vi.spyOn(TakeOverDialogComponent, 'open').mockReturnValue({ afterClosed: () => second.asObservable() } as never);
    const { harness, root } = await open();
    await answer(harness);
    const panel = await openMenu(harness, root, 5);
    const item = panel.querySelector<HTMLButtonElement>('.py-payment-action-Cancel')!;
    item.focus();
    item.click();
    // The menu item, the captured trigger, leaves the DOM with the menu (condition wait).
    await vi.waitFor(() => {
      TestBed.tick();
      expect(item.isConnected).toBe(false);
    });
    const inDialog = document.createElement('button');
    document.body.appendChild(inDialog);
    inDialog.focus();
    first.next({ next: 'TakeOver' });
    await harness.fixture.whenStable();
    expect(takeOver).toHaveBeenCalledTimes(1);
    expect(document.activeElement).toBe(inDialog);
    second.next(undefined);
    await harness.fixture.whenStable();
    expect(document.activeElement).toBe(root.querySelector('[data-payment-number="5"] .py-payments__menu'));
    inDialog.remove();
  });

  it('shows the request button and the transfer-page link the server allows, with the waiting count (T9.17)', async () => {
    setUp();
    const { harness, root } = await open();
    await answer(harness);
    expect(text(root.querySelector('.py-payments .py-action-RequestIndemnityPayment'))).toBe('Request payment (Indemnity)');
    expect(root.querySelector('.py-payments .py-action-RequestExpensePayment')).toBeNull();
    const transfer = root.querySelector<HTMLAnchorElement>('.py-payments .py-action-OpenTransferPage')!;
    expect(transfer.tagName).toBe('A');
    expect(text(transfer)).toBe('Open transfer page (1 waiting)');
    expect(transfer.getAttribute('href')).toBe(`/claims/${CLAIM}/transfer`);
    transfer.click();
    await harness.fixture.whenStable();
    expect(TestBed.inject(Router).url).toBe(`/claims/${CLAIM}/transfer`);
  });

  for (const [action, costType] of [['RequestIndemnityPayment', 'Indemnity'], ['RequestExpensePayment', 'Expense']] as const) {
    it(`${action} opens D-10 on ${costType} with the section's injector; focus goes back to the button (T9.16.2)`, async () => {
      setUp();
      const closed = new Subject<ClaimDialogResult | undefined>();
      const requestDialog = vi.spyOn(RequestPaymentDialogComponent, 'open')
        .mockReturnValue({ afterClosed: () => closed.asObservable() } as never);
      const { harness, root, store } = await open(claimSummary({ allowedActions: [action] }));
      await answer(harness);
      const button = root.querySelector<HTMLButtonElement>(`.py-payments .py-action-${action}`)!;
      button.focus();
      button.click();
      const [matDialog, data] = requestDialog.mock.calls[0];
      expect(matDialog).toBe(TestBed.inject(MatDialog));
      expect(data.costType).toBe(costType);
      expect(data.retryOfPaymentNumber).toBeUndefined();
      expect(data.injector.get(ClaimStore)).toBe(store);
      button.blur();
      closed.next(undefined);
      await harness.fixture.whenStable();
      expect(document.activeElement).toBe(button);
    });
  }

  it('shows the table to the Manager with no row menu and no buttons (AC-38.4)', async () => {
    setUp('Manager');
    const { harness, root } = await open(claimSummary({ allowedActions: [] }));
    await answer(harness);
    expect(root.querySelectorAll('.py-payments__row')).toHaveLength(4);
    expect(root.querySelector('.py-payments__menu')).toBeNull();
    expect(root.querySelector('.py-payments__actions')).toBeNull();
  });

  it('expands the state history (M-03) with aria-expanded and the reduced-motion duration token', async () => {
    setUp();
    const { harness, root } = await open();
    await answer(harness);
    const toggle = root.querySelector<HTMLButtonElement>('[data-payment-number="3"] .py-payments__toggle')!;
    const region = root.querySelector<HTMLElement>('#py-payment-history-3')!;
    expect(toggle.getAttribute('aria-label')).toBe('State history of payment #3');
    expect(toggle.getAttribute('aria-expanded')).toBe('false');
    expect(toggle.getAttribute('aria-controls')).toBe('py-payment-history-3');
    expect(region.classList).not.toContain('py-expand--open');
    expect(region.hasAttribute('inert')).toBe(true);
    expect([...region.querySelectorAll('li')].map((li) => text(li))).toEqual([
      'Requested · Adjuster A · 13 Dec 2026, 10:00 UTC',
      'Requested → Confirmed · Adjuster A · 13 Dec 2026, 10:05 UTC Reference: SIM-000123',
    ]);
    toggle.click();
    await harness.fixture.whenStable();
    expect(toggle.getAttribute('aria-expanded')).toBe('true');
    expect(region.classList).toContain('py-expand--open');
    expect(region.hasAttribute('inert')).toBe(false);
    // The expand and chevron transitions use only the M-03 token, which the global reduced-motion rule sets to 0 ms.
    const css = [...document.querySelectorAll('style')].map((s) => s.textContent ?? '').join('\n');
    const expandRules = css.match(/\.py-expand[^{]*\{[^}]*\}/g) ?? [];
    expect(expandRules.length).toBeGreaterThan(0);
    for (const rule of expandRules.filter((r) => r.includes('transition'))) {
      expect(rule).toContain('var(--py-duration-expand)');
      expect(rule).not.toMatch(/\d+ms/);
    }
    toggle.click();
    await harness.fixture.whenStable();
    expect(toggle.getAttribute('aria-expanded')).toBe('false');
  });

  it('shows each reference whole in a nowrap element; the table scrolls inside its labelled region (T3.08 B-4)', async () => {
    setUp();
    const { harness, root } = await open();
    await answer(harness);
    const cell = root.querySelector('[data-payment-number="3"] .py-payments__reference')!;
    expect(cell.textContent).toBe('SIM-000123');
    const line = [...root.querySelectorAll('#py-payment-history-3 .py-payments__history-extra')].at(-1)!;
    expect(text(line)).toBe('Reference: SIM-000123');
    expect(line.querySelector('.py-payments__reference')!.textContent).toBe('SIM-000123');
    // Never truncated, no ellipsis: the class only stops breaks inside the reference.
    const css = [...document.querySelectorAll('style')].map((s) => s.textContent ?? '').join('\n');
    const rule = css.match(/\.py-payments__reference[^{]*\{[^}]*\}/)?.[0] ?? '';
    expect(rule).toContain('white-space: nowrap');
    expect(rule).not.toMatch(/overflow|text-overflow|ellipsis/);
    const region = root.querySelector<HTMLElement>('.py-payments__scroll')!;
    expect(region.getAttribute('role')).toBe('region');
    expect(region.getAttribute('tabindex')).toBe('0');
    expect(region.getAttribute('aria-label')).toBe('Payments on this claim');
    expect(css).toMatch(/\.py-payments__scroll[^{]*\{[^}]*overflow-x: auto/);
  });

  it('shows "No payments on this claim." when there are none', async () => {
    setUp();
    const { harness, root } = await open(claimSummary({ payments: [] }));
    await answer(harness, []);
    expect(text(root.querySelector('.py-payments__empty'))).toBe('No payments on this claim.');
  });

  it('does not read E14 again after an append (appends never touch payments, code audit T9.12 item 1)', async () => {
    setUp();
    const { harness, store } = await open();
    await answer(harness);
    store.applyAppend([], { fileNotes: 1 });
    TestBed.tick();
    await harness.fixture.whenStable();
    controller.expectNone(apiPaths.payments(CLAIM));
  });

  it('focus after D-17 (the same opener rule as D-12): the row menu button once the menu item has gone', async () => {
    setUp();
    const closed = new Subject<ClaimDialogResult | undefined>();
    vi.spyOn(FileNoteDialogComponent, 'open').mockReturnValue({ afterClosed: () => closed.asObservable() } as never);
    const { harness, root } = await open();
    await answer(harness);
    const panel = await openMenu(harness, root, 3);
    const item = panel.querySelector<HTMLButtonElement>('.py-payment-action-RecordAsMadeInError')!;
    item.focus();
    item.click();
    // The menu item, the captured trigger, leaves the DOM with the menu (condition wait).
    await vi.waitFor(() => {
      TestBed.tick();
      expect(item.isConnected).toBe(false);
    });
    (document.activeElement as HTMLElement | null)?.blur();
    closed.next(undefined);
    await harness.fixture.whenStable();
    expect(document.activeElement).toBe(root.querySelector('[data-payment-number="3"] .py-payments__menu'));
  });

  it('Request payment: when its button has gone after the close, focus goes to the claim h1 (no menu fallback; code audit T9.18 F1)', async () => {
    setUp();
    const closed = new Subject<ClaimDialogResult | undefined>();
    vi.spyOn(RequestPaymentDialogComponent, 'open').mockReturnValue({ afterClosed: () => closed.asObservable() } as never);
    const { harness, root, store } = await open();
    await answer(harness);
    const button = root.querySelector<HTMLButtonElement>('.py-payments .py-action-RequestIndemnityPayment')!;
    button.focus();
    button.click();
    // D-10 succeeded; the server no longer allows another indemnity payment, so the button has gone.
    store.applyCommandResult(claimSummary({ version: 8, allowedActions: ['OpenTransferPage'] }));
    closed.next(store.summary()!);
    TestBed.tick();
    // A new version: the section reads E14 again.
    e14().flush(DETAILS);
    await harness.fixture.whenStable();
    expect(button.isConnected).toBe(false);
    expect(document.activeElement).toBe(document.querySelector('h1.py-claim-header__number'));
  });

  it('reads E14 again after a versioned command', async () => {
    setUp();
    const { harness, store } = await open();
    await answer(harness);
    store.applyCommandResult(claimSummary({ version: 8 }));
    TestBed.tick();
    await answer(harness);
  });

  describe('a failed read (QH54-05)', () => {
    for (const [status, code] of [[429, 'RATE_LIMITED'], [504, 'REQUEST_TIMEOUT']] as const) {
      it(`${status} ${code} shows the server's detail with Check again, which reads E14 again`, async () => {
        setUp();
        const { harness, root } = await open();
        e14().flush(problem(status, code, 'Try again.'), { status, statusText: code });
        await harness.fixture.whenStable();
        expect(text(root.querySelector('.py-payments .py-refusal-alert__text'))).toBe('Try again.');
        expect(root.querySelectorAll('.py-payments__row')).toHaveLength(4);
        root.querySelector<HTMLButtonElement>('.py-payments .py-refusal-alert__action')!.click();
        TestBed.tick();
        await answer(harness);
        expect(root.querySelector('.py-payments .py-refusal-alert')).toBeNull();
      });
    }

    it('a network failure shows the fallback text with Check again', async () => {
      setUp();
      const { harness, root } = await open();
      e14().error(new ProgressEvent('error'));
      await harness.fixture.whenStable();
      expect(text(root.querySelector('.py-payments .py-refusal-alert__text'))).toBe("Couldn't load the payment details.");
      root.querySelector<HTMLButtonElement>('.py-payments .py-refusal-alert__action')!.click();
      TestBed.tick();
      await answer(harness);
      expect(root.querySelector('.py-payments .py-refusal-alert')).toBeNull();
    });
  });

  describe('focus from History (AC-15.3, R1-1, ui-spec S-08c)', () => {
    let scroll: ReturnType<typeof vi.fn<(arg?: boolean | ScrollIntoViewOptions) => void>>;
    const hint = (ref: string, kind = 'Payment'): NavigationExtras => ({ state: { pyFocus: { kind, ref } } });

    beforeEach(() => {
      scroll = vi.fn<(arg?: boolean | ScrollIntoViewOptions) => void>();
      Element.prototype.scrollIntoView = scroll;
    });

    afterEach(() => {
      delete (Element.prototype as Partial<Element>).scrollIntoView;
    });

    /** Opens the claim page on History, then Payments with `extras` (as a History link would); E14 is left pending. */
    const arrive = async (extras: NavigationExtras) => {
      setUp();
      const harness = await RouterTestingHarness.create(`/claims/${CLAIM}/history`);
      await vi.waitFor(() => {
        TestBed.tick();
        controller.expectOne(apiPaths.claim(CLAIM)).flush(claimSummary());
      });
      await harness.fixture.whenStable();
      await TestBed.inject(Router).navigateByUrl(`/claims/${CLAIM}/payments`, extras);
      const details = await vi.waitFor(() => {
        TestBed.tick();
        return e14();
      });
      harness.detectChanges(); // not whenStable: E14 is pending
      const section = harness.fixture.debugElement.query(By.directive(PaymentsSectionComponent));
      return { harness, details, root: section.nativeElement as HTMLElement, store: section.injector.get(ClaimStore) };
    };

    const mainRow = (root: HTMLElement, n: number) => root.querySelector<HTMLElement>(`#py-payment-${n}`)!;

    it('focuses the payment main row from the claim summary, before E14 answers, without expanding it', async () => {
      const { harness, details, root } = await arrive(hint('3'));
      await vi.waitFor(() => expect(document.activeElement?.id).toBe('py-payment-3'));
      const row = mainRow(root, 3);
      expect(row.matches('tr.py-payments__row')).toBe(true);
      expect(row.getAttribute('tabindex')).toBe('-1');
      expect(document.activeElement).toBe(row);
      expect(scroll).toHaveBeenCalledExactlyOnceWith({ block: 'nearest' });
      expect(scroll.mock.contexts[0]).toBe(row);
      details.flush(DETAILS);
      await harness.fixture.whenStable();
      expect(document.activeElement).toBe(row);
      expect(row.querySelector('.py-payments__toggle')?.getAttribute('aria-expanded')).toBe('false');
      expect(root.querySelector('.py-expand--open')).toBeNull();
      expect(scroll).toHaveBeenCalledTimes(1);
    });

    it('an E14 failure keeps the row focused and shows the E14 alert', async () => {
      const { harness, details, root } = await arrive(hint('3'));
      details.flush(problem(500, 'INTERNAL_ERROR', 'Something went wrong.'), { status: 500, statusText: 'Server Error' });
      await harness.fixture.whenStable();
      expect(root.querySelector('.py-payments .py-refusal-alert')).not.toBeNull();
      expect(document.activeElement).toBe(mainRow(root, 3));
    });

    it('renders every main row with its id and tabindex="-1", with or without a hint', async () => {
      const { harness, details, root } = await arrive({});
      details.flush(DETAILS);
      await harness.fixture.whenStable();
      const rows = [...root.querySelectorAll('tr.py-payments__row')];
      expect(rows.map((r) => r.id)).toEqual(['py-payment-5', 'py-payment-3', 'py-payment-2', 'py-payment-1']);
      expect(rows.every((r) => r.getAttribute('tabindex') === '-1')).toBe(true);
      expect(document.activeElement).toBe(document.body);
    });

    it('focuses nothing for a payment not in the list, with no alert and no console error', async () => {
      const error = vi.spyOn(console, 'error');
      const { harness, details, root } = await arrive(hint('9'));
      details.flush(DETAILS);
      await harness.fixture.whenStable();
      expect(document.activeElement).toBe(document.body);
      expect(root.querySelector('.py-refusal-alert')).toBeNull();
      expect(scroll).not.toHaveBeenCalled();
      expect(error).not.toHaveBeenCalled();
    });

    it('ignores a hint of another kind', async () => {
      const { harness, details } = await arrive(hint('3', 'ReserveMovement'));
      details.flush(DETAILS);
      await harness.fixture.whenStable();
      expect(document.activeElement).toBe(document.body);
      expect(scroll).not.toHaveBeenCalled();
    });

    it('ignores a replaceUrl: true navigation (a reload)', async () => {
      const { harness, details } = await arrive({ ...hint('3'), replaceUrl: true });
      details.flush(DETAILS);
      await harness.fixture.whenStable();
      expect(document.activeElement).toBe(document.body);
      expect(scroll).not.toHaveBeenCalled();
    });

    it('never moves focus again on a later re-read', async () => {
      const { harness, details, root, store } = await arrive(hint('3'));
      details.flush(DETAILS);
      await harness.fixture.whenStable();
      expect(document.activeElement).toBe(mainRow(root, 3));
      (document.activeElement as HTMLElement).blur();
      store.applyCommandResult(claimSummary({ version: 8 }));
      TestBed.tick();
      e14().flush(DETAILS);
      await harness.fixture.whenStable();
      expect(document.activeElement).toBe(document.body);
      expect(scroll).toHaveBeenCalledTimes(1);
    });

    it('drops the hint on a failed claim summary read (the Payments list)', async () => {
      setUp();
      const harness = await RouterTestingHarness.create('/frame/blank');
      await vi.waitFor(() => {
        TestBed.tick();
        controller.expectOne(apiPaths.claim(CLAIM))
          .flush(problem(500, 'INTERNAL_ERROR', 'Something went wrong.'), { status: 500, statusText: 'Server Error' });
      });
      await harness.fixture.whenStable();
      await TestBed.inject(Router).navigateByUrl('/frame/payments', hint('3'));
      await harness.fixture.whenStable();
      const section = harness.fixture.debugElement.query(By.directive(PaymentsSectionComponent));
      section.injector.get(ClaimStore).reload();
      await vi.waitFor(() => {
        TestBed.tick();
        controller.expectOne(apiPaths.claim(CLAIM)).flush(claimSummary());
      });
      const details = await vi.waitFor(() => {
        TestBed.tick();
        return e14();
      });
      details.flush(DETAILS);
      await harness.fixture.whenStable();
      expect((section.nativeElement as HTMLElement).querySelector('#py-payment-3')).not.toBeNull();
      expect(document.activeElement).toBe(document.body);
      expect(scroll).not.toHaveBeenCalled();
    });
  });
});

describe('PaymentsSectionComponent: dialog lifetime (code audit T9.18 F1, design "Lifetime")', () => {
  let controller: HttpTestingController;
  let unhandled: unknown[];
  let previous: typeof config.onUnhandledError;

  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          {
            path: 'claims/:claimNumber',
            component: ClaimPageComponent,
            children: [
              { path: 'payments', component: PaymentsSectionComponent },
              { path: 'history', component: Blank },
            ],
          },
        ], withComponentInputBinding()),
        provideLocationMocks(),
        provideHttpClient(), provideHttpClientTesting(),
        { provide: ReferenceStore, useValue: REFERENCE },
      ],
    });
    TestBed.inject(SessionStore).signIn({
      accessToken: 't', expiresAt: '2999-01-01T00:00:00Z', user: { id: 'u-1', username: 'u', displayName: 'U', role: 'Adjuster' },
    });
    controller = TestBed.inject(HttpTestingController);
    // An error thrown in a subscriber (such as NG0911 from a render hook on a destroyed view) lands here.
    unhandled = [];
    previous = config.onUnhandledError;
    config.onUnhandledError = (error) => unhandled.push(error);
  });

  afterEach(() => {
    config.onUnhandledError = previous;
    controller.verify();
    sessionStorage.clear();
    vi.restoreAllMocks();
  });

  const cases: [string, ClaimDialogResult | undefined][] = [['dismissed', undefined], ['with a next step', { next: 'TakeOver' }]];
  for (const [name, result] of cases) {
    it(`browser Back while D-12 is open destroys Payments; the dialog closing afterwards (${name}) throws no error and opens nothing`, async () => {
      const closed = new Subject<ClaimDialogResult | undefined>();
      vi.spyOn(CancelPaymentDialogComponent, 'open').mockReturnValue({ afterClosed: () => closed.asObservable() } as never);
      const takeOver = vi.spyOn(TakeOverDialogComponent, 'open');
      const harness = await RouterTestingHarness.create();
      const router = TestBed.inject(Router);
      // Listen to the location (popstate), as the app does once bootstrapped, so Back navigates.
      router.initialNavigation();
      await router.navigateByUrl(`/claims/${CLAIM}/history`);
      TestBed.tick();
      controller.expectOne(apiPaths.claim(CLAIM)).flush(claimSummary());
      await router.navigateByUrl(`/claims/${CLAIM}/payments`);
      await new Promise((resolve) => setTimeout(resolve));
      TestBed.tick();
      harness.detectChanges();
      controller.expectOne(apiPaths.payments(CLAIM)).flush(DETAILS);
      await harness.fixture.whenStable();
      const root = harness.routeNativeElement as HTMLElement;
      root.querySelector<HTMLButtonElement>('[data-payment-number="5"] .py-payments__menu')!.click();
      await harness.fixture.whenStable();
      const panels = document.querySelectorAll<HTMLElement>('.mat-mdc-menu-panel');
      panels[panels.length - 1].querySelector<HTMLButtonElement>('.py-payment-action-Cancel')!.click();
      const outside = document.createElement('button');
      document.body.appendChild(outside);
      outside.focus();
      TestBed.inject(Location).back();
      await vi.waitFor(() => {
        TestBed.tick();
        expect(router.url).toBe(`/claims/${CLAIM}/history`);
        expect(harness.fixture.debugElement.query(By.directive(PaymentsSectionComponent))).toBeNull();
      });
      // The dialog's close (closeOnNavigation, after its exit animation) comes after the section has gone.
      closed.next(result);
      closed.complete();
      await new Promise((resolve) => setTimeout(resolve));
      TestBed.tick();
      harness.detectChanges();
      expect(unhandled).toEqual([]);
      expect(takeOver).not.toHaveBeenCalled();
      expect(document.activeElement).toBe(outside);
      outside.remove();
    });
  }
});
