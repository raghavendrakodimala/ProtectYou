import { HttpClient, HttpContext, HttpErrorResponse, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { MatSnackBar } from '@angular/material/snack-bar';
import { Router, provideRouter } from '@angular/router';
import { apiPaths } from '../api/api-paths';
import { ERRORS_SHOWN_IN_PLACE } from '../command/errors-shown-in-place';
import { MessageService } from '../i18n/message.service';
import { Session } from '../models/api.models';
import { Refusal } from '../models/problem';
import { problemInterceptor, refusalOf } from './problem.interceptor';
import { noticeFrom } from './session-navigation';
import { SESSION_STORAGE_KEY, SessionStore } from './session.store';

@Component({ selector: 'app-blank', template: '' })
class Blank {}

const SESSION: Session = {
  accessToken: 'secret-token',
  expiresAt: '2999-01-01T00:00:00Z',
  user: { id: '33333333-3333-3333-3333-333333333333', username: 'adjuster.a', displayName: 'Adjuster A', role: 'Adjuster' },
};

const PROBLEM = { 'Content-Type': 'application/problem+json' };

const problem = (status: number, code: string, detail: string, extra: Record<string, unknown> = {}) => ({
  type: `https://protectyou.local/problems/${code.toLowerCase()}`,
  title: 'Title',
  status,
  detail,
  code,
  traceId: '0af7651916cd43dd8448eb211c80319c',
  ...extra,
});

describe('problemInterceptor', () => {
  let http: HttpClient;
  let controller: HttpTestingController;
  let router: Router;
  let store: SessionStore;
  let snackBar: MatSnackBar;

  beforeEach(async () => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: '**', component: Blank }]),
        provideHttpClient(withInterceptors([problemInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    http = TestBed.inject(HttpClient);
    controller = TestBed.inject(HttpTestingController);
    router = TestBed.inject(Router);
    store = TestBed.inject(SessionStore);
    snackBar = TestBed.inject(MatSnackBar);
    store.signIn(SESSION);
    await router.navigateByUrl('/claims/UK-MOT-000123/payments');
  });

  afterEach(() => {
    controller.verify();
    sessionStorage.clear();
  });

  /** Sends a request, answers it with an error, and returns what the caller receives. */
  const fail = (url: string, status: number, body: string | object, headers: Record<string, string> = PROBLEM, method = 'GET',
    context?: HttpContext) => {
    let received: unknown;
    http.request(method, url, { context }).subscribe({ error: (e: unknown) => (received = e) });
    controller.expectOne(url).flush(body, { status, statusText: 'Error', headers });
    return received;
  };

  it('converts a problem response to a typed Refusal, keeping status and headers', () => {
    const body = problem(409, 'INVALID_TRANSITION', 'This claim cannot do that now.', { allowedActions: ['Close'] });
    const error = fail(apiPaths.approve('UK-MOT-000123'), 409, body, { ...PROBLEM, ETag: '"7"' }, 'POST');
    expect(error).toBeInstanceOf(HttpErrorResponse);
    const http = error as HttpErrorResponse;
    expect(http.status).toBe(409);
    expect(http.headers.get('ETag')).toBe('"7"');
    const refusal: Refusal | null = refusalOf(error);
    expect(refusal).toEqual({
      code: 'INVALID_TRANSITION',
      status: 409,
      detail: 'This claim cannot do that now.',
      traceId: '0af7651916cd43dd8448eb211c80319c',
      extensions: { allowedActions: ['Close'] },
    });
  });

  it('leaves a non-problem error unchanged (no Refusal)', () => {
    const error = fail(apiPaths.reference, 502, 'Bad gateway', { 'Content-Type': 'text/plain' });
    expect(error).toBeInstanceOf(HttpErrorResponse);
    expect(refusalOf(error)).toBeNull();
  });

  it('other refusals are not handled globally: session kept, no navigation, no snackbar', () => {
    const navigate = vi.spyOn(router, 'navigateByUrl');
    const open = vi.spyOn(snackBar, 'open');
    fail(apiPaths.pickUp('UK-MOT-000123'), 403, problem(403, 'ROLE_NOT_PERMITTED', 'Claims Managers have view-only access.'), PROBLEM, 'POST');
    expect(store.isAuthenticated()).toBe(true);
    expect(navigate).not.toHaveBeenCalled();
    expect(open).not.toHaveBeenCalled();
  });

  it('401 from E01 (SIGN_IN_FAILED) is not handled globally: left to the sign-in form', () => {
    const navigate = vi.spyOn(router, 'navigateByUrl');
    const error = fail(apiPaths.signIn, 401, problem(401, 'SIGN_IN_FAILED', 'Sign-in failed. Check your details and try again.'), PROBLEM, 'POST');
    expect(refusalOf(error)?.code).toBe('SIGN_IN_FAILED');
    expect(store.session()).not.toBeNull();
    expect(sessionStorage.getItem(SESSION_STORAGE_KEY)).not.toBeNull();
    expect(navigate).not.toHaveBeenCalled();
  });

  it('401 from any other endpoint clears the session and goes to /sign-in?returnUrl=… with the session-ended text', async () => {
    const error = fail(apiPaths.claim('UK-MOT-000123'), 401, problem(401, 'UNAUTHENTICATED', 'Your session has ended. Sign in again.'));
    expect(refusalOf(error)?.code).toBe('UNAUTHENTICATED');
    expect(store.session()).toBeNull();
    expect(sessionStorage.getItem(SESSION_STORAGE_KEY)).toBeNull();
    await vi.waitFor(() => expect(router.url).toBe('/sign-in?returnUrl=%2Fclaims%2FUK-MOT-000123%2Fpayments'));
    const notice = noticeFrom(router.lastSuccessfulNavigation()?.extras.state);
    expect(notice).toBe('mirror.UNAUTHENTICATED.Detail');
    expect(TestBed.inject(MessageService).t(notice!)).toBe('Your session has ended. Sign in again.');
  });

  it('a 401 from another origin is not handled globally', () => {
    const navigate = vi.spyOn(router, 'navigateByUrl');
    fail('https://evil.example/api/me', 401, problem(401, 'UNAUTHENTICATED', 'x'));
    expect(store.session()).not.toBeNull();
    expect(navigate).not.toHaveBeenCalled();
  });

  it('500 on an unmarked request opens a snackbar with the traceId, text from common.unexpectedError', () => {
    const open = vi.spyOn(snackBar, 'open');
    const error = fail(apiPaths.caseloadMine, 500, problem(500, 'INTERNAL_ERROR', 'Something went wrong. Try again.'));
    expect(refusalOf(error)?.code).toBe('INTERNAL_ERROR');
    expect(open).toHaveBeenCalledTimes(1);
    expect(open.mock.calls[0][0]).toBe(
      'Something went wrong. Nothing was changed by this page. Reference: 0af7651916cd43dd8448eb211c80319c',
    );
    expect(store.isAuthenticated()).toBe(true);
  });

  it('the 500 snackbar has no duration and one action, common.close ("Close"), and no "Try again"', () => {
    const open = vi.spyOn(snackBar, 'open');
    fail(apiPaths.caseloadMine, 500, problem(500, 'INTERNAL_ERROR', 'Something went wrong. Try again.'));
    expect(open).toHaveBeenCalledTimes(1);
    const [, action, config] = open.mock.calls[0];
    expect(action).toBe(TestBed.inject(MessageService).t('common.close'));
    expect(action).toBe('Close');
    expect(config?.duration).toBeUndefined();
    const ref = open.mock.results[0].value as ReturnType<MatSnackBar['open']>;
    expect(ref.containerInstance.snackBarConfig.duration ?? 0).toBe(0);
    ref.dismiss();
  });

  it('500 on a request marked ERRORS_SHOWN_IN_PLACE opens no snackbar (shown in place), and still yields the Refusal', () => {
    const open = vi.spyOn(snackBar, 'open');
    const marked = new HttpContext().set(ERRORS_SHOWN_IN_PLACE, true);
    const error = fail(apiPaths.payments('UK-MOT-000123'), 500,
      problem(500, 'INTERNAL_ERROR', 'Something went wrong. Try again.'), PROBLEM, 'POST', marked);
    expect(refusalOf(error)?.code).toBe('INTERNAL_ERROR');
    expect(open).not.toHaveBeenCalled();
  });
});
