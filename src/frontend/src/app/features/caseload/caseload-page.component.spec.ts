import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { By } from '@angular/platform-browser';
import { Router, provideRouter, withComponentInputBinding } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import en from '../../core/i18n/messages/en.json';
import { CaseloadRow, ClosedClaimRow, Market, Page } from '../../core/models/api.models';
import { Refusal } from '../../core/models/problem';
import { ReferenceStore } from '../../core/reference/reference.store';
import { TabCountsStore } from '../../core/shell/tab-counts.store';
import { ListFiltersComponent } from '../../shared/list-filters/list-filters.component';
import { CaseloadPageComponent } from './caseload-page.component';

@Component({ selector: 'app-blank', template: '' })
class Blank {}

/** Only what the page and its money cells read from E03. */
const reference = {
  markets: signal<readonly Market[]>([
    { code: 'UK', currency: 'GBP', complaintsBody: 'FOS' },
    { code: 'AU', currency: 'AUD', complaintsBody: 'AFCA' },
  ]),
  minorUnits: (currency: string) => ({ GBP: 2, AUD: 2, EUR: 2 } as Record<string, number>)[currency],
  declineReasonLabel: (code: string) => (code === 'LATE_NOTIFICATION' ? 'Late notification' : code),
};

const row = (claimNumber: string, extra: Partial<CaseloadRow> = {}): CaseloadRow => ({
  claimNumber, claimantName: 'Jane Doe', status: 'Approved', market: 'UK', line: 'Motor', flags: ['CoverageAlert'],
  ageDays: 10, followUpDate: '2026-12-20', outstanding: { amount: '3000.00', currency: 'GBP' }, ...extra,
});

/** E06 fixture typed by `api.models.ts`. */
const MINE: Page<CaseloadRow> = {
  items: [row('UK-MOT-000123'), row('UK-PRP-000144', { status: 'Closed', flags: ['ReplyOwed'], followUpDate: null })],
  page: 1, pageSize: 25, totalCount: 2, asOf: '2026-12-15T10:42:00Z',
  totals: [
    { currency: 'AUD', outstanding: { amount: '1250.00', currency: 'AUD' }, indemnityOutstanding: null, expenseOutstanding: null },
    { currency: 'GBP', outstanding: { amount: '5400.00', currency: 'GBP' }, indemnityOutstanding: null, expenseOutstanding: null },
  ],
};

/** E07 fixture typed by `api.models.ts`. */
const UNASSIGNED: Page<CaseloadRow> = {
  items: [row('AU-PRP-000140', { status: 'Lodged', market: 'AU', flags: ['PickUpOverdue'], followUpDate: null })],
  page: 1, pageSize: 25, totalCount: 3, asOf: '2026-12-15T10:42:00Z', totals: null,
};

/** E10 fixture typed by `api.models.ts`. */
const CLOSED: Page<ClosedClaimRow> = {
  items: [{ claimNumber: 'IE-MOT-000170', claimantName: 'Aoife Brennick', market: 'IE', line: 'Motor', outcome: 'Declined',
    declineReason: 'LATE_NOTIFICATION', closedAt: '2026-12-10T09:00:00Z', indemnityPaid: { amount: '0.00', currency: 'EUR' },
    expensePaid: { amount: '300.00', currency: 'EUR' }, flags: [] }],
  page: 1, pageSize: 25, totalCount: 4, asOf: '2026-12-15T10:42:00Z', totals: null,
};

const EMPTY: Page<CaseloadRow> = { items: [], page: 1, pageSize: 25, totalCount: 0, asOf: '2026-12-15T10:42:00Z', totals: null };

const refusal = (status: number, code: string, detail: string): Refusal => ({
  code, status, detail, traceId: 'trace-7', extensions: {},
});

describe('CaseloadPageComponent (S-03, S-04, S-06)', () => {
  let http: HttpTestingController;
  let harness: RouterTestingHarness;
  let router: Router;

  beforeEach(async () => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter(
          [
            { path: 'caseload/mine', component: CaseloadPageComponent, data: { view: 'mine' } },
            { path: 'caseload/unassigned', component: CaseloadPageComponent, data: { view: 'unassigned' } },
            { path: 'caseload/closed', component: CaseloadPageComponent, data: { view: 'closed' } },
            { path: 'claims/:claimNumber', component: Blank },
          ],
          withComponentInputBinding(),
        ),
        { provide: ReferenceStore, useValue: reference },
      ],
    });
    http = TestBed.inject(HttpTestingController);
    router = TestBed.inject(Router);
    harness = await RouterTestingHarness.create();
  });

  afterEach(() => http.verify());

  const root = (): HTMLElement => harness.routeNativeElement as HTMLElement;
  const text = (): string => root().textContent ?? '';
  const headers = (): string[] => [...root().querySelectorAll('th')].map((th) => th.textContent?.trim() ?? '');

  /** Lets a navigation finish; waiting for stability would also wait for the list request it starts. */
  async function settleNavigation(): Promise<void> {
    await new Promise((resolve) => setTimeout(resolve));
    TestBed.tick();
  }

  async function open(url: string): Promise<void> {
    await harness.navigateByUrl(url);
  }

  function expectList(path: string): TestRequest {
    TestBed.tick();
    return http.expectOne((r) => r.url === path);
  }

  async function answer(req: TestRequest, body: object): Promise<void> {
    req.flush(body);
    await harness.fixture.whenStable();
    harness.detectChanges();
  }

  async function fail(req: TestRequest, failure: Refusal | 'network'): Promise<void> {
    if (failure === 'network') req.error(new ProgressEvent('error'));
    else req.flush(failure, { status: failure.status, statusText: failure.code });
    await harness.fixture.whenStable();
    harness.detectChanges();
  }

  function button(label: string): HTMLButtonElement {
    const found = [...root().querySelectorAll('button')].find((b) => b.textContent?.trim() === label);
    if (!found) throw new Error(`no button ${label}`);
    return found;
  }

  describe('S-03 My open claims', () => {
    it('shows the heading, "as of", order line, FR-14 columns and the per-currency footer, all from en.json', async () => {
      await open('/caseload/mine');
      const req = expectList('/api/caseload/mine');
      expect(req.request.params.get('page')).toBe('1');
      expect(req.request.params.get('pageSize')).toBe('25');
      expect(req.request.params.has('status')).toBe(false);
      await answer(req, MINE);

      expect(root().querySelector('h1')?.textContent?.trim()).toBe(en.shell.tabs.mine);
      expect(text()).toContain('As of 15 Dec 2026, 10:42 UTC');
      expect(text()).toContain(en.caseload.mine.sorted);
      expect(headers()).toEqual([
        'Claim number', 'Claimant', 'Status', 'Market', 'Line', 'Flags', 'Age (days)', 'Follow-up', 'Outstanding',
      ]);
      expect(root().querySelector('caption')?.textContent).toBe(
        'My open claims, 2 claims, sorted flagged first then by follow-up date');
      // H55 G3: a closed claim with a reply owed shows plain "Closed", without the outcome.
      const closedRow = [...root().querySelectorAll('tr')].find((tr) => tr.textContent?.includes('UK-PRP-000144'));
      expect(closedRow?.querySelector('app-status-chip')?.textContent?.trim()).toContain('Closed');
      expect(closedRow?.querySelector('app-status-chip')?.textContent).not.toContain('·');
      const footer = root().querySelector('app-currency-totals')?.textContent ?? '';
      expect(footer).toContain(en.common.currencyTotals.label);
      expect(footer).toContain('AUD');
      expect(footer).toContain('GBP');
    });

    it('Refresh reads the list again', async () => {
      await open('/caseload/mine');
      await answer(expectList('/api/caseload/mine'), MINE);
      (root().querySelector('app-as-of button') as HTMLButtonElement).click();
      await answer(expectList('/api/caseload/mine'), { ...MINE, asOf: '2026-12-15T11:05:00Z' });
      expect(text()).toContain('As of 15 Dec 2026, 11:05 UTC');
    });

    it('reads the filters and page from the URL query and sends them (server paging and filters)', async () => {
      await open('/caseload/mine?status=InAssessment&market=UK&page=2');
      const req = expectList('/api/caseload/mine');
      expect(req.request.params.get('status')).toBe('InAssessment');
      expect(req.request.params.get('market')).toBe('UK');
      expect(req.request.params.get('page')).toBe('2');
      await answer(req, { ...MINE, page: 2, totalCount: 30 });
      const filters = harness.fixture.debugElement.query(By.directive(ListFiltersComponent)).componentInstance as ListFiltersComponent;
      expect(filters.value()).toEqual({ status: 'InAssessment', market: 'UK', assigneeId: null });
    });

    it('a filter change rewrites the query without a new history entry and goes back to page 1', async () => {
      await open('/caseload/mine?page=2');
      await answer(expectList('/api/caseload/mine'), { ...MINE, page: 2, totalCount: 30 });
      const navigate = vi.spyOn(router, 'navigate');
      const filters = harness.fixture.debugElement.query(By.directive(ListFiltersComponent)).componentInstance as ListFiltersComponent;
      filters.filtersChange.emit({ status: 'Approved', market: null, assigneeId: null });
      await settleNavigation();
      expect(navigate).toHaveBeenCalledWith([], expect.objectContaining({ replaceUrl: true }));
      expect(router.url).toBe('/caseload/mine?status=Approved');
      const req = expectList('/api/caseload/mine');
      expect(req.request.params.get('status')).toBe('Approved');
      expect(req.request.params.get('page')).toBe('1');
      await answer(req, MINE);
    });

    it('a page change writes page to the query with replaceUrl', async () => {
      await open('/caseload/mine?market=UK');
      await answer(expectList('/api/caseload/mine'), { ...MINE, totalCount: 60 });
      const navigate = vi.spyOn(router, 'navigate');
      (root().querySelector('button.mat-mdc-paginator-navigation-next') as HTMLButtonElement).click();
      await settleNavigation();
      expect(navigate).toHaveBeenCalledWith([], expect.objectContaining({ replaceUrl: true }));
      expect(router.url).toBe('/caseload/mine?market=UK&page=2');
      const req = expectList('/api/caseload/mine');
      expect(req.request.params.get('page')).toBe('2');
      await answer(req, { ...MINE, page: 2, totalCount: 60 });
    });

    it('opening a claim carries router state returnTo = router.url, filters included', async () => {
      await open('/caseload/mine?market=UK');
      await answer(expectList('/api/caseload/mine'), MINE);
      const navigate = vi.spyOn(router, 'navigate');
      (root().querySelector('tr.py-claim-table__row td:nth-child(2)') as HTMLElement).click();
      await settleNavigation();
      expect(navigate).toHaveBeenCalledWith(['/claims', 'UK-MOT-000123'], { state: { returnTo: '/caseload/mine?market=UK' } });
      expect(router.url).toBe('/claims/UK-MOT-000123');
    });

    it('after a filter change the claim link state carries the new query string (B2)', async () => {
      await open('/caseload/mine');
      await answer(expectList('/api/caseload/mine'), MINE);
      const filters = harness.fixture.debugElement.query(By.directive(ListFiltersComponent)).componentInstance as ListFiltersComponent;
      filters.filtersChange.emit({ status: 'Approved', market: 'UK', assigneeId: null });
      await settleNavigation();
      await answer(expectList('/api/caseload/mine'), MINE);
      const navigateByUrl = vi.spyOn(router, 'navigateByUrl');
      (root().querySelector('tbody a') as HTMLAnchorElement).click();
      await settleNavigation();
      expect(navigateByUrl).toHaveBeenCalledWith(
        expect.anything(), expect.objectContaining({ state: { returnTo: '/caseload/mine?status=Approved&market=UK' } }));
      expect(router.url).toBe('/claims/UK-MOT-000123');
    });

    it('shows the empty text with a link to S-04, and the filtered empty text with Clear filters', async () => {
      await open('/caseload/mine');
      await answer(expectList('/api/caseload/mine'), EMPTY);
      expect(text()).toContain('You have no open claims. Pick up a new claim from Unassigned (Lodged).');
      expect(root().querySelector('a[href="/caseload/unassigned"]')?.textContent).toBe(en.caseload.mine.empty.link);

      await open('/caseload/mine?market=AU');
      await answer(expectList('/api/caseload/mine'), EMPTY);
      expect(text()).toContain(en.caseload.filteredEmpty);
      const clears = [...root().querySelectorAll('button')].filter((b) => b.textContent?.trim() === en.common.listFilters.clear);
      clears[clears.length - 1].click();
      await settleNavigation();
      expect(router.url).toBe('/caseload/mine');
      await answer(expectList('/api/caseload/mine'), EMPTY);
    });

    describe('a failed read (QH54-05, A-T9.11b)', () => {
      it.each([
        ['429', refusal(429, 'RATE_LIMITED', 'Too many requests. Wait a moment, then check again.')],
        ['504', refusal(504, 'REQUEST_TIMEOUT', 'The server took too long to answer. Use Check again.')],
      ])('a %s shows its detail and Check again, which reloads the list', async (_status, problem) => {
        await open('/caseload/mine');
        await fail(expectList('/api/caseload/mine'), problem);
        const alert = root().querySelector('[role="alert"]');
        expect(alert?.textContent).toContain(problem.detail);
        button(en.common.checkAgain).click();
        await answer(expectList('/api/caseload/mine'), MINE);
        expect(root().querySelector('[role="alert"]')).toBeNull();
      });

      it('a network failure shows caseload.loadFailed and Check again, which reloads the list', async () => {
        await open('/caseload/mine');
        await fail(expectList('/api/caseload/mine'), 'network');
        expect(root().querySelector('[role="alert"]')?.textContent).toContain(en.caseload.loadFailed);
        button(en.common.checkAgain).click();
        await answer(expectList('/api/caseload/mine'), MINE);
        expect(root().querySelector('[role="alert"]')).toBeNull();
      });

      it('keeps the last good rows greyed with their old "as of", and never retries by itself', async () => {
        await open('/caseload/mine');
        await answer(expectList('/api/caseload/mine'), MINE);
        (root().querySelector('app-as-of button') as HTMLButtonElement).click();
        await fail(expectList('/api/caseload/mine'), 'network');
        expect(text()).toContain('UK-MOT-000123');
        expect(text()).toContain('As of 15 Dec 2026, 10:42 UTC');
        expect(root().querySelector('app-claim-table')?.classList).toContain('py-caseload__table--stale');
        http.expectNone('/api/caseload/mine');
      });

      it('a refusal that cannot be checked again has no action', async () => {
        await open('/caseload/mine');
        await fail(expectList('/api/caseload/mine'), refusal(403, 'ROLE_NOT_PERMITTED', 'Claims Managers have view-only access.'));
        expect(root().querySelector('[role="alert"]')?.textContent).toContain('Claims Managers have view-only access.');
        expect([...root().querySelectorAll('button')].some((b) => b.textContent?.trim() === en.common.checkAgain)).toBe(false);
      });
    });

    it('publishes the tab count after an unfiltered load only', async () => {
      const counts = TestBed.inject(TabCountsStore);
      await open('/caseload/mine?market=UK');
      await answer(expectList('/api/caseload/mine'), { ...MINE, totalCount: 1 });
      expect(counts.counts().mine).toBeUndefined();
      await open('/caseload/mine?page=2');
      await answer(expectList('/api/caseload/mine'), { ...MINE, totalCount: 6 });
      expect(counts.counts().mine).toBe(6);
    });
  });

  describe('S-04 Unassigned (Lodged)', () => {
    it('shows market filter only, no status, outstanding or reported column, and the count line', async () => {
      await open('/caseload/unassigned?status=Approved');
      const req = expectList('/api/caseload/unassigned');
      expect(req.request.params.has('status')).toBe(false);
      await answer(req, UNASSIGNED);
      expect(root().querySelector('h1')?.textContent?.trim()).toBe(en.shell.tabs.unassigned);
      expect(headers()).toEqual(['Claim number', 'Claimant', 'Market', 'Line', 'Flags', 'Age (days)']);
      expect(text()).toContain(en.caseload.unassigned.sorted);
      expect(text()).toContain('3 unassigned claims. Lodged claims carry no reserve, so no outstanding is shown.');
      expect(root().querySelector('app-currency-totals')).toBeNull();
      expect(root().querySelectorAll('app-list-filters mat-form-field').length).toBe(1);
      expect(TestBed.inject(TabCountsStore).counts().unassigned).toBe(3);
    });

    it('a failure without a typed refusal uses caseload.loadFailedAll (ui-spec S-04 follow-up)', async () => {
      await open('/caseload/unassigned');
      await fail(expectList('/api/caseload/unassigned'), 'network');
      const alert = root().querySelector('[role="alert"]')?.textContent ?? '';
      expect(alert).toContain(en.caseload.loadFailedAll);
      expect(alert).not.toContain(en.caseload.loadFailed);
    });

    it('the claim link carries returnTo for S-04 (B2)', async () => {
      await open('/caseload/unassigned?market=AU');
      await answer(expectList('/api/caseload/unassigned'), UNASSIGNED);
      const navigateByUrl = vi.spyOn(router, 'navigateByUrl');
      (root().querySelector('tbody a') as HTMLAnchorElement).click();
      await settleNavigation();
      expect(navigateByUrl).toHaveBeenCalledWith(
        expect.anything(), expect.objectContaining({ state: { returnTo: '/caseload/unassigned?market=AU' } }));
    });

    it('shows its empty text', async () => {
      await open('/caseload/unassigned');
      await answer(expectList('/api/caseload/unassigned'), EMPTY);
      expect(text()).toContain(en.caseload.unassigned.empty);
    });
  });

  describe('S-06 Closed claims', () => {
    it('shows outcome, "Closed (UTC)" and final paid per cost type, no last assignee, and no totals', async () => {
      await open('/caseload/closed');
      await answer(expectList('/api/caseload/closed'), CLOSED);
      expect(root().querySelector('h1')?.textContent?.trim()).toBe(en.shell.tabs.closed);
      expect(headers()).toEqual([
        'Claim number', 'Claimant', 'Market', 'Line', 'Outcome', 'Closed (UTC)', 'Indemnity paid', 'Expense paid', 'Flags',
      ]);
      // B3: the outcome cell names the decline reason by its E03 label.
      const outcomeCell = root().querySelectorAll('tbody td')[4];
      expect(outcomeCell.textContent?.trim()).toBe('Declined (Late notification)');
      expect(text()).toContain('10 Dec 2026');
      expect(text()).toContain(en.caseload.closed.sorted);
      expect(root().querySelector('app-currency-totals')).toBeNull();
      expect(TestBed.inject(TabCountsStore).counts().closed).toBe(4);
    });

    it('the claim link carries returnTo for S-06 (B2)', async () => {
      await open('/caseload/closed?market=IE&page=2');
      await answer(expectList('/api/caseload/closed'), { ...CLOSED, page: 2, totalCount: 30 });
      const navigateByUrl = vi.spyOn(router, 'navigateByUrl');
      (root().querySelector('tbody a') as HTMLAnchorElement).click();
      await settleNavigation();
      expect(navigateByUrl).toHaveBeenCalledWith(
        expect.anything(), expect.objectContaining({ state: { returnTo: '/caseload/closed?market=IE&page=2' } }));
    });

    it('a failure without a typed refusal uses caseload.loadFailedAll', async () => {
      await open('/caseload/closed');
      await fail(expectList('/api/caseload/closed'), 'network');
      expect(root().querySelector('[role="alert"]')?.textContent).toContain("Couldn't load the claims.");
      button(en.common.checkAgain).click();
      await answer(expectList('/api/caseload/closed'), CLOSED);
    });

    it('shows its empty text', async () => {
      await open('/caseload/closed');
      await answer(expectList('/api/caseload/closed'), EMPTY);
      expect(text()).toContain(en.caseload.closed.empty);
    });
  });

  describe('counted text (design C2, ui-spec §9.8): singular for 1, plural for 2', () => {
    const caption = (): string | null | undefined => root().querySelector('caption')?.textContent;

    for (const [count, claims] of [[1, '1 claim'], [2, '2 claims']] as const) {
      it(`S-03 caption with ${count}`, async () => {
        await open('/caseload/mine');
        await answer(expectList('/api/caseload/mine'), { ...MINE, totalCount: count });
        expect(caption()).toBe(`My open claims, ${claims}, sorted flagged first then by follow-up date`);
      });

      it(`S-04 caption and footer with ${count}`, async () => {
        await open('/caseload/unassigned');
        await answer(expectList('/api/caseload/unassigned'), { ...UNASSIGNED, totalCount: count });
        expect(caption()).toBe(`Unassigned (Lodged), ${claims}, sorted oldest reported first`);
        expect(root().querySelector('.py-caseload__footer')?.textContent?.trim()).toBe(
          `${count} unassigned ${count === 1 ? 'claim' : 'claims'}. Lodged claims carry no reserve, so no outstanding is shown.`);
      });

      it(`S-06 caption with ${count}`, async () => {
        await open('/caseload/closed');
        await answer(expectList('/api/caseload/closed'), { ...CLOSED, totalCount: count });
        expect(caption()).toBe(`Closed claims, ${claims}, sorted newest closed first`);
      });
    }
  });
});
