import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { MatDialog } from '@angular/material/dialog';
import { Router, RouterOutlet, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { ReferenceData, Session } from '../models/api.models';
import { SESSION_STORAGE_KEY, SessionStore } from '../session/session.store';
import { ShellComponent } from './shell.component';
import { TabCountsStore } from './tab-counts.store';

@Component({ selector: 'app-blank', template: '<h1>page</h1>' })
class Blank {}

const session = (role: 'Adjuster' | 'Manager', displayName: string): Session => ({
  accessToken: 'token',
  expiresAt: '2999-01-01T00:00:00Z',
  user: { id: '11111111-1111-1111-1111-111111111111', username: 'user', displayName, role },
});

/** E03 fixture typed by api.models.ts; only `businessToday` matters here. */
const reference: ReferenceData = {
  businessToday: '2026-12-15',
  currencies: [{ code: 'GBP', minorUnits: 2 }],
  markets: [],
  declineReasons: [],
  documentTypes: [],
  adjusters: [],
  reason: { min: 10, max: 1000 },
  noteText: { min: 1, max: 4000 },
  messageText: { min: 1, max: 4000 },
  maxDocumentBytes: 10485760,
  maxDocumentsPerMessage: 5,
  allowedContentTypes: ['application/pdf'],
};

describe('ShellComponent (S-02)', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    sessionStorage.clear();
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([
          { path: 'sign-in', component: Blank },
          {
            path: '',
            component: ShellComponent,
            children: [
              { path: 'caseload/:view', component: Blank },
              { path: 'claims/:claimNumber', component: Blank },
            ],
          },
        ]),
      ],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    sessionStorage.clear();
    localStorage.clear();
  });

  async function open(url: string) {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl(url);
    const root = harness.routeNativeElement?.ownerDocument.body ?? document.body;
    const shell = root.querySelector('app-shell') as HTMLElement;
    return { harness, shell };
  }

  async function answerReference(harness: RouterTestingHarness) {
    http.expectOne('/api/reference').flush(reference);
    await harness.fixture.whenStable();
  }

  it('shows the landmarks, the skip link first, the product name, the DEMO chip and Find claim', async () => {
    TestBed.inject(SessionStore).signIn(session('Adjuster', 'Adjuster A'));
    const { harness, shell } = await open('/caseload/mine');
    await answerReference(harness);
    const first = shell.querySelector('a, button, input') as HTMLElement;
    expect(first.classList).toContain('py-skip-link');
    expect(first.textContent?.trim()).toBe('Skip to main content');
    expect(shell.querySelector('header .py-top-bar__product')?.textContent?.trim()).toBe('ProtectYou Claims Workbench');
    expect(shell.querySelector('header .py-top-bar__demo')?.textContent?.trim()).toBe('DEMO');
    expect(shell.querySelector('header [role="search"]')).not.toBeNull();
    expect(shell.querySelector('nav')?.getAttribute('aria-label')).toBe('Caseload');
    expect(shell.querySelector('main#py-main')?.textContent).toContain('page');
  });

  it('shows "Today 15 Dec 2026 (UTC calendar date)" from ReferenceStore once E03 has answered (FR-123, AC-62.2)', async () => {
    TestBed.inject(SessionStore).signIn(session('Adjuster', 'Adjuster A'));
    const { harness, shell } = await open('/caseload/mine');
    expect(shell.querySelector('.py-top-bar__today')).toBeNull();
    await answerReference(harness);
    expect(shell.querySelector('.py-top-bar__today')?.textContent?.trim()).toBe('Today 15 Dec 2026 (UTC calendar date)');
  });

  it('labels the user menu "{name} · {role}" with the role display name', async () => {
    TestBed.inject(SessionStore).signIn(session('Manager', 'Manager'));
    const { harness, shell } = await open('/caseload/open');
    await answerReference(harness);
    expect(shell.querySelector('.py-top-bar__user')?.textContent?.trim()).toContain('Manager · Claims Manager');
  });

  it.each([
    ['Adjuster', ['My open claims', 'Unassigned (Lodged)', 'All open claims', 'Closed claims']],
    ['Manager', ['All open claims', 'Closed claims', 'Dashboard', 'Awaiting approval']], // S1 and S2 add tabs
  ] as const)('shows the %s caseload tabs in order (ui-spec §2.3)', async (role, labels) => {
    TestBed.inject(SessionStore).signIn(session(role, 'X'));
    const { harness, shell } = await open('/caseload/closed');
    await answerReference(harness);
    const links = Array.from(shell.querySelectorAll('nav a'));
    expect(links.map((a) => a.textContent?.trim())).toEqual(labels);
    const active = links.find((a) => a.getAttribute('href') === '/caseload/closed');
    expect(active?.getAttribute('aria-selected')).toBe('true');
    expect(links.filter((a) => a.getAttribute('aria-selected') === 'true')).toHaveLength(1);
  });

  it('shows "{label} ({count})" only for a tab whose list has loaded in this browser tab, the bare label otherwise (G3)', async () => {
    TestBed.inject(SessionStore).signIn(session('Adjuster', 'Adjuster A'));
    const { harness, shell } = await open('/caseload/mine');
    await answerReference(harness);
    const labels = () => Array.from(shell.querySelectorAll('nav a')).map((a) => a.textContent?.trim());
    expect(labels()).toEqual(['My open claims', 'Unassigned (Lodged)', 'All open claims', 'Closed claims']);
    const counts = TestBed.inject(TabCountsStore);
    counts.set('mine', 12);
    counts.set('closed', 0);
    await harness.fixture.whenStable();
    expect(labels()).toEqual(['My open claims (12)', 'Unassigned (Lodged)', 'All open claims', 'Closed claims (0)']);
  });

  it('drops the tab counts on sign-out (G3)', async () => {
    TestBed.inject(SessionStore).signIn(session('Adjuster', 'Adjuster A'));
    TestBed.inject(TabCountsStore).set('mine', 12);
    const { harness, shell } = await open('/caseload/mine');
    await answerReference(harness);
    expect(shell.querySelector('nav a')?.textContent?.trim()).toBe('My open claims (12)');
    await TestBed.inject(SessionStore).signOut();
    await harness.fixture.whenStable();
    expect(TestBed.inject(TabCountsStore).counts()).toEqual({});
  });

  it('navigates to /claims/{normalized} on search (S-07, FR-11)', async () => {
    TestBed.inject(SessionStore).signIn(session('Adjuster', 'Adjuster A'));
    const { harness, shell } = await open('/caseload/mine');
    await answerReference(harness);
    const input = shell.querySelector('[role="search"] input') as HTMLInputElement;
    input.value = ' uk-mot-000123 ';
    input.dispatchEvent(new Event('input'));
    shell.querySelector('[role="search"]')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await harness.fixture.whenStable();
    expect(TestBed.inject(Router).url).toBe('/claims/UK-MOT-000123');
  });

  it('signs out this tab only: clears its sessionStorage entry, keeps other storage, opens /sign-in (AC-02.1)', async () => {
    TestBed.inject(SessionStore).signIn(session('Adjuster', 'Adjuster A'));
    localStorage.setItem('other', 'kept');
    sessionStorage.setItem('other', 'kept');
    const { harness, shell } = await open('/caseload/mine');
    await answerReference(harness);
    (shell.querySelector('.py-top-bar__user') as HTMLButtonElement).click();
    await harness.fixture.whenStable();
    const signOut = document.querySelector('.py-user-menu__sign-out') as HTMLButtonElement;
    expect(signOut.textContent?.trim()).toBe('Sign out');
    signOut.click();
    await harness.fixture.whenStable();
    expect(sessionStorage.getItem(SESSION_STORAGE_KEY)).toBeNull();
    expect(sessionStorage.getItem('other')).toBe('kept');
    expect(localStorage.getItem('other')).toBe('kept');
    expect(TestBed.inject(SessionStore).isAuthenticated()).toBe(false);
    expect(TestBed.inject(Router).url).toBe('/sign-in');
  });

  it('moves focus to main from the skip link', async () => {
    TestBed.inject(SessionStore).signIn(session('Adjuster', 'Adjuster A'));
    const { harness, shell } = await open('/caseload/mine');
    await answerReference(harness);
    (shell.querySelector('.py-skip-link') as HTMLAnchorElement).click();
    expect(document.activeElement?.id).toBe('py-main');
  });
});

@Component({
  selector: 'app-list-page',
  template: '<h1>list</h1><input class="filter" aria-label="filter" />',
})
class ListPage {}

@Component({
  selector: 'app-claim-page',
  imports: [RouterOutlet],
  template: '<h1>claim</h1><button type="button" class="section-tab">tab</button><router-outlet />',
})
class ClaimPage {}

@Component({ selector: 'app-section', template: '<p>section</p>' })
class Section {}

describe('ShellComponent focus after navigation (code audit T9.06 (h), R5-1; ui-spec §9.1)', () => {
  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([
          {
            path: '',
            component: ShellComponent,
            children: [
              { path: 'caseload/mine', component: ListPage, data: { view: 'mine' } },
              { path: 'caseload/unassigned', component: ListPage, data: { view: 'unassigned' } },
              {
                path: 'claims/:claimNumber',
                component: ClaimPage,
                children: [
                  { path: '', pathMatch: 'full', redirectTo: 'summary' },
                  { path: 'summary', component: Section },
                  { path: 'payments', component: Section },
                ],
              },
            ],
          },
        ]),
      ],
    });
    TestBed.inject(SessionStore).signIn(session('Adjuster', 'Adjuster A'));
  });

  afterEach(() => sessionStorage.clear());

  async function start(url: string) {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl(url);
    TestBed.inject(HttpTestingController).match('/api/reference').forEach((r) => r.flush(reference));
    await harness.fixture.whenStable();
    const router = TestBed.inject(Router);
    const go = async (target: string, extras: { replaceUrl?: boolean } = {}) => {
      await router.navigateByUrl(target, extras);
      await harness.fixture.whenStable();
    };
    const main = () => harness.fixture.nativeElement.querySelector('#py-main') as HTMLElement;
    return { harness, go, main };
  }

  it('does not move focus on the first navigation', async () => {
    await start('/caseload/mine');
    expect(document.activeElement?.tagName).not.toBe('H1');
  });

  it('(1) a list filter change (query parameters only) keeps focus on the filter control', async () => {
    const { go, main } = await start('/caseload/mine');
    const input = main().querySelector('.filter') as HTMLInputElement;
    input.focus();
    await go('/caseload/mine?status=Lodged&page=2');
    expect(document.activeElement).toBe(input);
  });

  it('(2) a claim section-tab switch keeps focus on the tab', async () => {
    const { go, main } = await start('/claims/UK-MOT-000123/summary');
    const tab = main().querySelector('.section-tab') as HTMLButtonElement;
    tab.focus();
    await go('/claims/UK-MOT-000123/payments');
    expect(document.activeElement).toBe(tab);
  });

  it('(3) /caseload/mine → /claims/{n} focuses the claim h1 (tabindex -1 added)', async () => {
    const { go, main } = await start('/caseload/mine');
    await go('/claims/UK-MOT-000123');
    const h1 = main().querySelector('h1') as HTMLElement;
    expect(h1.textContent).toBe('claim');
    expect(document.activeElement).toBe(h1);
    expect(h1.getAttribute('tabindex')).toBe('-1');
  });

  it('(4) /caseload/mine → /caseload/unassigned focuses the new h1', async () => {
    const { go, main } = await start('/caseload/mine');
    (main().querySelector('.filter') as HTMLInputElement).focus();
    await go('/caseload/unassigned');
    const h1 = main().querySelector('h1') as HTMLElement;
    expect(document.activeElement).toBe(h1);
    expect(h1.getAttribute('tabindex')).toBe('-1');
  });

  it('moves focus when only the claim number changes (route params)', async () => {
    const { go, main } = await start('/claims/UK-MOT-000123/summary');
    (main().querySelector('.section-tab') as HTMLButtonElement).focus();
    await go('/claims/UK-MOT-000124/summary');
    expect(document.activeElement).toBe(main().querySelector('h1'));
  });

  it('does not move focus for a replaceUrl navigation', async () => {
    const { go, main } = await start('/caseload/mine');
    const input = main().querySelector('.filter') as HTMLInputElement;
    input.focus();
    await go('/claims/UK-MOT-000123', { replaceUrl: true });
    expect(document.activeElement?.tagName).not.toBe('H1');
  });

  it('does not move focus while a dialog is open', async () => {
    const { go } = await start('/caseload/mine');
    vi.spyOn(TestBed.inject(MatDialog), 'openDialogs', 'get').mockReturnValue([{}] as never);
    await go('/claims/UK-MOT-000123');
    expect(document.activeElement?.tagName).not.toBe('H1');
  });
});

describe('ShellComponent top bar below 600 px (ui-spec §9.6, NFR-01)', () => {
  const originalMatchMedia = window.matchMedia;

  /** A `matchMedia` that answers `(max-width: Npx)` queries for a viewport of the given width. */
  function stubViewport(width: number): void {
    window.matchMedia = ((query: string): MediaQueryList => {
      const max = /max-width:\s*([\d.]+)px/.exec(query);
      return {
        matches: max !== null && width <= Number(max[1]),
        media: query,
        onchange: null,
        addEventListener: () => undefined,
        removeEventListener: () => undefined,
        addListener: () => undefined,
        removeListener: () => undefined,
        dispatchEvent: () => false,
      } as MediaQueryList;
    }) as typeof window.matchMedia;
  }

  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([{ path: '', component: ShellComponent, children: [{ path: 'caseload/:view', component: Blank }] }]),
      ],
    });
  });

  afterEach(() => {
    window.matchMedia = originalMatchMedia;
    sessionStorage.clear();
  });

  async function openShell(width: number) {
    stubViewport(width);
    TestBed.inject(SessionStore).signIn(session('Adjuster', 'Adjuster A'));
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/caseload/mine');
    TestBed.inject(HttpTestingController).expectOne('/api/reference').flush(reference);
    await harness.fixture.whenStable();
    const shell = (harness.routeNativeElement?.ownerDocument.body ?? document.body).querySelector('app-shell') as HTMLElement;
    const toggle = () => shell.querySelector('.py-top-bar__search-toggle') as HTMLButtonElement | null;
    const settle = async () => {
      harness.fixture.detectChanges();
      await harness.fixture.whenStable();
    };
    return { shell, toggle, settle };
  }

  it('at 599 px hides the search field behind a named search icon button, collapsed', async () => {
    const { shell, toggle } = await openShell(599);
    expect(shell.querySelector('header [role="search"]')).toBeNull();
    expect(toggle()?.getAttribute('aria-label')).toBe('Find claim');
    expect(toggle()?.getAttribute('aria-expanded')).toBe('false');
  });

  it('at 599 px the button reveals the field and moves focus into it', async () => {
    const { shell, toggle, settle } = await openShell(599);
    toggle()!.click();
    await settle();
    expect(shell.querySelector('header [role="search"]')).not.toBeNull();
    expect(toggle()?.getAttribute('aria-expanded')).toBe('true');
    expect(document.activeElement).toBe(shell.querySelector('header input[type="search"]'));
  });

  it('at 599 px Escape hides the field and returns focus to the button', async () => {
    const { shell, toggle, settle } = await openShell(599);
    toggle()!.click();
    await settle();
    shell.querySelector('header input[type="search"]')!.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await settle();
    expect(shell.querySelector('header [role="search"]')).toBeNull();
    expect(toggle()?.getAttribute('aria-expanded')).toBe('false');
    expect(document.activeElement).toBe(toggle());
  });

  it('at 600 px the field is shown directly and there is no search icon button', async () => {
    const { shell, toggle } = await openShell(600);
    expect(toggle()).toBeNull();
    expect(shell.querySelector('header [role="search"]')).not.toBeNull();
  });
});
