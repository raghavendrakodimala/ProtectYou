import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { apiPaths } from '../../core/api/api-paths';
import { ApprovalRow, Money, Page } from '../../core/models/api.models';
import { TabCountsStore } from '../../core/shell/tab-counts.store';
import { ApprovalQueueStore } from './approval-queue.store';

const GBP = (amount: string): Money => ({ amount, currency: 'GBP' });
const row = (paymentNumber: number): ApprovalRow => ({
  claimNumber: 'UK-MOT-000188', paymentNumber, market: 'UK', costType: 'Indemnity', payeeName: 'Northside Motors',
  net: GBP('6000.00'), trigger: 'PaymentAmount', threshold: GBP('5000.00'),
  requestedBy: { id: 'u-1', displayName: 'Adjuster A' }, requestedAt: '2026-12-15T09:30:00Z', claimVersion: 7,
});
const page = (items: ApprovalRow[]): Page<ApprovalRow> => ({
  items, page: 1, pageSize: 25, totalCount: items.length, asOf: '2026-12-15T10:00:00Z', totals: null,
});

describe('ApprovalQueueStore (E42)', () => {
  let controller: HttpTestingController;
  let store: ApprovalQueueStore;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting(), ApprovalQueueStore] });
    controller = TestBed.inject(HttpTestingController);
    store = TestBed.inject(ApprovalQueueStore);
  });

  afterEach(() => controller.verify());

  const e42 = () => controller.expectOne((r) => r.url === apiPaths.approvals);

  it('reads E42 with the page and page size, keeps the rows and publishes the tab count', async () => {
    TestBed.tick();
    const request = e42();
    expect(request.request.params.get('page')).toBe('1');
    expect(request.request.params.get('pageSize')).toBe('25');
    request.flush(page([row(1), row(2)]));
    await Promise.resolve();
    TestBed.tick();
    expect(store.items().map((r) => r.paymentNumber)).toEqual([1, 2]);
    expect(store.totalCount()).toBe(2);
    expect(store.hasLoaded()).toBe(true);
    expect(TestBed.inject(TabCountsStore).counts()['approvals']).toBe(2);
  });

  it('refresh() reads again and a decided payment leaves the list', async () => {
    TestBed.tick();
    e42().flush(page([row(1), row(2)]));
    await Promise.resolve();
    TestBed.tick();
    store.refresh();
    TestBed.tick();
    e42().flush(page([row(2)]));
    await Promise.resolve();
    TestBed.tick();
    expect(store.items().map((r) => r.paymentNumber)).toEqual([2]);
    expect(TestBed.inject(TabCountsStore).counts()['approvals']).toBe(1);
  });

  it('keeps the old rows when a reload fails and classifies the failure', async () => {
    TestBed.tick();
    e42().flush(page([row(1)]));
    await Promise.resolve();
    TestBed.tick();
    store.refresh();
    TestBed.tick();
    e42().flush(null, { status: 503, statusText: 'Service Unavailable' });
    await Promise.resolve();
    TestBed.tick();
    expect(store.items()).toHaveLength(1);
    expect(store.failure()).not.toBeNull();
    expect(store.isStale()).toBe(true);
  });
});
