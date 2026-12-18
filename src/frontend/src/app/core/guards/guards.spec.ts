import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import {
  ActivatedRouteSnapshot, CanActivateFn, GuardResult, MaybeAsync, RedirectCommand, Router, RouterStateSnapshot,
  UrlTree, provideRouter,
} from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { MessageService } from '../i18n/message.service';
import { Role, Session } from '../models/api.models';
import { noticeFrom } from '../session/session-navigation';
import { SessionStore } from '../session/session.store';
import { routes } from '../../app.routes';
import { anonymousOnlyGuard } from './anonymous-only.guard';
import { authGuard } from './auth.guard';
import { roleGuard } from './role.guard';
import { startRedirectGuard } from './start-redirect.guard';

@Component({ selector: 'app-blank', template: '' })
class Blank {}

const session = (role: Role, expiresAt = '2999-01-01T00:00:00Z'): Session => ({
  accessToken: 'token',
  expiresAt,
  user: { id: '44444444-4444-4444-4444-444444444444', username: 'user', displayName: 'User', role },
});

describe('guards', () => {
  let router: Router;
  let store: SessionStore;
  let m: MessageService;

  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
    router = TestBed.inject(Router);
    store = TestBed.inject(SessionStore);
    m = TestBed.inject(MessageService);
  });

  afterEach(() => sessionStorage.clear());

  const run = (guard: CanActivateFn, url: string): MaybeAsync<GuardResult> =>
    TestBed.runInInjectionContext(() =>
      guard({} as ActivatedRouteSnapshot, { url } as RouterStateSnapshot),
    );

  const url = (result: unknown): string => {
    if (result instanceof RedirectCommand) return router.serializeUrl(result.redirectTo);
    if (result instanceof UrlTree) return router.serializeUrl(result);
    throw new Error(`not a redirect: ${String(result)}`); // text-ok: test failure message
  };

  const noticeText = (result: unknown): string | null => {
    const key = result instanceof RedirectCommand ? noticeFrom(result.navigationBehaviorOptions?.state) : null;
    return key === null ? null : m.t(key);
  };

  describe('authGuard', () => {
    it('lets a signed-in tab through', () => {
      store.signIn(session('Adjuster'));
      expect(run(authGuard, '/caseload/closed')).toBe(true);
    });

    it('sends a signed-out tab to /sign-in with returnUrl, no notice', () => {
      const result = run(authGuard, '/claims/UK-MOT-000123');
      expect(url(result)).toBe('/sign-in?returnUrl=%2Fclaims%2FUK-MOT-000123');
      expect(noticeText(result)).toBeNull();
    });

    it('clears an expired session and redirects with the session-ended text', () => {
      store.signIn(session('Adjuster', '2000-01-01T00:00:00Z'));
      const result = run(authGuard, '/caseload/closed');
      expect(store.session()).toBeNull();
      expect(url(result)).toBe('/sign-in?returnUrl=%2Fcaseload%2Fclosed');
      expect(noticeText(result)).toBe('Your session has ended. Sign in again.');
    });
  });

  describe('roleGuard', () => {
    it('lets the right role through', () => {
      store.signIn(session('Adjuster'));
      expect(run(roleGuard('Adjuster'), '/caseload/mine')).toBe(true);
      store.signIn(session('Manager'));
      expect(run(roleGuard('Manager'), '/dashboard')).toBe(true);
    });

    it('a Manager on an Adjuster page goes to /forbidden with "Claims Managers have view-only access."', () => {
      store.signIn(session('Manager'));
      const result = run(roleGuard('Adjuster'), '/caseload/mine');
      expect(url(result)).toBe('/forbidden');
      expect(noticeFrom((result as RedirectCommand).navigationBehaviorOptions?.state)).toBe('mirror.ROLE_NOT_PERMITTED.Detail');
      expect(noticeText(result)).toBe('Claims Managers have view-only access.');
    });

    it('an Adjuster on a Manager page goes to /forbidden with "This page is for the Claims Manager."', () => {
      store.signIn(session('Adjuster'));
      const result = run(roleGuard('Manager'), '/dashboard');
      expect(url(result)).toBe('/forbidden');
      expect(noticeFrom((result as RedirectCommand).navigationBehaviorOptions?.state)).toBe('mirror.MANAGER_ONLY.Detail');
      expect(noticeText(result)).toBe('This page is for the Claims Manager.');
    });

    it('a signed-out tab is sent to sign-in, not to /forbidden', () => {
      expect(url(run(roleGuard('Adjuster'), '/caseload/unassigned'))).toBe('/sign-in?returnUrl=%2Fcaseload%2Funassigned');
    });
  });

  describe('startRedirectGuard (FR-107)', () => {
    it('Adjuster → /caseload/mine', () => {
      store.signIn(session('Adjuster'));
      expect(url(run(startRedirectGuard, '/'))).toBe('/caseload/mine');
    });

    it('Manager → /caseload/open', () => {
      store.signIn(session('Manager'));
      expect(url(run(startRedirectGuard, '/'))).toBe('/caseload/open');
    });

    it('signed out → /sign-in (no returnUrl for the root)', () => {
      expect(url(run(startRedirectGuard, '/'))).toBe('/sign-in');
    });
  });

  describe('anonymousOnlyGuard', () => {
    it('lets a signed-out tab open the sign-in page', () => {
      expect(run(anonymousOnlyGuard, '/sign-in')).toBe(true);
    });

    it('sends a signed-in tab to its start page', () => {
      store.signIn(session('Manager'));
      expect(url(run(anonymousOnlyGuard, '/sign-in'))).toBe('/caseload/open');
    });

    it('discards an expired session and opens the sign-in page', () => {
      store.signIn(session('Adjuster', '2000-01-01T00:00:00Z'));
      expect(run(anonymousOnlyGuard, '/sign-in')).toBe(true);
      expect(store.session()).toBeNull();
    });
  });
});

describe('routes: the start route through the router', () => {
  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          // Stubs first: the router takes the first match, and the real '' shell's '**' child would lazy-load the shell.
          { path: 'caseload/mine', component: Blank },
          { path: 'caseload/open', component: Blank },
          { path: 'sign-in', component: Blank },
          ...routes,
        ]),
      ],
    });
  });

  afterEach(() => sessionStorage.clear());

  it('opens the Adjuster start page from ""', async () => {
    TestBed.inject(SessionStore).signIn(session('Adjuster'));
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/');
    expect(TestBed.inject(Router).url).toBe('/caseload/mine');
  });

  it('opens the sign-in page from "" when signed out', async () => {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/');
    expect(TestBed.inject(Router).url).toBe('/sign-in');
  });
});
