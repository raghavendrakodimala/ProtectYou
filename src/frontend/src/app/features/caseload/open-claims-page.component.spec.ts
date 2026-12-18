import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { By } from '@angular/platform-browser';
import { Route, Router, provideRouter, withComponentInputBinding } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { routes } from '../../app.routes';
import { authGuard } from '../../core/guards/auth.guard';
import en from '../../core/i18n/messages/en.json';
import { Market, OpenClaimRow, OpenSummary, Page, UserRef } from '../../core/models/api.models';
import { Refusal } from '../../core/models/problem';
import { ReferenceStore } from '../../core/reference/reference.store';
import { TabCountsStore } from '../../core/shell/tab-counts.store';
import { ListFiltersComponent } from '../../shared/list-filters/list-filters.component';
import { OpenClaimsPageComponent } from './open-claims-page.component';

@Component({ selector: 'app-blank', template: '' })
class Blank {}

const ADJUSTERS: UserRef[] = [
  { id: '7d1c0000-0000-0000-0000-00000000000a', displayName: 'Adjuster A' },
  { id: '7d1c0000-0000-0000-0000-00000000000b', displayName: 'Adjuster B' },
];

/** Only what the page and its money cells read from E03. */
const reference = {
  markets: signal<readonly Market[]>([
    { code: 'FR', currency: 'EUR', complaintsBody: 'Médiateur' },
    { code: 'AU', currency: 'AUD', complaintsBody: 'AFCA' },
  ]),
  adjusters: signal<readonly UserRef[]>(ADJUSTERS),
  minorUnits: (currency: string) => ({ GBP: 2, AUD: 2, EUR: 2, INR: 2 } as Record<string, number>)[currency],
  declineReasonLabel: (code: string) => code,
};

const money = (amount: string, currency: string) => ({ amount, currency });

const row = (claimNumber: string, extra: Partial<OpenClaimRow> = {}): OpenClaimRow => ({
  claimNumber, claimantName: 'Élise Marvant', status: 'Approved', market: 'FR', line: 'Property',
  flags: ['CoverageAlert'], ageDays: 18, followUpDate: '2026-12-16', assignee: ADJUSTERS[1],
  indemnityOutstanding: money('10000.00', 'EUR'), expenseOutstanding: money('0.00', 'EUR'), ...extra,
});

/** E08 fixture typed by `api.models.ts`. */
const OPEN: Page<OpenClaimRow> = {
  items: [
    row('FR-PRP-000210'),
    row('AU-PRP-000140', {
      claimantName: 'Liam Corrowee', status: 'Lodged', market: 'AU', assignee: null, flags: ['PickUpOverdue'],
      ageDays: 5, followUpDate: null, indemnityOutstanding: money('0.00', 'AUD'), expenseOutstanding: money('0.00', 'AUD'),
    }),
  ],
  page: 1, pageSize: 25, totalCount: 10, asOf: '2026-12-15T10:42:00Z',
  totals: [
    { currency: 'AUD', outstanding: money('9250.00', 'AUD'), indemnityOutstanding: money('9250.00', 'AUD'), expenseOutstanding: money('0.00', 'AUD') },
    { currency: 'EUR', outstanding: money('10000.00', 'EUR'), indemnityOutstanding: money('10000.00', 'EUR'), expenseOutstanding: money('0.00', 'EUR') },
  ],
};

const EMPTY: Page<OpenClaimRow> = { items: [], page: 1, pageSize: 25, totalCount: 0, asOf: '2026-12-15T10:42:00Z', totals: null };

/** E09 fixture typed by `api.models.ts` (AC-54.1, AC-55.1). */
const SUMMARY: OpenSummary = {
  asOf: '2026-12-15T10:40:00Z',
  exposure: [
    {
      currency: 'EUR',
      lines: [
        { market: 'IE', line: 'Motor', indemnityOutstanding: money('4000.00', 'EUR'), expenseOutstanding: money('500.00', 'EUR'),
          indemnityIncurred: money('4200.00', 'EUR'), expenseIncurred: money('650.00', 'EUR'),
          totalOutstanding: money('4500.00', 'EUR'), totalIncurred: money('4850.00', 'EUR') },
        { market: 'FR', line: 'Property', indemnityOutstanding: money('10000.00', 'EUR'), expenseOutstanding: money('0.00', 'EUR'),
          indemnityIncurred: money('10000.00', 'EUR'), expenseIncurred: money('0.00', 'EUR'),
          totalOutstanding: money('10000.00', 'EUR'), totalIncurred: money('10000.00', 'EUR') },
      ],
      indemnityOutstanding: money('14000.00', 'EUR'), expenseOutstanding: money('500.00', 'EUR'), totalOutstanding: money('14500.00', 'EUR'),
      indemnityIncurred: money('14200.00', 'EUR'), expenseIncurred: money('650.00', 'EUR'), totalIncurred: money('14850.00', 'EUR'),
    },
  ],
  countsByStatus: { Lodged: 2, InAssessment: 4, AwaitingInformation: 1, Approved: 3 },
  countsByFlag: { FollowUpOverdue: 3, ReplyOwed: 1 },
  unassignedLodged: 2,
  openCount: 10,
};

const refusal = (status: number, code: string, detail: string): Refusal => ({
  code, status, detail, traceId: 'trace-7', extensions: {},
});

const LIST = '/api/caseload/open';
const SUMMARY_URL = '/api/caseload/open/summary';

describe('OpenClaimsPageComponent (S-05a, S-05b)', () => {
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
            { path: 'caseload/open', component: OpenClaimsPageComponent },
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
  const headers = (): string[] => [...root().querySelectorAll('app-claim-table th')].map((th) => th.textContent?.trim() ?? '');
  const filters = (): ListFiltersComponent =>
    harness.fixture.debugElement.query(By.directive(ListFiltersComponent)).componentInstance as ListFiltersComponent;

  /** Lets a navigation finish; waiting for stability would also wait for the requests it starts. */
  async function settleNavigation(): Promise<void> {
    await new Promise((resolve) => setTimeout(resolve));
    TestBed.tick();
  }

  function expectRequest(path: string): TestRequest {
    TestBed.tick();
    return http.expectOne((r) => r.url === path);
  }

  async function stable(): Promise<void> {
    await harness.fixture.whenStable();
    harness.detectChanges();
  }

  async function answer(req: TestRequest, body: object): Promise<void> {
    req.flush(body);
    await stable();
  }

  /** Fails a request without waiting (another request may still be open). */
  function failNow(req: TestRequest, failure: Refusal | 'network'): void {
    if (failure === 'network') req.error(new ProgressEvent('error'));
    else req.flush(failure, { status: failure.status, statusText: failure.code });
  }

  /** Opens the page and answers its two reads (E08 and E09). */
  async function open(url = '/caseload/open', list: object = OPEN, summary: object = SUMMARY): Promise<TestRequest> {
    await harness.navigateByUrl(url);
    const listReq = expectRequest(LIST);
    expectRequest(SUMMARY_URL).flush(summary);
    await answer(listReq, list);
    return listReq;
  }

  function button(label: string): HTMLButtonElement {
    const found = [...root().querySelectorAll('button')].find((b) => b.textContent?.trim() === label);
    if (!found) throw new Error(`no button ${label}`);
    return found;
  }

  const hasButton = (label: string): boolean =>
    [...root().querySelectorAll('button')].some((b) => b.textContent?.trim() === label);

  async function showSummary(): Promise<void> {
    button(en.caseload.open.subViews.summary).click();
    await harness.fixture.whenStable();
    harness.detectChanges();
  }

  describe('S-05a Claims', () => {
    it('sends pageSize=25 and shows the heading, toggle, "as of", order line, assignee and cost-type columns', async () => {
      const req = await open();
      expect(req.request.params.get('page')).toBe('1');
      expect(req.request.params.get('pageSize')).toBe('25');
      expect(req.request.params.has('status')).toBe(false);

      expect(root().querySelector('h1')?.textContent?.trim()).toBe(en.shell.tabs.open);
      const toggle = root().querySelector('mat-button-toggle-group');
      expect(toggle?.getAttribute('aria-label')).toBe(en.caseload.open.subViews.label);
      expect(text()).toContain(en.caseload.open.subViews.claims);
      expect(text()).toContain('As of 15 Dec 2026, 10:42 UTC');
      expect(text()).toContain(en.caseload.open.sorted);
      expect(headers()).toEqual([
        'Claim number', 'Claimant', 'Status', 'Market', 'Line', 'Assignee', 'Flags', 'Age (days)', 'Follow-up',
        'Indemnity outstanding', 'Expense outstanding',
      ]);
      expect(root().querySelector('caption')?.textContent).toBe(
        'All open claims, 10 claims, sorted flagged first then by follow-up date');
      const cells = (claimNumber: string) => [...root().querySelectorAll('tbody tr')]
        .find((tr) => tr.textContent?.includes(claimNumber))?.querySelectorAll('td') ?? [];
      expect(cells('FR-PRP-000210')[5].textContent?.trim()).toBe('Adjuster B');
      // ui-spec 2026-12-17 follow-up: "Unassigned", no leading dash.
      expect(cells('AU-PRP-000140')[5].textContent?.trim()).toBe(en.common.claimTable.unassigned);
      expect(cells('FR-PRP-000210')[9].textContent).toContain('EUR 10,000.00');
      expect(cells('FR-PRP-000210')[10].textContent).toContain('EUR 0.00');
    });

    it('offers the status (open statuses only), market and assignee (adjusters only) filters', async () => {
      await open();
      const f = filters();
      expect(f.fields()).toEqual(['status', 'market', 'assignee']);
      expect(f.statusOptions()).toEqual(['Lodged', 'InAssessment', 'AwaitingInformation', 'Approved']);
      expect(f.marketOptions()).toEqual(['FR', 'AU']);
      expect(f.assigneeOptions()).toEqual(ADJUSTERS);
    });

    it('shows the per-currency footer with the S-03 totals label and never a cross-currency total', async () => {
      await open();
      const footer = root().querySelector('app-currency-totals')?.textContent ?? '';
      expect(footer).toContain(en.common.currencyTotals.label);
      expect(footer).toContain('AUD 9,250.00');
      expect(footer).toContain('EUR 10,000.00');
      expect(footer).not.toContain('19,250');
    });

    it('reads the filters and page from the URL query and sends them (server paging and filters)', async () => {
      const req = await open(`/caseload/open?status=InAssessment&market=FR&assigneeId=${ADJUSTERS[1].id}&page=2`,
        { ...OPEN, page: 2, totalCount: 30 });
      expect(req.request.params.get('status')).toBe('InAssessment');
      expect(req.request.params.get('market')).toBe('FR');
      expect(req.request.params.get('assigneeId')).toBe(ADJUSTERS[1].id);
      expect(req.request.params.get('page')).toBe('2');
      expect(filters().value()).toEqual({ status: 'InAssessment', market: 'FR', assigneeId: ADJUSTERS[1].id });
    });

    it('ignores a status that is not open (AC-53.4)', async () => {
      const req = await open('/caseload/open?status=Closed');
      expect(req.request.params.has('status')).toBe(false);
    });

    it('a filter change rewrites the query without a new history entry and goes back to page 1', async () => {
      await open('/caseload/open?page=2', { ...OPEN, page: 2, totalCount: 30 });
      const navigate = vi.spyOn(router, 'navigate');
      filters().filtersChange.emit({ status: null, market: null, assigneeId: ADJUSTERS[1].id });
      await settleNavigation();
      expect(navigate).toHaveBeenCalledWith([], expect.objectContaining({ replaceUrl: true }));
      expect(router.url).toBe(`/caseload/open?assigneeId=${ADJUSTERS[1].id}`);
      const req = expectRequest(LIST);
      expect(req.request.params.get('assigneeId')).toBe(ADJUSTERS[1].id);
      expect(req.request.params.get('page')).toBe('1');
      const summaryReq = expectRequest(SUMMARY_URL);
      expect(summaryReq.request.params.get('assigneeId')).toBe(ADJUSTERS[1].id);
      expect(summaryReq.request.params.has('page')).toBe(false);
      summaryReq.flush(SUMMARY);
      await answer(req, OPEN);
    });

    it('sends the URL filters on E09 and reads it again on each filter change', async () => {
      await harness.navigateByUrl('/caseload/open?status=Lodged&market=FR');
      const listReq = expectRequest(LIST);
      const summaryReq = expectRequest(SUMMARY_URL);
      expect(summaryReq.request.params.get('status')).toBe('Lodged');
      expect(summaryReq.request.params.get('market')).toBe('FR');
      expect(summaryReq.request.params.has('assigneeId')).toBe(false);
      summaryReq.flush(SUMMARY);
      await answer(listReq, OPEN);
      filters().filtersChange.emit({ status: null, market: 'AU', assigneeId: null });
      await settleNavigation();
      const next = expectRequest(SUMMARY_URL);
      expect(next.request.params.has('status')).toBe(false);
      expect(next.request.params.get('market')).toBe('AU');
      next.flush(SUMMARY);
      await answer(expectRequest(LIST), OPEN);
    });

    it('uses the singular caption for one claim', async () => {
      await open('/caseload/open', { ...OPEN, totalCount: 1 });
      expect(root().querySelector('caption')?.textContent).toBe(
        'All open claims, 1 claim, sorted flagged first then by follow-up date');
    });

    it('a page change writes page to the query with replaceUrl', async () => {
      await open('/caseload/open?market=FR', { ...OPEN, totalCount: 60 });
      const navigate = vi.spyOn(router, 'navigate');
      (root().querySelector('button.mat-mdc-paginator-navigation-next') as HTMLButtonElement).click();
      await settleNavigation();
      expect(navigate).toHaveBeenCalledWith([], expect.objectContaining({ replaceUrl: true }));
      expect(router.url).toBe('/caseload/open?market=FR&page=2');
      await answer(expectRequest(LIST), { ...OPEN, page: 2, totalCount: 60 });
    });

    it('a row click opens the claim with router state returnTo = router.url', async () => {
      await open('/caseload/open?market=FR');
      const navigate = vi.spyOn(router, 'navigate');
      (root().querySelector('tr.py-claim-table__row td:nth-child(2)') as HTMLElement).click();
      await settleNavigation();
      expect(navigate).toHaveBeenCalledWith(['/claims', 'FR-PRP-000210'], { state: { returnTo: '/caseload/open?market=FR' } });
      expect(router.url).toBe('/claims/FR-PRP-000210');
    });

    it('after a filter change the claim link state carries the new query string (B2)', async () => {
      await open();
      filters().filtersChange.emit({ status: 'Approved', market: 'FR', assigneeId: null });
      await settleNavigation();
      const summaryReq = expectRequest(SUMMARY_URL);
      summaryReq.flush(SUMMARY);
      await answer(expectRequest(LIST), OPEN);
      const navigateByUrl = vi.spyOn(router, 'navigateByUrl');
      (root().querySelector('tbody a') as HTMLAnchorElement).click();
      await settleNavigation();
      expect(navigateByUrl).toHaveBeenCalledWith(
        expect.anything(), expect.objectContaining({ state: { returnTo: '/caseload/open?status=Approved&market=FR' } }));
      expect(router.url).toBe('/claims/FR-PRP-000210');
    });

    it('shows the count strip from E09, and a count link applies its status filter in place', async () => {
      await open('/caseload/open?page=2', { ...OPEN, page: 2, totalCount: 30 });
      const strip = root().querySelector('app-count-strip')?.textContent ?? '';
      expect(strip).toContain('Open 10');
      expect(strip).toContain('In assessment 4');
      expect(strip).toContain('Unassigned Lodged: 2');
      const link = [...root().querySelectorAll('app-count-strip a')].find((a) => a.textContent?.trim() === 'Approved 3') as HTMLAnchorElement;
      const navigateByUrl = vi.spyOn(router, 'navigateByUrl');
      link.click();
      await settleNavigation();
      expect(navigateByUrl).toHaveBeenCalledWith(expect.anything(), expect.objectContaining({ replaceUrl: true }));
      expect(router.url).toBe('/caseload/open?status=Approved');
      expectRequest(SUMMARY_URL).flush(SUMMARY);
      await answer(expectRequest(LIST), OPEN);
    });

    it('shows the unfiltered empty text, and the filtered empty text with Clear filters', async () => {
      await open('/caseload/open', EMPTY);
      expect(text()).toContain(en.caseload.open.empty);

      await harness.navigateByUrl('/caseload/open?market=AU');
      expectRequest(SUMMARY_URL).flush(SUMMARY);
      await answer(expectRequest(LIST), EMPTY);
      expect(text()).toContain(en.caseload.filteredEmpty);
      const clears = [...root().querySelectorAll('button')].filter((b) => b.textContent?.trim() === en.common.listFilters.clear);
      clears[clears.length - 1].click();
      await settleNavigation();
      expect(router.url).toBe('/caseload/open');
      expectRequest(SUMMARY_URL).flush(SUMMARY);
      await answer(expectRequest(LIST), EMPTY);
    });

    it('Refresh reads the list and the summary again', async () => {
      await open();
      (root().querySelector('app-as-of button') as HTMLButtonElement).click();
      const listReq = expectRequest(LIST);
      expectRequest(SUMMARY_URL).flush(SUMMARY);
      await answer(listReq, { ...OPEN, asOf: '2026-12-15T11:05:00Z' });
      expect(text()).toContain('As of 15 Dec 2026, 11:05 UTC');
    });

    it('publishes the open tab count after an unfiltered load only (R5-2)', async () => {
      const counts = TestBed.inject(TabCountsStore);
      await open('/caseload/open?market=FR', { ...OPEN, totalCount: 1 });
      expect(counts.counts().open).toBeUndefined();
      await harness.navigateByUrl('/caseload/open?page=2');
      expectRequest(SUMMARY_URL).flush(SUMMARY);
      await answer(expectRequest(LIST), { ...OPEN, page: 2, totalCount: 10 });
      expect(counts.counts().open).toBe(10);
    });

    describe('a failed list read (QH54-05, A-T9.11b)', () => {
      it.each([
        ['429', refusal(429, 'RATE_LIMITED', 'Too many requests. Wait a moment, then check again.')],
        ['504', refusal(504, 'REQUEST_TIMEOUT', 'The server took too long to answer. Use Check again.')],
      ])('a %s shows its detail and Check again, which reloads the list', async (_status, problem) => {
        await harness.navigateByUrl('/caseload/open');
        const listReq = expectRequest(LIST);
        expectRequest(SUMMARY_URL).flush(SUMMARY);
        failNow(listReq, problem);
        await stable();
        expect(root().querySelector('[role="alert"]')?.textContent).toContain(problem.detail);
        button(en.common.checkAgain).click();
        await answer(expectRequest(LIST), OPEN);
        expect(root().querySelector('[role="alert"]')).toBeNull();
        http.expectNone(SUMMARY_URL);
      });

      it('a network failure shows caseload.loadFailedAll and Check again, which reloads the list', async () => {
        await harness.navigateByUrl('/caseload/open');
        const listReq = expectRequest(LIST);
        expectRequest(SUMMARY_URL).flush(SUMMARY);
        failNow(listReq, 'network');
        await stable();
        expect(root().querySelector('[role="alert"]')?.textContent).toContain(en.caseload.loadFailedAll);
        button(en.common.checkAgain).click();
        await answer(expectRequest(LIST), OPEN);
        expect(root().querySelector('[role="alert"]')).toBeNull();
      });

      it('keeps the last good rows greyed with their old "as of", and never retries by itself', async () => {
        await open();
        (root().querySelector('app-as-of button') as HTMLButtonElement).click();
        const listReq = expectRequest(LIST);
        expectRequest(SUMMARY_URL).flush(SUMMARY);
        failNow(listReq, 'network');
        await stable();
        expect(text()).toContain('FR-PRP-000210');
        expect(text()).toContain('As of 15 Dec 2026, 10:42 UTC');
        expect(root().querySelector('app-claim-table')?.classList).toContain('py-open--stale');
        http.expectNone(LIST);
      });
    });
  });

  describe('S-05b Exposure summary', () => {
    it('shows the summary with its own "as of", per currency, under the filter bar', async () => {
      await open();
      await showSummary();
      expect(root().querySelector('app-exposure-summary')).not.toBeNull();
      expect(root().querySelector('app-claim-table')).toBeNull();
      expect(root().querySelector('app-list-filters')).not.toBeNull();
      expect(text()).toContain('As of 15 Dec 2026, 10:40 UTC');
      expect(text()).toContain(en.caseload.open.summary.note);
      expect(text()).toContain('EUR total');
      expect(text()).toContain('EUR 14,500.00');
      expect(text()).not.toContain('Filtered:');
      expect(text()).toContain('Unassigned Lodged: 2 (no reserve; not in figures)');
    });

    it('shows the Filtered label and the filtered empty text when a filter is active', async () => {
      await open(`/caseload/open?status=Lodged&assigneeId=${ADJUSTERS[0].id}`);
      await showSummary();
      expect(text()).toContain('Filtered: status Lodged, assignee Adjuster A');
      await harness.navigateByUrl('/caseload/open?market=AU');
      const listReq = expectRequest(LIST);
      expectRequest(SUMMARY_URL).flush({ ...SUMMARY, exposure: [], countsByStatus: {}, unassignedLodged: 0, openCount: 0 });
      await answer(listReq, OPEN);
      expect(text()).toContain('No open claims match these filters.');
      expect(root().querySelector('app-exposure-summary table')).toBeNull();
    });

    describe('a failed summary read (QH54-05, A-T9.11b)', () => {
      it.each([
        ['429', refusal(429, 'RATE_LIMITED', 'Too many requests. Wait a moment, then check again.')],
        ['504', refusal(504, 'REQUEST_TIMEOUT', 'The server took too long to answer. Use Check again.')],
      ])('a %s shows its detail and Check again, which reloads the summary', async (_status, problem) => {
        await harness.navigateByUrl('/caseload/open');
        const listReq = expectRequest(LIST);
        failNow(expectRequest(SUMMARY_URL), problem);
        await answer(listReq, OPEN);
        await showSummary();
        expect(root().querySelector('[role="alert"]')?.textContent).toContain(problem.detail);
        button(en.common.checkAgain).click();
        await answer(expectRequest(SUMMARY_URL), SUMMARY);
        expect(root().querySelector('[role="alert"]')).toBeNull();
        expect(root().querySelector('app-exposure-summary')).not.toBeNull();
        http.expectNone(LIST);
      });

      it('a network failure shows exposure.loadFailed and Check again, which reloads the summary', async () => {
        await harness.navigateByUrl('/caseload/open');
        const listReq = expectRequest(LIST);
        failNow(expectRequest(SUMMARY_URL), 'network');
        await answer(listReq, OPEN);
        await showSummary();
        expect(root().querySelector('[role="alert"]')?.textContent).toContain(en.exposure.loadFailed);
        button(en.common.checkAgain).click();
        await answer(expectRequest(SUMMARY_URL), SUMMARY);
        expect(root().querySelector('[role="alert"]')).toBeNull();
      });

      it('on the Claims view the count strip failure shows exposure.loadFailed', async () => {
        await harness.navigateByUrl('/caseload/open');
        const listReq = expectRequest(LIST);
        failNow(expectRequest(SUMMARY_URL), 'network');
        await answer(listReq, OPEN);
        expect(root().querySelector('app-count-strip')).toBeNull();
        expect(root().querySelector('[role="alert"]')?.textContent).toContain(en.exposure.loadFailed);
      });

      it('keeps the last good figures greyed with their old "as of"', async () => {
        await open();
        await showSummary();
        (root().querySelector('app-as-of button') as HTMLButtonElement).click();
        const listReq = expectRequest(LIST);
        failNow(expectRequest(SUMMARY_URL), 'network');
        await answer(listReq, OPEN);
        expect(text()).toContain('EUR 14,500.00');
        expect(text()).toContain('As of 15 Dec 2026, 10:40 UTC');
        expect(root().querySelector('app-exposure-summary')?.classList).toContain('py-open--stale');
        expect(hasButton(en.common.checkAgain)).toBe(true);
        http.expectNone(SUMMARY_URL);
      });
    });
  });

  it('is routed at /caseload/open for every signed-in role (the Manager start page, FR-107)', async () => {
    const route = routes.flatMap((r) => r.children ?? []).find((r: Route) => r.path === 'caseload/open');
    expect(route?.canActivate).toEqual([authGuard]);
    expect(route?.title).toBeDefined();
    expect(await route?.loadComponent?.()).toBe(OpenClaimsPageComponent);
  });
});
