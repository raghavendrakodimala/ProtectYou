import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ApplicationRef } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { apiPaths } from '../../core/api/api-paths';
import { ERRORS_SHOWN_IN_PLACE } from '../../core/command/command-submission';
import { ClaimSummary, Money, PaymentSummary, Session } from '../../core/models/api.models';
import { SessionStore } from '../../core/session/session.store';
import { ClaimStore } from './claim.store';
import { claimSummary } from '../../testing/claim-summary';

const GBP = (amount: string): Money => ({ amount, currency: 'GBP' });

const session = (role: 'Adjuster' | 'Manager'): Session => ({
  accessToken: 'token', expiresAt: '2999-01-01T00:00:00Z',
  user: { id: 'u-1', username: 'user', displayName: 'User', role },
});

const payment = (paymentNumber: number, status: PaymentSummary['status']): PaymentSummary => ({
  paymentNumber, costType: 'Indemnity', payeeType: 'Claimant', payeeId: 'p', payeeName: 'Jane Doe',
  payeeMaskedLabel: null, expenseLabel: null, gross: GBP('100.00'), excessApplied: GBP('0.00'), net: GBP('100.00'),
  status, awaitingApproval: false, requestedAt: '2026-12-10T10:00:00Z', confirmedAt: null, reference: null, retryOfPaymentNumber: null,
  retriedByPaymentNumber: null, allowedActions: [], retryUnavailableReason: null,
});

const problem = (status: number, code: string, detail: string) =>
  ({ code, status, detail, traceId: 'trace-1', extensions: {} });

describe('ClaimStore', () => {
  let controller: HttpTestingController;
  let store: ClaimStore;

  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting(), ClaimStore],
    });
    TestBed.inject(SessionStore).signIn(session('Adjuster'));
    controller = TestBed.inject(HttpTestingController);
    store = TestBed.inject(ClaimStore);
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(new Date('2026-12-15T10:42:31Z'));
  });

  afterEach(() => {
    controller.verify();
    vi.useRealTimers();
    sessionStorage.clear();
  });

  const stable = () => TestBed.inject(ApplicationRef).whenStable();

  /** Sets the claim number, answers E11 with `summary` and waits for the store to take it. */
  const load = async (summary: ClaimSummary = claimSummary()): Promise<void> => {
    store.claimNumber.set(summary.claimNumber);
    TestBed.tick();
    const req = controller.expectOne(apiPaths.claim(summary.claimNumber));
    expect(req.request.method).toBe('GET');
    expect(req.request.context.get(ERRORS_SHOWN_IN_PLACE)).toBe(true);
    req.flush(summary);
    await stable();
  };

  it('requests nothing before the claim number is set', () => {
    TestBed.tick();
    controller.expectNone(() => true);
    expect(store.summary()).toBeUndefined();
    expect(store.baseVersion()).toBeNull();
    expect(store.loadedAt()).toBeNull();
  });

  it('loads E11 (marked ERRORS_SHOWN_IN_PLACE) and derives every value from the server summary', async () => {
    const summary = claimSummary({
      payments: [payment(1, 'Requested'), payment(2, 'Confirmed'), payment(3, 'Requested')],
      excessNotYetDeducted: GBP('500.00'),
    });
    await load(summary);
    expect(store.summary()).toEqual(summary);
    expect(store.baseVersion()).toBe(7);
    expect(store.flags()).toEqual(['CoverageAlert', 'ReplyOwed']);
    expect(store.sectionCounts()).toEqual(summary.sectionCounts);
    expect(store.loadedAt()).toBe('2026-12-15T10:42:31.000Z');
    expect([...store.allowedActions()]).toEqual(summary.allowedActions);
    expect(store.canDo('SetReserve')).toBe(true);
    expect(store.canDo('Approve')).toBe(false);
    expect(store.financials()).toEqual(summary.financials);
    expect(store.waitingPayments().map((p) => p.paymentNumber)).toEqual([1, 3]);
    expect(store.isClosed()).toBe(false);
    expect(store.isViewOnly()).toBe(false);
    expect(store.excessNotYetDeducted()).toEqual(GBP('500.00'));
    expect(store.loadFailure()).toBeNull();
  });

  it('applyCommandResult sets summary, baseVersion, sectionCounts, flags and loadedAt from the response (CP-7, R3-4)', async () => {
    await load();
    vi.setSystemTime(new Date('2026-12-15T11:05:00Z'));
    const response = claimSummary({
      version: 8, status: 'Closed', outcome: 'Settled', flags: [],
      sectionCounts: { payments: 6, documents: 3, messages: 3, fileNotes: 2, letters: 2 },
    });
    store.applyCommandResult(response);
    await stable();
    controller.expectNone(() => true);
    expect(store.summary()).toEqual(response);
    expect(store.baseVersion()).toBe(8);
    expect(store.sectionCounts()).toEqual(response.sectionCounts);
    expect(store.flags()).toEqual([]);
    expect(store.isClosed()).toBe(true);
    expect(store.loadedAt()).toBe('2026-12-15T11:05:00.000Z');
  });

  describe('applyAppend: replaces flags, adds created counts, never touches baseVersion (LD-21)', () => {
    const cases: [string, Parameters<ClaimStore['applyAppend']>[1], Partial<ClaimSummary['sectionCounts']>][] = [
      ['E37 file note', { fileNotes: 1 }, { fileNotes: 3 }],
      ['E38 outbound message with two attachments', { messages: 1, documents: 2 }, { messages: 4, documents: 5 }],
      ['E39 inbound reply without attachments', { messages: 1, documents: 0 }, { messages: 4 }],
      ['E40 document', { documents: 1 }, { documents: 4 }],
    ];
    for (const [name, created, changed] of cases) {
      it(name, async () => {
        const summary = claimSummary();
        await load(summary);
        store.applyAppend(['ReplyOwed', 'FollowUpOverdue'], created);
        await stable();
        expect(store.sectionCounts()).toEqual({ ...summary.sectionCounts, ...changed });
        expect(store.flags()).toEqual(['ReplyOwed', 'FollowUpOverdue']);
        expect(store.baseVersion()).toBe(7);
        expect(store.summary()).toEqual(summary);
        expect(store.loadedAt()).toBe('2026-12-15T10:42:31.000Z');
      });
    }

    it('raises appendVersion by one per append; versioned commands and full loads leave it (code audit T9.12 item 1)', async () => {
      await load();
      expect(store.appendVersion()).toBe(0);
      store.applyAppend([], { fileNotes: 1 });
      store.applyAppend([], { documents: 1 });
      expect(store.appendVersion()).toBe(2);
      store.applyCommandResult(claimSummary({ version: 8 }));
      await stable();
      expect(store.appendVersion()).toBe(2);
      expect(store.baseVersion()).toBe(8);
    });

    it('a later full load resets flags and counts to the server values', async () => {
      await load();
      store.applyAppend([], { fileNotes: 1 });
      store.reload();
      TestBed.tick();
      const fresh = claimSummary({ version: 9, sectionCounts: { payments: 5, documents: 3, messages: 3, fileNotes: 3, letters: 1 } });
      controller.expectOne(apiPaths.claim('UK-MOT-000123')).flush(fresh);
      await stable();
      expect(store.sectionCounts()?.fileNotes).toBe(3);
      expect(store.flags()).toEqual(fresh.flags);
      expect(store.baseVersion()).toBe(9);
    });
  });

  describe('applyAllowedActions: an INVALID_TRANSITION refusal\'s list until the next summary (code audit T9.14 F3)', () => {
    it('replaces the allowed actions without touching the version, summary or flags; an append keeps it', async () => {
      const summary = claimSummary();
      await load(summary);
      store.applyAllowedActions(['AddFileNote', 'Approve']);
      await stable();
      expect([...store.allowedActions()]).toEqual(['AddFileNote', 'Approve']);
      expect(store.canDo('Approve')).toBe(true);
      expect(store.canDo('SetReserve')).toBe(false);
      expect(store.baseVersion()).toBe(7);
      expect(store.summary()).toEqual(summary);
      store.applyAppend(['ReplyOwed'], { fileNotes: 1 });
      await stable();
      expect([...store.allowedActions()]).toEqual(['AddFileNote', 'Approve']);
      controller.expectNone(() => true);
    });

    it('a full load replaces the refused list with the server summary', async () => {
      await load();
      store.applyAllowedActions([]);
      await stable();
      expect(store.allowedActions().size).toBe(0);
      store.reload();
      TestBed.tick();
      const fresh = claimSummary({ version: 8 });
      controller.expectOne(apiPaths.claim('UK-MOT-000123')).flush(fresh);
      await stable();
      expect([...store.allowedActions()]).toEqual(fresh.allowedActions);
    });

    it('a command result replaces the refused list with the response summary', async () => {
      await load();
      store.applyAllowedActions([]);
      await stable();
      const response = claimSummary({ version: 8, allowedActions: ['Approve'] });
      store.applyCommandResult(response);
      await stable();
      expect([...store.allowedActions()]).toEqual(['Approve']);
    });
  });

  it('the Claims Manager is view-only (AC-04.1)', () => {
    TestBed.inject(SessionStore).signIn(session('Manager'));
    expect(store.isViewOnly()).toBe(true);
  });

  it('marks sections opened once', () => {
    store.openSection('summary');
    store.openSection('summary');
    store.openSection('payments');
    expect([...store.openedSections()]).toEqual(['summary', 'payments']);
  });

  describe('a failed read (QH54-05)', () => {
    const fail = async (respond: (req: ReturnType<HttpTestingController['expectOne']>) => void) => {
      store.claimNumber.set('UK-MOT-000123');
      TestBed.tick();
      respond(controller.expectOne(apiPaths.claim('UK-MOT-000123')));
      await stable();
    };

    it('404 CLAIM_NOT_FOUND is not found, without Check again', async () => {
      await fail((req) => req.flush(problem(404, 'CLAIM_NOT_FOUND', 'Claim not found.'), { status: 404, statusText: 'Not Found' }));
      expect(store.notFound()).toBe(true);
      expect(store.loadFailure()?.canCheckAgain).toBe(false);
      expect(store.summary()).toBeUndefined();
    });

    for (const [status, code] of [[429, 'RATE_LIMITED'], [504, 'REQUEST_TIMEOUT']] as const) {
      it(`${status} ${code} offers Check again, and reload reads E11 again`, async () => {
        await fail((req) => req.flush(problem(status, code, 'Try again.'), { status, statusText: code }));
        expect(store.notFound()).toBe(false);
        expect(store.loadFailure()).toEqual({ refusal: problem(status, code, 'Try again.'), canCheckAgain: true });
        store.reload();
        TestBed.tick();
        controller.expectOne(apiPaths.claim('UK-MOT-000123')).flush(claimSummary());
        await stable();
        expect(store.loadFailure()).toBeNull();
        expect(store.summary()?.claimNumber).toBe('UK-MOT-000123');
      });
    }

    it('a network failure has no typed refusal and offers Check again', async () => {
      await fail((req) => req.error(new ProgressEvent('error')));
      expect(store.loadFailure()).toEqual({ refusal: null, canCheckAgain: true });
      expect(store.notFound()).toBe(false);
    });
  });
});
