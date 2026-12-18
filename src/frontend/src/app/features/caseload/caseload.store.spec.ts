import { ApplicationRef } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { ERRORS_SHOWN_IN_PLACE } from '../../core/command/command-submission';
import { CaseloadRow, ClosedClaimRow, Page } from '../../core/models/api.models';
import { Refusal } from '../../core/models/problem';
import { TabCountsStore } from '../../core/shell/tab-counts.store';
import { CASELOAD_PAGE_SIZE, CaseloadStore } from './caseload.store';

/** E06 fixture (ui-spec §4.0 sample data), typed by `api.models.ts`. */
const MINE: Page<CaseloadRow> = {
  items: [
    { claimNumber: 'UK-MOT-000131', claimantName: 'Priya Fernsby', status: 'AwaitingInformation', market: 'UK',
      line: 'Motor', flags: ['FollowUpOverdue'], ageDays: 41, followUpDate: '2026-11-15',
      outstanding: { amount: '2400.00', currency: 'GBP' } },
  ],
  page: 1,
  pageSize: 25,
  totalCount: 6,
  asOf: '2026-12-15T10:42:00Z',
  totals: [{ currency: 'GBP', outstanding: { amount: '5400.00', currency: 'GBP' }, indemnityOutstanding: null,
    expenseOutstanding: null }],
};

/** E10 fixture, typed by `api.models.ts`. */
const CLOSED: Page<ClosedClaimRow> = {
  items: [
    { claimNumber: 'UK-MOT-000101', claimantName: 'Ben Ashcombe', market: 'UK', line: 'Motor', outcome: 'Settled',
      declineReason: null, closedAt: '2026-12-14T16:05:00Z', indemnityPaid: { amount: '1800.00', currency: 'GBP' },
      expensePaid: { amount: '250.00', currency: 'GBP' }, flags: [] },
  ],
  page: 1,
  pageSize: 25,
  totalCount: 4,
  asOf: '2026-12-15T10:42:00Z',
  totals: null,
};

const refusal = (status: number, code: string): Refusal => ({
  code, status, detail: `${code} detail`, traceId: 'trace-1', extensions: {},
});

describe('CaseloadStore', () => {
  let http: HttpTestingController;
  let store: CaseloadStore;
  let counts: TabCountsStore;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), CaseloadStore],
    });
    http = TestBed.inject(HttpTestingController);
    store = TestBed.inject(CaseloadStore);
    counts = TestBed.inject(TabCountsStore);
  });

  afterEach(() => http.verify());

  async function settle(): Promise<void> {
    TestBed.tick();
    await TestBed.inject(ApplicationRef).whenStable();
  }

  /** Runs the resource effects; waiting for stability here would wait for the pending request itself. */
  async function expectRequest(path: string): Promise<TestRequest> {
    TestBed.tick();
    return http.expectOne((r) => r.url === path);
  }

  async function answer(req: TestRequest, body: object): Promise<void> {
    req.flush(body);
    await settle();
  }

  it('requests nothing until the view is set', async () => {
    TestBed.tick();
    http.expectNone(() => true);
  });

  it('E06: sends page, pageSize=25 and the status and market filters, marked as shown in place', async () => {
    store.view.set('mine');
    store.filters.set({ status: 'Approved', market: 'UK', assigneeId: 'ignored' });
    store.page.set(2);
    const req = await expectRequest('/api/caseload/mine');
    expect(req.request.method).toBe('GET');
    expect(req.request.params.get('page')).toBe('2');
    expect(req.request.params.get('pageSize')).toBe(String(CASELOAD_PAGE_SIZE));
    expect(CASELOAD_PAGE_SIZE).toBe(25);
    expect(req.request.params.get('status')).toBe('Approved');
    expect(req.request.params.get('market')).toBe('UK');
    expect(req.request.params.has('assigneeId')).toBe(false);
    expect(req.request.context.get(ERRORS_SHOWN_IN_PLACE)).toBe(true);
    await answer(req, MINE);
    expect(store.items()).toEqual(MINE.items);
    expect(store.totalCount()).toBe(6);
    expect(store.totals()).toEqual(MINE.totals);
    expect(store.asOf()).toBe('2026-12-15T10:42:00Z');
    expect(store.isFiltered()).toBe(true);
  });

  it('E07: sends only the market filter', async () => {
    store.view.set('unassigned');
    store.filters.set({ status: 'Approved', market: 'AU', assigneeId: null });
    const req = await expectRequest('/api/caseload/unassigned');
    expect(req.request.params.has('status')).toBe(false);
    expect(req.request.params.get('market')).toBe('AU');
    expect(req.request.params.get('pageSize')).toBe('25');
    await answer(req, { ...MINE, totals: null });
  });

  it('E10: sends only the market filter and has no totals', async () => {
    store.view.set('closed');
    store.filters.set({ status: 'Lodged', market: null, assigneeId: null });
    const req = await expectRequest('/api/caseload/closed');
    expect(req.request.params.keys().sort()).toEqual(['page', 'pageSize']);
    expect(store.isFiltered()).toBe(false);
    await answer(req, CLOSED);
    expect(store.items()).toEqual(CLOSED.items);
    expect(store.totals()).toBeNull();
  });

  it('refresh() reads the same list again', async () => {
    store.view.set('mine');
    await answer(await expectRequest('/api/caseload/mine'), MINE);
    store.refresh();
    const again = await expectRequest('/api/caseload/mine');
    expect(again.request.params.get('page')).toBe('1');
    await answer(again, { ...MINE, asOf: '2026-12-15T11:00:00Z' });
    expect(store.asOf()).toBe('2026-12-15T11:00:00Z');
  });

  describe('a failed read', () => {
    it.each([
      [429, 'RATE_LIMITED'],
      [504, 'REQUEST_TIMEOUT'],
      [500, 'INTERNAL_ERROR'],
    ])('%i %s offers Check again', async (status, code) => {
      store.view.set('mine');
      const req = await expectRequest('/api/caseload/mine');
      req.flush(refusal(status, code), { status, statusText: code });
      await settle();
      expect(store.failure()).toEqual({ refusal: refusal(status, code), canCheckAgain: true });
    });

    it('a network failure offers Check again without a refusal', async () => {
      store.view.set('mine');
      const req = await expectRequest('/api/caseload/mine');
      req.error(new ProgressEvent('error'));
      await settle();
      expect(store.failure()).toEqual({ refusal: null, canCheckAgain: true });
    });

    it('another refusal does not offer Check again', async () => {
      store.view.set('mine');
      const req = await expectRequest('/api/caseload/mine');
      req.flush(refusal(403, 'ROLE_NOT_PERMITTED'), { status: 403, statusText: 'Forbidden' });
      await settle();
      expect(store.failure()?.canCheckAgain).toBe(false);
    });

    it('keeps the last good data and its "as of", marked stale, and the SPA does not retry', async () => {
      store.view.set('mine');
      await answer(await expectRequest('/api/caseload/mine'), MINE);
      store.refresh();
      const again = await expectRequest('/api/caseload/mine');
      again.flush(refusal(504, 'REQUEST_TIMEOUT'), { status: 504, statusText: 'Gateway Timeout' });
      await settle();
      expect(store.items()).toEqual(MINE.items);
      expect(store.asOf()).toBe(MINE.asOf);
      expect(store.isStale()).toBe(true);
      http.expectNone('/api/caseload/mine');
      store.refresh();
      await answer(await expectRequest('/api/caseload/mine'), MINE);
      expect(store.failure()).toBeNull();
      expect(store.isStale()).toBe(false);
    });
  });

  describe('tab counts (R5-2)', () => {
    it('an unfiltered load publishes totalCount for its view, on any page', async () => {
      store.view.set('closed');
      store.page.set(3);
      await answer(await expectRequest('/api/caseload/closed'), CLOSED);
      expect(counts.counts()).toEqual({ closed: 4 });
    });

    it('a filtered load leaves the previous count unchanged', async () => {
      store.view.set('mine');
      await answer(await expectRequest('/api/caseload/mine'), MINE);
      expect(counts.counts()).toEqual({ mine: 6 });
      store.filters.set({ status: null, market: 'UK', assigneeId: null });
      await answer(await expectRequest('/api/caseload/mine'), { ...MINE, totalCount: 2 });
      expect(store.totalCount()).toBe(2);
      expect(counts.counts()).toEqual({ mine: 6 });
    });

    it('a failed load publishes nothing', async () => {
      store.view.set('unassigned');
      const req = await expectRequest('/api/caseload/unassigned');
      req.flush(refusal(429, 'RATE_LIMITED'), { status: 429, statusText: 'Too Many Requests' });
      await settle();
      expect(counts.counts()).toEqual({});
    });
  });
});
