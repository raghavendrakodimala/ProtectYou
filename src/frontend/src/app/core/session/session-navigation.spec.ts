import { TestBed } from '@angular/core/testing';
import { RedirectCommand, Router, provideRouter } from '@angular/router';
import { MessageService } from '../i18n/message.service';
import {
  NOTICE_KEYS, noticeFrom, safeReturnUrl, sessionEndedRedirect, signInUrl, startPageFor,
} from './session-navigation';

describe('safeReturnUrl (SEC-15 open-redirect cases)', () => {
  it.each([
    '/caseload/mine',
    '/claims/UK-MOT-000123',
    '/claims/UK-MOT-000123/payments',
    '/caseload/open?tab=summary',
    '/claims/UK-MOT-000123#history',
    '/claims/UK%2DMOT',
  ])('accepts the relative app path %s', (url) => {
    expect(safeReturnUrl(url)).toBe(url);
  });

  it.each([
    ['empty', ''],
    ['protocol-relative', '//evil.example'],
    ['protocol-relative with path', '//evil.example/claims'],
    ['triple slash', '///evil.example'],
    ['double slash inside', '/claims//evil.example'],
    ['backslash', '/\\evil.example'],
    ['backslash inside', '/claims\\..\\x'],
    ['absolute http URL', 'https://evil.example/claims'],
    ['javascript scheme', 'javascript:alert(1)'],
    ['data scheme', 'data:text/html,x'],
    ['scheme after slash', '/javascript:alert(1)'],
    ['relative without slash', 'claims/UK-MOT-000123'],
    ['dot relative', './claims'],
    ['encoded double slash', '/%2F%2Fevil.example'],
    ['encoded backslash', '/%5Cevil.example'],
    ['encoded scheme colon', '/javascript%3Aalert(1)'],
    ['tab inside', '/\t/evil.example'],
    ['newline inside', '/claims\n/x'],
    ['leading space', ' /claims'],
    ['malformed percent-encoding', '/claims/%E0%A4%A'],
  ])('rejects %s', (_name, url) => {
    expect(safeReturnUrl(url)).toBeNull();
  });

  it('rejects null and undefined', () => {
    expect(safeReturnUrl(null)).toBeNull();
    expect(safeReturnUrl(undefined)).toBeNull();
  });
});

describe('session navigation helpers', () => {
  let router: Router;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
    router = TestBed.inject(Router);
  });

  it('start pages per role (FR-107)', () => {
    expect(startPageFor('Adjuster')).toBe('/caseload/mine');
    expect(startPageFor('Manager')).toBe('/caseload/open');
  });

  it('signInUrl keeps a safe returnUrl and drops an unsafe one, the root and the sign-in page', () => {
    expect(router.serializeUrl(signInUrl(router, '/claims/UK-MOT-000123'))).toBe(
      '/sign-in?returnUrl=%2Fclaims%2FUK-MOT-000123',
    );
    expect(router.serializeUrl(signInUrl(router, '//evil.example'))).toBe('/sign-in');
    expect(router.serializeUrl(signInUrl(router, '/'))).toBe('/sign-in');
    expect(router.serializeUrl(signInUrl(router, '/sign-in?returnUrl=%2Fx'))).toBe('/sign-in');
    expect(router.serializeUrl(signInUrl(router, null))).toBe('/sign-in');
  });

  it('sessionEndedRedirect carries mirror.UNAUTHENTICATED.Detail, whose text is the server English', () => {
    const redirect = sessionEndedRedirect(router, '/caseload/closed');
    expect(redirect).toBeInstanceOf(RedirectCommand);
    expect(router.serializeUrl(redirect.redirectTo)).toBe('/sign-in?returnUrl=%2Fcaseload%2Fclosed');
    const notice = noticeFrom(redirect.navigationBehaviorOptions?.state);
    expect(notice).toBe('mirror.UNAUTHENTICATED.Detail');
    expect(TestBed.inject(MessageService).t(notice!)).toBe('Your session has ended. Sign in again.');
  });

  it('noticeFrom accepts only the notice keys', () => {
    for (const k of NOTICE_KEYS) expect(noticeFrom({ notice: k })).toBe(k);
    expect(noticeFrom({ notice: 'enum.role.Manager' })).toBeNull();
    expect(noticeFrom({ notice: 'Your session has ended. Sign in again.' })).toBeNull();
    expect(noticeFrom(null)).toBeNull();
    expect(noticeFrom('mirror.UNAUTHENTICATED.Detail')).toBeNull();
  });

  it('each mirror value is the LLD-2.7 English of record, verbatim', () => {
    const m = TestBed.inject(MessageService);
    expect(m.t('mirror.UNAUTHENTICATED.Detail')).toBe('Your session has ended. Sign in again.');
    expect(m.t('mirror.ROLE_NOT_PERMITTED.Detail')).toBe('Claims Managers have view-only access.');
    expect(m.t('mirror.MANAGER_ONLY.Detail')).toBe('This page is for the Claims Manager.');
  });
});
