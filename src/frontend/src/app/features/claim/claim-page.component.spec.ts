import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter, withComponentInputBinding } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { apiPaths } from '../../core/api/api-paths';
import { ClaimSummary, Money, Role } from '../../core/models/api.models';
import { ReferenceStore } from '../../core/reference/reference.store';
import { SessionStore } from '../../core/session/session.store';
import { ClaimPageComponent, acceptedReturnTo } from './claim-page.component';
import { SummarySectionComponent } from './sections/summary-section.component';
import { claimSummary } from '../../testing/claim-summary';
import { moneyStub } from '../../testing/reference-stub';

const GBP = (amount: string): Money => ({ amount, currency: 'GBP' });

const REFERENCE = {
  ...moneyStub((currency: string) => (currency === 'GBP' ? 2 : undefined)),
  declineReasonLabel: (code: string) => code,
};

@Component({ selector: 'app-blank', template: '' })
class Blank {}

const problem = (status: number, code: string, detail: string) =>
  ({ code, status, detail, traceId: 'trace-9', extensions: {} });

const URL = apiPaths.claim('UK-MOT-000123');

describe('ClaimPageComponent (S-08 frame)', () => {
  let controller: HttpTestingController;

  const setUp = (role: Role = 'Adjuster') => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          { path: 'caseload/:view', component: Blank },
          {
            path: 'claims/:claimNumber',
            component: ClaimPageComponent,
            children: [
              { path: '', pathMatch: 'full', redirectTo: 'summary' },
              { path: 'summary', component: SummarySectionComponent },
            ],
          },
        ], withComponentInputBinding()),
        provideHttpClient(), provideHttpClientTesting(),
        { provide: ReferenceStore, useValue: REFERENCE },
      ],
    });
    TestBed.inject(SessionStore).signIn({
      accessToken: 't', expiresAt: '2999-01-01T00:00:00Z',
      user: { id: 'u-1', username: 'u', displayName: 'U', role },
    });
    controller = TestBed.inject(HttpTestingController);
  };

  afterEach(() => {
    controller.verify();
    sessionStorage.clear();
  });

  /** Opens `/claims/UK-MOT-000123` (with optional router state) and returns the harness. */
  const open = async (state?: Record<string, unknown>) => {
    const harness = await RouterTestingHarness.create();
    await TestBed.inject(Router).navigateByUrl('/claims/UK-MOT-000123', { state });
    // E11 is still pending here, so the app is not stable yet: render once instead of waiting.
    TestBed.tick();
    harness.detectChanges();
    return harness;
  };
  const answer = async (harness: RouterTestingHarness, summary: ClaimSummary = claimSummary()) => {
    TestBed.tick();
    controller.expectOne(URL).flush(summary);
    await harness.fixture.whenStable();
  };
  const root = (harness: RouterTestingHarness) => harness.routeNativeElement as HTMLElement;
  const text = (el: Element | null | undefined) => el?.textContent?.replace(/\s+/g, ' ').trim();

  it('reads the claim number from the route, shows skeletons with aria-busy, then the header, tabs and Summary', async () => {
    setUp();
    const harness = await open();
    expect(root(harness).querySelector('[aria-busy="true"] h1')?.textContent).toBe('UK-MOT-000123');
    // Focus target after navigation (ui-spec §9.1; T9.19): the h1 is focusable from script only.
    expect(root(harness).querySelector('[aria-busy="true"] h1')?.getAttribute('tabindex')).toBe('-1');
    await answer(harness);
    expect(root(harness).querySelector('[aria-busy]')).toBeNull();
    expect(text(root(harness).querySelector('app-claim-header h1'))).toBe('UK-MOT-000123');
    expect(TestBed.inject(Router).url).toBe('/claims/UK-MOT-000123/summary');
    expect(root(harness).querySelector('app-summary-section .py-summary')).not.toBeNull();
    expect(text(root(harness).querySelector('.py-as-of__text'))).toMatch(/^Loaded \d{1,2} \w{3} \d{4}, \d{2}:\d{2} UTC$/);
  });

  it('tab labels show the section counts, the Messages tab marks "reply owed", and the tabs are URL links', async () => {
    setUp();
    const harness = await open();
    await answer(harness);
    const tabs = [...root(harness).querySelectorAll('nav a')];
    expect(tabs.map((t) => text(t))).toEqual(['Summary', 'Financials', 'Payments (5)', 'Documents (3)',
      'Messages (3) mailreply owed', 'File notes (2)', 'Letters (1)', 'History']);
    expect(tabs.map((t) => t.getAttribute('href'))).toEqual(['summary', 'financials', 'payments', 'documents', 'messages',
      'notes', 'letters', 'history'].map((s) => `/claims/UK-MOT-000123/${s}`));
    expect(root(harness).querySelector('nav')?.getAttribute('aria-label')).toBe('Claim sections');
    expect(tabs[0].classList).toContain('mdc-tab--active');
  });

  it('tab counts follow applyAppend without a reload (LD-21)', async () => {
    setUp();
    const harness = await open();
    await answer(harness, claimSummary({ flags: [] }));
    const page = harness.fixture.debugElement.query((d) => d.componentInstance instanceof ClaimPageComponent);
    const store = page.injector.get(ClaimPageComponent)['store'];
    store.applyAppend(['ReplyOwed'], { messages: 1, documents: 2 });
    await harness.fixture.whenStable();
    const tabs = [...root(harness).querySelectorAll('nav a')].map((t) => text(t));
    expect(tabs[3]).toBe('Documents (5)');
    expect(tabs[4]).toBe('Messages (4) mailreply owed');
    controller.expectNone(URL);
  });

  it('the Manager sees no action buttons (AC-04.1)', async () => {
    setUp('Manager');
    const harness = await open();
    await answer(harness, claimSummary({ allowedActions: [] }));
    expect(text(root(harness).querySelector('.py-claim-header__view-only'))).toBe('View only');
    expect(root(harness).querySelector('.py-claim-header__actions')).toBeNull();
  });

  it('a 404 CLAIM_NOT_FOUND renders S-12 inside the frame with the routed number (AC-12.3)', async () => {
    setUp();
    const harness = await open();
    controller.expectOne(URL).flush(problem(404, 'CLAIM_NOT_FOUND', 'server text'), { status: 404, statusText: 'Not Found' });
    await harness.fixture.whenStable();
    expect(text(root(harness).querySelector('app-not-found-page h1'))).toBe('No claim has the number UK-MOT-000123.');
    expect(root(harness).querySelector('app-refusal-alert')).toBeNull();
    expect(root(harness).textContent).not.toContain('server text');
  });

  describe('load errors (QH54-05)', () => {
    const cases: [string, (req: ReturnType<HttpTestingController['expectOne']>) => void, string][] = [
      ['429 RATE_LIMITED', (req) => req.flush(problem(429, 'RATE_LIMITED', 'Too many requests. Wait a moment and try again.'),
        { status: 429, statusText: 'Too Many Requests' }), 'Too many requests. Wait a moment and try again.'],
      ['504 REQUEST_TIMEOUT', (req) => req.flush(problem(504, 'REQUEST_TIMEOUT', 'The request took too long. Use Check again.'),
        { status: 504, statusText: 'Gateway Timeout' }), 'The request took too long. Use Check again.'],
      ['a network failure', (req) => req.error(new ProgressEvent('error')), "Couldn't load this claim."],
    ];
    for (const [name, respond, message] of cases) {
      it(`${name} shows its message with "Check again", which reads E11 again`, async () => {
        setUp();
        const harness = await open();
        respond(controller.expectOne(URL));
        await harness.fixture.whenStable();
        const alert = root(harness).querySelector('app-refusal-alert')!;
        expect(text(alert.querySelector('.py-refusal-alert__text'))).toBe(message);
        const checkAgain = alert.querySelector('.py-refusal-alert__action') as HTMLButtonElement;
        expect(text(checkAgain)).toBe('Check again');
        expect(text(root(harness).querySelector('h1'))).toBe('UK-MOT-000123');
        expect(root(harness).querySelector('h1')?.getAttribute('tabindex')).toBe('-1');
        checkAgain.click();
        await answer(harness);
        expect(root(harness).querySelector('app-refusal-alert')).toBeNull();
        expect(text(root(harness).querySelector('app-claim-header h1'))).toBe('UK-MOT-000123');
      });
    }

    it('a refusal that cannot be checked again shows its detail without the action', async () => {
      setUp();
      const harness = await open();
      controller.expectOne(URL).flush(problem(403, 'ROLE_NOT_PERMITTED', 'Not allowed.'), { status: 403, statusText: 'Forbidden' });
      await harness.fixture.whenStable();
      expect(text(root(harness).querySelector('.py-refusal-alert__text'))).toBe('Not allowed.');
      expect(root(harness).querySelector('.py-refusal-alert__action')).toBeNull();
    });
  });

  describe('back link (A-T9.11 G3)', () => {
    const back = (harness: RouterTestingHarness) => root(harness).querySelector('.py-claim-page__back')!;

    it('returns to the list it came from, with its filters', async () => {
      setUp();
      const harness = await open({ returnTo: '/caseload/unassigned?market=UK&page=2' });
      await answer(harness);
      expect(text(back(harness))).toBe('chevron_left Back to Unassigned (Lodged)');
      expect(back(harness).getAttribute('href')).toBe('/caseload/unassigned?market=UK&page=2');
    });

    it('falls back to the Adjuster start list when there is no list state (search, deep link)', async () => {
      setUp();
      const harness = await open();
      await answer(harness);
      expect(text(back(harness))).toBe('chevron_left Back to My open claims');
      expect(back(harness).getAttribute('href')).toBe('/caseload/mine');
    });

    it('falls back to the Manager start list for a returnTo outside the lists', async () => {
      setUp('Manager');
      const harness = await open({ returnTo: 'https://example.test/caseload/mine' });
      await answer(harness);
      expect(text(back(harness))).toBe('chevron_left Back to All open claims');
      expect(back(harness).getAttribute('href')).toBe('/caseload/open');
    });

    it('acceptedReturnTo accepts only a listed path under /caseload/', () => {
      expect(acceptedReturnTo({ returnTo: '/caseload/closed?market=IN' })).toBe('/caseload/closed?market=IN');
      expect(acceptedReturnTo({ returnTo: '/caseload/mine' })).toBe('/caseload/mine');
      expect(acceptedReturnTo({ returnTo: '/caseload/other' })).toBeNull();
      expect(acceptedReturnTo({ returnTo: '/claims/UK-MOT-000100' })).toBeNull();
      expect(acceptedReturnTo({ returnTo: '/caseload//evil.test' })).toBeNull();
      expect(acceptedReturnTo({ returnTo: '/caseload/mine\\x' })).toBeNull();
      expect(acceptedReturnTo({ returnTo: 42 })).toBeNull();
      expect(acceptedReturnTo(null)).toBeNull();
    });
  });
});
