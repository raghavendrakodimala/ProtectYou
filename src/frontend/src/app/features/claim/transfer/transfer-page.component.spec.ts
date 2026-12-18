import { Component, Injector } from '@angular/core';
import { Location } from '@angular/common';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideLocationMocks } from '@angular/common/testing';
import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { MatDialog, MatDialogRef } from '@angular/material/dialog';
import { Router, provideRouter, withComponentInputBinding } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { Subject, config } from 'rxjs';
import { routes } from '../../../app.routes';
import { authGuard } from '../../../core/guards/auth.guard';
import { roleGuard } from '../../../core/guards/role.guard';
import { apiPaths } from '../../../core/api/api-paths';
import { ClaimSummary, CostTypeFigures, Money, PaymentSummary } from '../../../core/models/api.models';
import { ReferenceStore } from '../../../core/reference/reference.store';
import { SessionStore } from '../../../core/session/session.store';
import { ClaimStore } from '../claim.store';
import { CancelPaymentDialogComponent } from '../dialogs/cancel-payment-dialog.component';
import { ClaimDialogResult } from '../dialogs/claim-command-dialog';
import { RequestPaymentDialogComponent } from '../dialogs/request-payment-dialog.component';
import { SendPaymentDialogComponent } from '../dialogs/send-payment-dialog.component';
import { SimulateRejectionDialogComponent } from '../dialogs/simulate-rejection-dialog.component';
import { TakeOverDialogComponent } from '../dialogs/take-over-dialog.component';
import { TransferPageComponent } from './transfer-page.component';
import { moneyStub } from '../../../testing/reference-stub';

const CLAIM = 'UK-MOT-000123';
const GBP = (amount: string): Money => ({ amount, currency: 'GBP' });
const figures = (): CostTypeFigures => ({
  reserve: GBP('0.00'), paid: GBP('0.00'), waiting: GBP('0.00'), outstanding: GBP('0.00'),
  availableToPay: GBP('0.00'), incurred: GBP('0.00'), floor: GBP('0.00'),
});

const payment = (overrides: Partial<PaymentSummary> = {}): PaymentSummary => ({
  paymentNumber: 4, costType: 'Indemnity', payeeType: 'Repairer', payeeId: 'r-1', payeeName: 'Northside Motors',
  payeeMaskedLabel: 'Account ****1234, synthetic', expenseLabel: null, gross: GBP('800.00'),
  excessApplied: GBP('0.00'), net: GBP('800.00'), status: 'Requested', awaitingApproval: false, requestedAt: '2026-12-15T09:30:00Z',
  confirmedAt: null, reference: null, retryOfPaymentNumber: null, retriedByPaymentNumber: null,
  allowedActions: ['Send', 'SimulateBankRejection', 'Cancel'], retryUnavailableReason: null, ...overrides,
});

const summary = (payments: PaymentSummary[] = [payment()], version = 11): ClaimSummary => ({
  claimNumber: CLAIM, version, businessToday: '2026-12-15', status: 'Approved', outcome: null, closure: null,
  assignee: { id: 'u-1', displayName: 'Adjuster A' }, followUpDate: null, reopenCount: 0,
  reportedAt: '2026-12-05T09:14:00Z', ageDays: 10, loss: { description: 'Collision', dateOfLoss: '2026-12-03', location: 'Leeds' },
  policy: {
    policyNumber: 'MOT-UK-778812', line: 'Motor', market: 'UK', currency: 'GBP', inceptionDate: '2026-01-01',
    expiryDate: '2026-12-31', cancellationDate: null, excess: GBP('500.00'), remainingExcess: GBP('0.00'),
    sumInsured: null, policyholderName: 'Jane Doe',
  },
  claimant: { id: '6f1c2a9e-3b4d-4e5f-8a7b-0c1d2e3f4a5b', name: 'Jane Doe', phone: '+44', email: 'jane@example.test', address: 'Leeds' },
  riskObject: { kind: 'Vehicle', registration: 'AB12 CDE', make: 'Ford', model: 'Focus', address: null },
  financials: { indemnity: figures(), expense: figures(), total: figures() },
  sectionCounts: { payments: payments.length, documents: 0, messages: 0, fileNotes: 0, letters: 0 },
  flags: [], coverageAlert: false, coverageOverridden: false, excessNotYetDeducted: null, surveyorAdvisory: false,
  allowedActions: ['OpenTransferPage'], releaseOnClose: [], payments, lastChange: null,
});

const REFERENCE = { ...moneyStub((currency: string) => (currency === 'GBP' ? 2 : undefined)) };

const problem = (status: number, code: string, detail: string, traceId = 'trace-1') =>
  ({ code, status, detail, traceId, extensions: {} });

/** The ui-spec S-09 sample: #4 to Northside Motors, #5 to Kestrel Surveys (retry of #2), and #3 already confirmed. */
const NORTHSIDE = payment();
const KESTREL = payment({
  paymentNumber: 5, costType: 'Expense', payeeType: 'Vendor', payeeName: 'Kestrel Surveys', expenseLabel: 'Surveyor',
  payeeMaskedLabel: 'Account ****8841, synthetic', gross: GBP('250.00'), net: GBP('250.00'), retryOfPaymentNumber: 2,
});
const CONFIRMED_3 = payment({ paymentNumber: 3, status: 'Confirmed', reference: 'SIM-000123', allowedActions: [] });

@Component({ standalone: true, template: '' })
class Blank {}

/** A dialog ref stand-in whose close the spec drives. */
const fakeRef = () => {
  const closed = new Subject<ClaimDialogResult | undefined>();
  return { ref: { afterClosed: () => closed.asObservable() } as unknown as MatDialogRef<never, ClaimDialogResult>, closed };
};

/** The dialog data an `open` spy received: this page's injector (it resolves the page's store) and the payment. */
const openedWith = (spy: { mock: { calls: unknown[][] } }, store: ClaimStore, paymentNumber: number) => {
  const [dialog, data] = spy.mock.calls[0] as [MatDialog, { injector: Injector; paymentNumber: number }];
  expect(dialog).toBe(TestBed.inject(MatDialog));
  expect(data.paymentNumber).toBe(paymentNumber);
  expect(data.injector.get(ClaimStore)).toBe(store);
};

describe('TransferPageComponent (S-09)', () => {
  let controller: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          { path: 'claims/:claimNumber/transfer', component: TransferPageComponent },
          { path: 'claims/:claimNumber/payments', component: Blank },
        ], withComponentInputBinding()),
        provideHttpClient(), provideHttpClientTesting(),
        { provide: ReferenceStore, useValue: REFERENCE },
      ],
    });
    TestBed.inject(SessionStore).signIn({
      accessToken: 't', expiresAt: '2999-01-01T00:00:00Z',
      user: { id: 'u-1', username: 'a', displayName: 'Adjuster A', role: 'Adjuster' },
    });
    controller = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    TestBed.inject(MatDialog).closeAll();
    controller.verify();
    sessionStorage.clear();
    vi.restoreAllMocks();
  });

  const text = (el: Element | null | undefined) => el?.textContent?.replace(/\s+/g, ' ').trim();
  const stable = async (harness: RouterTestingHarness) => {
    await new Promise((resolve) => setTimeout(resolve));
    TestBed.tick();
    harness.detectChanges();
  };

  /** Opens S-09 and answers E11 with `claim` (or leaves it pending). */
  const open = async (claim: ClaimSummary | null = summary([KESTREL, NORTHSIDE, CONFIRMED_3])) => {
    const harness = await RouterTestingHarness.create();
    await TestBed.inject(Router).navigateByUrl(`/claims/${CLAIM}/transfer`);
    TestBed.tick();
    const page = harness.fixture.debugElement.query(By.directive(TransferPageComponent));
    const store = page.injector.get(ClaimStore);
    if (claim) {
      controller.expectOne(apiPaths.claim(CLAIM)).flush(claim);
      await stable(harness);
    }
    return { harness, root: harness.routeNativeElement as HTMLElement, store };
  };

  const cards = (root: HTMLElement) => [...root.querySelectorAll('app-transfer-card')]
    .map((c) => text(c.querySelector('.py-transfer-card__title')));

  it('is routed at /claims/:claimNumber/transfer for Adjusters only, with the claim number in the title', () => {
    const shell = routes.find((r) => r.path === '' && r.loadComponent);
    const route = shell?.children?.find((r) => r.path === 'claims/:claimNumber/transfer');
    expect(route?.title).toBe('transfer.title');
    expect(route?.canActivate).toHaveLength(2);
    expect(route?.canActivate?.[0]).toBe(authGuard);
    expect(String(route?.canActivate?.[1])).toBe(String(roleGuard('Adjuster')));
    const index = shell!.children!.indexOf(route!);
    expect(index).toBeLessThan(shell!.children!.findIndex((r) => r.path === 'claims/:claimNumber'));
  });

  it('has its own ClaimStore, loads E11 on entry and shows the waiting payments with the SIMULATED banner', async () => {
    const { root, store } = await open();
    expect(store).not.toBe(TestBed.inject(ClaimStore, null));
    expect(text(root.querySelector('h1'))).toBe(`Simulated transfer · ${CLAIM}`);
    expect(text(root.querySelector('.py-transfer__banner p')))
      .toBe('SIMULATED — no real money moves. Payee accounts are fictional and masked. No bank details are collected.');
    expect(text(root.querySelector('.py-as-of, app-as-of'))).toContain('Loaded');
    expect(cards(root)).toEqual(['Payment #5 · Expense · Surveyor', 'Payment #4 · Indemnity']);
    const back = root.querySelector<HTMLAnchorElement>('.py-transfer__back')!;
    expect(text(back)?.replace('chevron_left', '').trim()).toBe(`Back to ${CLAIM} · Payments`); // the icon ligature is aria-hidden
    expect(back.getAttribute('href')).toBe(`/claims/${CLAIM}/payments`);
    expect(root.querySelector('.py-transfer__not-assignee')).toBeNull();
  });

  it('shows a loading skeleton with its hidden text until E11 answers', async () => {
    const { harness, root } = await open(null);
    harness.detectChanges();
    expect(root.querySelector('.py-transfer__loading')!.getAttribute('aria-busy')).toBe('true');
    expect(text(root.querySelector('.py-transfer__loading .py-visually-hidden'))).toBe('Loading the waiting payments');
    controller.expectOne(apiPaths.claim(CLAIM)).flush(summary());
    await stable(harness);
  });

  it('Send opens D-11 through its helper with this page\'s injector; on success the card stays as its confirmed summary', async () => {
    const { harness, root, store } = await open();
    const { ref, closed } = fakeRef();
    const openSpy = vi.spyOn(SendPaymentDialogComponent, 'open').mockReturnValue(ref as never);
    root.querySelector<HTMLButtonElement>('app-transfer-card:nth-child(2) .py-transfer-card__send')!.click();
    openedWith(openSpy, store, 4);
    // The dialog applied the returned claim to the store before closing with it.
    store.applyCommandResult(summary([KESTREL, { ...NORTHSIDE, status: 'Confirmed', reference: 'SIM-000124',
      confirmedAt: '2026-12-15T10:44:00Z', allowedActions: [] }, CONFIRMED_3], 12));
    closed.next(store.summary()!);
    await stable(harness);
    expect(cards(root)).toEqual(['Payment #5 · Expense · Surveyor', 'Payment #4 · Indemnity']);
    const sent = root.querySelector('app-transfer-card:nth-child(2)')!;
    expect(text(sent.querySelector('.py-transfer-card__result--confirmed span')))
      .toBe('Confirmed · SIM-000124 · 15 Dec 2026, 10:44 UTC · payment advice recorded');
    expect(sent.querySelector('.py-transfer-card__send')).toBeNull();
    expect(document.activeElement).toBe(sent.querySelector('.py-transfer-card__title'));
  });

  it('Simulate bank rejection opens D-13 and Cancel payment… opens D-12, each through its helper', async () => {
    const { root, store } = await open(summary([{ ...NORTHSIDE, allowedActions: ['Send', 'SimulateBankRejection', 'Cancel'] }]));
    const reject = vi.spyOn(SimulateRejectionDialogComponent, 'open').mockReturnValue(fakeRef().ref as never);
    const cancel = vi.spyOn(CancelPaymentDialogComponent, 'open').mockReturnValue(fakeRef().ref as never);
    root.querySelector<HTMLButtonElement>('.py-transfer-card__reject')!.click();
    root.querySelector<HTMLButtonElement>('.py-transfer-card__cancel')!.click();
    openedWith(reject, store, 4);
    openedWith(cancel, store, 4);
  });

  it('Retry… on a failed card opens D-10 in retry mode through its helper with this page\'s injector (T9.16.2)', async () => {
    const { harness, root, store } = await open(summary([NORTHSIDE]));
    // The card is rejected during this visit (D-13), so it stays, now Failed and retryable.
    const rejected = fakeRef();
    vi.spyOn(SimulateRejectionDialogComponent, 'open').mockReturnValue(rejected.ref as never);
    root.querySelector<HTMLButtonElement>('.py-transfer-card__reject')!.click();
    store.applyCommandResult(summary([{ ...NORTHSIDE, status: 'Failed', allowedActions: ['Retry'] }], 12));
    rejected.closed.next(store.summary()!);
    await stable(harness);
    const { ref, closed } = fakeRef();
    const retry = vi.spyOn(RequestPaymentDialogComponent, 'open').mockReturnValue(ref as never);
    const takeOver = vi.spyOn(TakeOverDialogComponent, 'open').mockReturnValue(fakeRef().ref as never);
    root.querySelector<HTMLButtonElement>('.py-transfer-card__retry')!.click();
    const [dialog, data] = retry.mock.calls[0];
    expect(dialog).toBe(TestBed.inject(MatDialog));
    expect(data.retryOfPaymentNumber).toBe(4);
    expect(data.costType).toBeUndefined();
    expect(data.injector.get(ClaimStore)).toBe(store);
    closed.next({ next: 'TakeOver' });
    await stable(harness);
    expect(takeOver).toHaveBeenCalledTimes(1);
  });

  it('a dialog closed with the outcome unknown (it reads E11 itself): the card stays when that read shows it sent', async () => {
    const { harness, root, store } = await open();
    const { ref, closed } = fakeRef();
    vi.spyOn(SendPaymentDialogComponent, 'open').mockReturnValue(ref as never);
    root.querySelector<HTMLButtonElement>('app-transfer-card:nth-child(2) .py-transfer-card__send')!.click();
    closed.next(undefined);
    // The dialog base's own reload answered: payment #4 was in fact sent.
    store.applyCommandResult(summary([KESTREL, { ...NORTHSIDE, status: 'Confirmed', reference: 'SIM-000124',
      confirmedAt: '2026-12-15T10:44:00Z', allowedActions: [] }, CONFIRMED_3], 12));
    await stable(harness);
    expect(cards(root)).toEqual(['Payment #5 · Expense · Surveyor', 'Payment #4 · Indemnity']);
  });

  it('a next-step result goes to openNextStep with this page\'s injector (T9.14 review R1-2)', async () => {
    const { harness, root, store } = await open();
    const { ref, closed } = fakeRef();
    vi.spyOn(SendPaymentDialogComponent, 'open').mockReturnValue(ref as never);
    const takeOver = vi.spyOn(TakeOverDialogComponent, 'open').mockReturnValue(fakeRef().ref as never);
    root.querySelector<HTMLButtonElement>('.py-transfer-card__send')!.click();
    closed.next({ next: 'TakeOver' });
    await stable(harness);
    expect(takeOver).toHaveBeenCalledTimes(1);
    const [, data] = takeOver.mock.calls[0] as unknown as [MatDialog, { injector: Injector }];
    expect(data.injector.get(ClaimStore)).toBe(store);
  });

  it('a dialog dismissed with nothing sent changes nothing and reads nothing', async () => {
    const { harness, root } = await open();
    const { ref, closed } = fakeRef();
    vi.spyOn(SendPaymentDialogComponent, 'open').mockReturnValue(ref as never);
    root.querySelector<HTMLButtonElement>('.py-transfer-card__send')!.click();
    closed.next(undefined);
    await stable(harness);
    controller.expectNone(apiPaths.claim(CLAIM));
  });

  describe('focus after a dialog (ui-spec §5; the header\'s rule, code audit T9.14a item 10, T9.15b)', () => {
    it('dismissed with the trigger still there, focus stays on the step\'s button', async () => {
      const { harness, root } = await open();
      const { ref, closed } = fakeRef();
      vi.spyOn(SendPaymentDialogComponent, 'open').mockReturnValue(ref as never);
      const send = root.querySelector<HTMLButtonElement>('app-transfer-card:nth-child(2) .py-transfer-card__send')!;
      send.focus();
      send.click();
      (document.activeElement as HTMLElement).blur();
      closed.next(undefined);
      await stable(harness);
      expect(document.activeElement).toBe(send);
    });

    it('in a chain (D-11 refused NOT_ASSIGNEE → D-08) focus does not move while a dialog is open; after D-08 succeeds it lands on the step\'s button', async () => {
      const { harness, root, store } = await open();
      const first = fakeRef();
      const takeOver = fakeRef();
      vi.spyOn(SendPaymentDialogComponent, 'open').mockReturnValue(first.ref as never);
      const takeOverOpen = vi.spyOn(TakeOverDialogComponent, 'open').mockReturnValue(takeOver.ref as never);
      const send = root.querySelector<HTMLButtonElement>('app-transfer-card:nth-child(2) .py-transfer-card__send')!;
      send.focus();
      send.click();
      const inDialog = document.createElement('button');
      document.body.appendChild(inDialog);
      inDialog.focus();
      first.closed.next({ next: 'TakeOver' });
      await stable(harness);
      expect(takeOverOpen).toHaveBeenCalledTimes(1);
      expect(document.activeElement).toBe(inDialog);
      // D-08 succeeded: the claim is now this user's and payment #4 still waits.
      store.applyCommandResult(summary([KESTREL, NORTHSIDE, CONFIRMED_3], 12));
      takeOver.closed.next(store.summary()!);
      await stable(harness);
      expect(document.activeElement).toBe(send);
      inDialog.remove();
    });

    it('when the trigger and the card have gone, focus moves to the page h1', async () => {
      const { harness, root, store } = await open();
      const { ref, closed } = fakeRef();
      vi.spyOn(SendPaymentDialogComponent, 'open').mockReturnValue(ref as never);
      const send = root.querySelector<HTMLButtonElement>('app-transfer-card:nth-child(2) .py-transfer-card__send')!;
      send.focus();
      send.click();
      store.applyCommandResult({ ...summary([KESTREL, NORTHSIDE, CONFIRMED_3], 12), status: 'Closed', outcome: 'Settled', allowedActions: [] });
      closed.next(store.summary()!);
      await stable(harness);
      expect(document.activeElement).toBe(root.querySelector('h1.py-transfer__title'));
    });
  });

  it('shows "No payments are waiting to be sent." with the back link when none is waiting', async () => {
    const { root } = await open(summary([CONFIRMED_3]));
    expect(root.querySelectorAll('app-transfer-card')).toHaveLength(0);
    expect(text(root.querySelector('.py-transfer__empty p'))).toBe('No payments are waiting to be sent.');
    expect(root.querySelector('.py-transfer__empty-back')!.getAttribute('href')).toBe(`/claims/${CLAIM}/payments`);
  });

  it('not the assignee: the payments read-only with "Only {assignee} can send payments on this claim."', async () => {
    const claim = { ...summary(), assignee: { id: 'u-2', displayName: 'Adjuster B' }, allowedActions: [] };
    const { root } = await open(claim);
    expect(text(root.querySelector('.py-transfer__not-assignee'))).toBe('Only Adjuster B can send payments on this claim.');
    expect(root.querySelectorAll('app-transfer-card')).toHaveLength(1);
    expect(root.querySelectorAll('app-transfer-card button')).toHaveLength(0);
  });

  it('a closed claim shows "This claim is closed. Reopen it first." and no cards (FR-69)', async () => {
    const { root } = await open({ ...summary(), status: 'Closed', outcome: 'Settled', allowedActions: [] });
    expect(text(root.querySelector('.py-transfer__closed'))).toBe('This claim is closed. Reopen it first.');
    expect(root.querySelectorAll('app-transfer-card')).toHaveLength(0);
  });

  it('a failed E11 read shows the server detail with Check again, which reads E11 again', async () => {
    const { harness, root } = await open(null);
    controller.expectOne(apiPaths.claim(CLAIM)).flush(problem(504, 'REQUEST_TIMEOUT', 'The request took too long. Use Check again.'),
      { status: 504, statusText: 'Gateway Timeout' });
    await stable(harness);
    expect(text(root.querySelector('.py-refusal-alert__text'))).toBe('The request took too long. Use Check again.');
    root.querySelector<HTMLButtonElement>('.py-refusal-alert__action')!.click();
    TestBed.tick();
    controller.expectOne(apiPaths.claim(CLAIM)).flush(summary());
    await stable(harness);
    expect(root.querySelector('.py-refusal-alert')).toBeNull();
    expect(cards(root)).toEqual(['Payment #4 · Indemnity']);
  });
});

describe('TransferPageComponent: dialog lifetime (code audit T9.18 F1, design "Lifetime")', () => {
  let controller: HttpTestingController;
  let unhandled: unknown[];
  let previous: typeof config.onUnhandledError;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          { path: 'claims/:claimNumber/transfer', component: TransferPageComponent },
          { path: 'claims/:claimNumber/payments', component: Blank },
        ], withComponentInputBinding()),
        provideLocationMocks(),
        provideHttpClient(), provideHttpClientTesting(),
        { provide: ReferenceStore, useValue: REFERENCE },
      ],
    });
    TestBed.inject(SessionStore).signIn({
      accessToken: 't', expiresAt: '2999-01-01T00:00:00Z',
      user: { id: 'u-1', username: 'a', displayName: 'Adjuster A', role: 'Adjuster' },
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

  it('browser Back while D-11 is open destroys S-09; the dialog closing afterwards throws no error and moves no focus', async () => {
    const harness = await RouterTestingHarness.create();
    const router = TestBed.inject(Router);
    // Listen to the location (popstate), as the app does once bootstrapped, so Back navigates.
    router.initialNavigation();
    await router.navigateByUrl(`/claims/${CLAIM}/payments`);
    await router.navigateByUrl(`/claims/${CLAIM}/transfer`);
    TestBed.tick();
    controller.expectOne(apiPaths.claim(CLAIM)).flush(summary([KESTREL, NORTHSIDE, CONFIRMED_3]));
    await new Promise((resolve) => setTimeout(resolve));
    TestBed.tick();
    harness.detectChanges();
    const { ref, closed } = fakeRef();
    vi.spyOn(SendPaymentDialogComponent, 'open').mockReturnValue(ref as never);
    const takeOverOpen = vi.spyOn(TakeOverDialogComponent, 'open');
    const send = (harness.routeNativeElement as HTMLElement)
      .querySelector<HTMLButtonElement>('app-transfer-card:nth-child(2) .py-transfer-card__send')!;
    send.focus();
    send.click();
    const outside = document.createElement('button');
    document.body.appendChild(outside);
    outside.focus();
    TestBed.inject(Location).back();
    await vi.waitFor(() => {
      TestBed.tick();
      expect(router.url).toBe(`/claims/${CLAIM}/payments`);
      expect(harness.fixture.debugElement.query(By.directive(TransferPageComponent))).toBeNull();
    });
    // The dialog's close (closeOnNavigation, after its exit animation) comes after S-09 has gone.
    closed.next(summary([KESTREL, NORTHSIDE, CONFIRMED_3], 12));
    closed.complete();
    await new Promise((resolve) => setTimeout(resolve));
    TestBed.tick();
    harness.detectChanges();
    expect(unhandled).toEqual([]);
    expect(takeOverOpen).not.toHaveBeenCalled();
    expect(document.activeElement).toBe(outside);
    outside.remove();
  });
});
