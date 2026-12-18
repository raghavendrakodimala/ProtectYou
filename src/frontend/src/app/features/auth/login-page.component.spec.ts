import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { MatSnackBar } from '@angular/material/snack-bar';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { ERRORS_SHOWN_IN_PLACE } from '../../core/command/errors-shown-in-place';
import { Session, SignInRequest } from '../../core/models/api.models';
import { problemInterceptor } from '../../core/session/problem.interceptor';
import { SESSION_STORAGE_KEY, SessionStore } from '../../core/session/session.store';
import { LoginPageComponent } from './login-page.component';

@Component({ selector: 'app-blank', template: '' })
class Blank {}

const signedIn = (role: 'Adjuster' | 'Manager'): Session => ({
  accessToken: 'token-1',
  expiresAt: '2999-01-01T00:00:00Z',
  user: { id: '11111111-1111-1111-1111-111111111111', username: 'adjuster.a', displayName: 'Adjuster A', role },
});

const PROBLEM = { 'Content-Type': 'application/problem+json' };

describe('LoginPageComponent (S-01)', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([problemInterceptor])),
        provideHttpClientTesting(),
        provideRouter([
          { path: 'sign-in', component: LoginPageComponent },
          { path: 'caseload/mine', component: Blank },
          { path: 'caseload/open', component: Blank },
          { path: 'claims/:claimNumber', component: Blank },
        ]),
      ],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    http.verify();
    sessionStorage.clear();
  });

  async function open(url = '/sign-in', state?: Record<string, unknown>) {
    const harness = await RouterTestingHarness.create();
    if (state) {
      await TestBed.inject(Router).navigateByUrl(url, { state });
      await harness.fixture.whenStable();
    } else {
      await harness.navigateByUrl(url);
    }
    const root = harness.routeNativeElement!;
    const inputs = root.querySelectorAll('input');
    const username = inputs[0] as HTMLInputElement;
    const password = inputs[1] as HTMLInputElement;
    const type = (input: HTMLInputElement, value: string) => {
      input.value = value;
      input.dispatchEvent(new Event('input'));
    };
    const submit = async () => {
      root.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
      await harness.fixture.whenStable();
    };
    return { harness, root, username, password, type, submit };
  }

  it('shows the demo banner and the demo account names, never a password, and no claim data (US-63, OQ-UI-05, AC-01.5)', async () => {
    const { root } = await open();
    const text = root.textContent ?? '';
    expect(text).toContain('DEMO ENVIRONMENT — NOT REAL SECURITY');
    expect(text).toContain('Accounts, claims and people are fictional.');
    expect(text).toContain('Do not enter real passwords or personal data.');
    expect(root.querySelector('.py-sign-in__accounts')?.textContent?.trim())
      .toBe('Demo accounts: adjuster.a · adjuster.b · manager');
    expect(root.querySelector('h1')?.textContent).toContain('ProtectYou Claims Workbench');
    http.expectNone(() => true);
  });

  it('labels the fields and the show-password toggle (aria-pressed)', async () => {
    const { root, password, harness } = await open();
    const labels = Array.from(root.querySelectorAll('mat-label')).map((l) => l.textContent?.trim());
    expect(labels).toEqual(['User name', 'Password']);
    expect(password.type).toBe('password');
    const toggle = root.querySelector('.py-sign-in__show-password') as HTMLButtonElement;
    expect(toggle.getAttribute('aria-label')).toBe('Show password');
    expect(toggle.getAttribute('aria-pressed')).toBe('false');
    toggle.click();
    await harness.fixture.whenStable();
    expect(toggle.getAttribute('aria-pressed')).toBe('true');
    expect(password.type).toBe('text');
  });

  it.each([
    ['Adjuster', '/caseload/mine'],
    ['Manager', '/caseload/open'],
  ] as const)('signs in with E01, keeps the session for this tab and opens the %s start page (AC-01.1, AC-01.2)', async (role, start) => {
    const { username, password, type, submit, root, harness } = await open();
    type(username, 'adjuster.a');
    type(password, 'secret');
    await submit();
    expect(root.querySelector('.py-sign-in__submit')?.textContent?.trim()).toBe('Signing in…');
    const req = http.expectOne('/api/auth/sign-in');
    expect(req.request.method).toBe('POST');
    expect(req.request.body as SignInRequest).toEqual({ username: 'adjuster.a', password: 'secret' });
    req.flush(signedIn(role));
    await harness.fixture.whenStable();
    expect(JSON.parse(sessionStorage.getItem(SESSION_STORAGE_KEY)!)).toEqual(signedIn(role));
    expect(TestBed.inject(Router).url).toBe(start);
  });

  it('returns to a safe returnUrl after sign-in (deep link)', async () => {
    const { username, password, type, submit, harness } = await open('/sign-in?returnUrl=%2Fclaims%2FUK-MOT-000123');
    type(username, 'adjuster.a');
    type(password, 'secret');
    await submit();
    http.expectOne('/api/auth/sign-in').flush(signedIn('Adjuster'));
    await harness.fixture.whenStable();
    expect(TestBed.inject(Router).url).toBe('/claims/UK-MOT-000123');
  });

  it('ignores an unsafe returnUrl and opens the start page (SEC-15)', async () => {
    const { username, password, type, submit, harness } = await open('/sign-in?returnUrl=%2F%2Fevil.example');
    type(username, 'adjuster.a');
    type(password, 'secret');
    await submit();
    http.expectOne('/api/auth/sign-in').flush(signedIn('Adjuster'));
    await harness.fixture.whenStable();
    expect(TestBed.inject(Router).url).toBe('/caseload/mine');
  });

  it('shows a sign-in failure in place with the server detail verbatim, focuses it, clears the password and keeps the user name (AC-01.3)', async () => {
    const { username, password, type, submit, root, harness } = await open();
    type(username, 'adjuster.a');
    type(password, 'wrong');
    await submit();
    http.expectOne('/api/auth/sign-in').flush(
      { code: 'SIGN_IN_FAILED', status: 401, title: 'Sign-in failed', detail: 'Sign-in failed. Check your details and try again.', traceId: 't-1' },
      { status: 401, statusText: 'Unauthorized', headers: PROBLEM },
    );
    await harness.fixture.whenStable();
    const alert = root.querySelector('[role="alert"]') as HTMLElement;
    expect(alert.querySelector('.py-sign-in__alert-text')?.textContent?.trim()).toBe('Sign-in failed. Check your details and try again.');
    expect(document.activeElement).toBe(alert);
    expect(password.value).toBe('');
    expect(username.value).toBe('adjuster.a');
    expect(TestBed.inject(SessionStore).session()).toBeNull();
    expect(TestBed.inject(Router).url).toBe('/sign-in');
    expect(root.querySelector('.py-sign-in__submit')?.textContent?.trim()).toBe('Sign in');
  });

  it('marks E01 ERRORS_SHOWN_IN_PLACE (code audit T9.06 G4)', async () => {
    const { username, password, type, submit } = await open();
    type(username, 'adjuster.a');
    type(password, 'secret');
    await submit();
    const req = http.expectOne('/api/auth/sign-in');
    expect(req.request.context.get(ERRORS_SHOWN_IN_PLACE)).toBe(true);
    req.flush(signedIn('Adjuster'));
  });

  it.each([
    [429, 'RATE_LIMITED', 'Too many requests. Wait a moment and try again.'],
    [500, 'INTERNAL_ERROR', 'Something went wrong on our side.'],
    [504, 'REQUEST_TIMEOUT', 'The request took too long.'],
  ] as const)('shows any other typed refusal (%s) with its detail in the same alert, and no global snackbar (G4)', async (status, code, detail) => {
    const snackBar = vi.spyOn(TestBed.inject(MatSnackBar), 'open');
    const { username, password, type, submit, root, harness } = await open();
    type(username, 'adjuster.a');
    type(password, 'secret');
    await submit();
    http.expectOne('/api/auth/sign-in').flush(
      { code, status, title: 'Refused', detail, traceId: 't-2' },
      { status, statusText: 'Error', headers: PROBLEM },
    );
    await harness.fixture.whenStable();
    const alert = root.querySelector('[role="alert"]') as HTMLElement;
    expect(alert.querySelector('.py-sign-in__alert-text')?.textContent?.trim()).toBe(detail);
    expect(document.activeElement).toBe(alert);
    expect(password.value).toBe('');
    expect(snackBar).not.toHaveBeenCalled();
  });

  const untyped: [string, ProgressEvent | string, { status: number; statusText: string }][] = [
    ['status 0 (network)', new ProgressEvent('error'), { status: 0, statusText: 'Unknown Error' }],
    ['a non-problem body', 'Bad gateway', { status: 502, statusText: 'Bad Gateway' }],
  ];
  it.each(untyped)('shows "Couldn\'t reach the server…" for a failure without a typed refusal (%s), and no snackbar (G4)', async (_name, body, opts) => {
    const snackBar = vi.spyOn(TestBed.inject(MatSnackBar), 'open');
    const { username, password, type, submit, root, harness } = await open();
    type(username, 'adjuster.a');
    type(password, 'secret');
    await submit();
    const req = http.expectOne('/api/auth/sign-in');
    if (body instanceof ProgressEvent) req.error(body, opts);
    else req.flush(body, opts);
    await harness.fixture.whenStable();
    const alert = root.querySelector('[role="alert"]') as HTMLElement;
    expect(alert.querySelector('.py-sign-in__alert-text')?.textContent?.trim())
      .toBe("Couldn't reach the server. Check your connection and try again.");
    expect(document.activeElement).toBe(alert);
    expect(snackBar).not.toHaveBeenCalled();
    expect(root.querySelector('.py-sign-in__submit')?.textContent?.trim()).toBe('Sign in');
  });

  it('ignores a second press while signing in', async () => {
    const { username, password, type, submit } = await open();
    type(username, 'adjuster.a');
    type(password, 'secret');
    await submit();
    await submit();
    http.expectOne('/api/auth/sign-in').flush(signedIn('Adjuster'));
  });

  it('shows "Your session has ended. Sign in again." carried in navigation state (AC-01.5)', async () => {
    const { root } = await open('/sign-in', { notice: 'mirror.UNAUTHENTICATED.Detail' });
    expect(root.querySelector('.py-sign-in__notice')?.textContent?.trim()).toBe('Your session has ended. Sign in again.');
  });

  it('shows no notice for text or an unlisted key in navigation state', async () => {
    const { root } = await open('/sign-in', { notice: 'Injected text' });
    expect(root.querySelector('.py-sign-in__notice')).toBeNull();
  });
});
