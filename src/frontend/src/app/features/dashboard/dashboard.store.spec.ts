import { ApplicationRef, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ERRORS_SHOWN_IN_PLACE } from '../../core/command/command-submission';
import { ReferenceStore } from '../../core/reference/reference.store';
import { DASHBOARD } from '../../testing/dashboard-fixtures';
import { DEFAULT_DASHBOARD_FILTERS, DashboardStore } from './dashboard.store';

describe('DashboardStore (E41)', () => {
  let http: HttpTestingController;
  let store: DashboardStore;
  const businessToday = signal<string | undefined>('2026-12-15');

  beforeEach(() => {
    businessToday.set('2026-12-15');
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(), provideHttpClientTesting(), DashboardStore,
        { provide: ReferenceStore, useValue: { businessToday } },
      ],
    });
    http = TestBed.inject(HttpTestingController);
    store = TestBed.inject(DashboardStore);
  });

  afterEach(() => http.verify());

  const request = () => {
    TestBed.tick();
    return http.expectOne((r) => r.url === '/api/dashboard');
  };

  async function settle(): Promise<void> {
    TestBed.tick();
    await TestBed.inject(ApplicationRef).whenStable();
  }

  it('reads nothing until the business date is known', () => {
    businessToday.set(undefined);
    TestBed.tick();
    http.expectNone(() => true);
  });

  it('defaults to all and the current month, marked as shown in place (AC-65.1)', () => {
    const req = request();
    expect(req.request.params.get('periodFrom')).toBe('2026-12-01');
    expect(req.request.params.get('periodTo')).toBe('2026-12-31');
    expect(req.request.params.has('market')).toBe(false);
    expect(req.request.params.has('line')).toBe(false);
    expect(req.request.params.has('adjusterId')).toBe(false);
    expect(req.request.context.get(ERRORS_SHOWN_IN_PLACE)).toBe(true);
    expect(store.isFiltered()).toBe(false);
    req.flush(DASHBOARD);
  });

  it('sends the market, line, adjuster and period filters and reads again on a change', async () => {
    request().flush(DASHBOARD);
    await settle();
    store.patch({ market: 'UK', line: 'Motor', adjusterId: 'adj-a', period: 'lastMonth' });
    const req = request();
    expect(req.request.params.get('market')).toBe('UK');
    expect(req.request.params.get('line')).toBe('Motor');
    expect(req.request.params.get('adjusterId')).toBe('adj-a');
    expect(req.request.params.get('periodFrom')).toBe('2026-11-01');
    expect(req.request.params.get('periodTo')).toBe('2026-11-30');
    expect(store.isFiltered()).toBe(true);
    req.flush(DASHBOARD);
    await settle();
    store.reset();
    expect(store.filters()).toEqual(DEFAULT_DASHBOARD_FILTERS);
    request().flush(DASHBOARD);
  });

  it('keeps the last good answer and its as-of through a failed reload (S-10 Error)', async () => {
    request().flush(DASHBOARD);
    await settle();
    expect(store.asOf()).toBe(DASHBOARD.asOf);
    expect(store.isStale()).toBe(false);
    store.refresh();
    request().flush({ code: 'INTERNAL_ERROR', status: 500, title: 'x', detail: 'x', traceId: 't' },
      { status: 500, statusText: 'Server Error' });
    await settle();
    expect(store.failure()?.canCheckAgain).toBe(true);
    expect(store.dashboard()).toEqual(DASHBOARD);
    expect(store.isStale()).toBe(true);
  });
});
