import { DOCUMENT, inject } from '@angular/core';
import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { MatSnackBar } from '@angular/material/snack-bar';
import { Router } from '@angular/router';
import { catchError, throwError } from 'rxjs';
import { apiPaths } from '../api/api-paths';
import { ERRORS_SHOWN_IN_PLACE } from '../command/errors-shown-in-place';
import { MessageService } from '../i18n/message.service';
import { Refusal } from '../models/problem';
import { isSameOriginApi, isSameOriginPath } from './same-origin-api';
import { SIGN_IN_PATH, sessionEndedRedirect } from './session-navigation';
import { SessionStore } from './session.store';

const PROBLEM_JSON = 'application/problem+json';

/** RFC 9457 members that are not extensions (`traceId` and `code` are fields of `Refusal`). */
const STANDARD_MEMBERS = new Set(['type', 'title', 'status', 'detail', 'instance', 'code', 'traceId']);

/** The typed refusal of an `application/problem+json` error response, or `null` for any other error. */
export function toRefusal(error: HttpErrorResponse): Refusal | null {
  const contentType = error.headers.get('Content-Type') ?? '';
  if (!contentType.toLowerCase().includes(PROBLEM_JSON)) return null;
  const body: unknown = error.error;
  if (typeof body !== 'object' || body === null || Array.isArray(body)) return null;
  const problem = body as Record<string, unknown>;
  if (typeof problem['code'] !== 'string') return null;
  const extensions: Record<string, unknown> = {};
  for (const [name, value] of Object.entries(problem)) {
    if (!STANDARD_MEMBERS.has(name)) extensions[name] = value;
  }
  return {
    code: problem['code'],
    status: typeof problem['status'] === 'number' ? problem['status'] : error.status,
    detail: typeof problem['detail'] === 'string' ? problem['detail'] : '',
    traceId: typeof problem['traceId'] === 'string' ? problem['traceId'] : '',
    extensions,
  };
}

/** The `Refusal` an error carries after `problemInterceptor`, or `null` (network failure, other error). */
export function refusalOf(error: unknown): Refusal | null {
  if (!(error instanceof HttpErrorResponse)) return null;
  const body: unknown = error.error;
  if (typeof body !== 'object' || body === null) return null;
  const r = body as Partial<Refusal>;
  return typeof r.code === 'string' && typeof r.status === 'number' && typeof r.detail === 'string' &&
    typeof r.traceId === 'string' && typeof r.extensions === 'object' && r.extensions !== null
    ? (body as Refusal)
    : null;
}

/**
 * Refusal handling (design: Angular "Refusal handling"; SAR-1-16 (e); AC-01.5; SEC-15).
 * Converts a problem response to a typed `Refusal` (rethrown as the `error` of an
 * `HttpErrorResponse` that keeps status and headers) and acts globally on same-origin `/api`
 * responses only for: 401 from any endpoint except E01 (clear the session, go to
 * `/sign-in?returnUrl=…` with `mirror.UNAUTHENTICATED.Detail`), and 500 (snackbar with `traceId`).
 * The 500 snackbar has no duration and one action, `common.close`, so it stays until the user
 * dismisses it (keyboard too); it has no "Try again" (code audit T9.04). It is skipped for a request
 * marked `ERRORS_SHOWN_IN_PLACE` (commands and read stores show their failure in place; R1-12,
 * R2-2): that token is the only condition. Every other refusal is left to the caller to render in place.
 */
export const problemInterceptor: HttpInterceptorFn = (req, next) => {
  const document = inject(DOCUMENT);
  const session = inject(SessionStore);
  const router = inject(Router);
  const snackBar = inject(MatSnackBar);
  const m = inject(MessageService);

  return next(req).pipe(
    catchError((error: unknown) => {
      if (!(error instanceof HttpErrorResponse)) return throwError(() => error);
      const refusal = toRefusal(error);
      const typed = refusal === null ? error : new HttpErrorResponse({
        error: refusal,
        headers: error.headers,
        status: error.status,
        statusText: error.statusText,
        url: error.url ?? undefined,
      });

      if (isSameOriginApi(req.url, document)) {
        if (error.status === 401 && !isSameOriginPath(req.url, apiPaths.signIn, document)) {
          session.clear();
          const current = router.url;
          if (!current.startsWith(SIGN_IN_PATH)) {
            const redirect = sessionEndedRedirect(router, current);
            void router.navigateByUrl(redirect.redirectTo, redirect.navigationBehaviorOptions);
          }
        } else if (error.status === 500 && !req.context.get(ERRORS_SHOWN_IN_PLACE)) {
          snackBar.open(m.t('common.unexpectedError', { traceId: refusal?.traceId ?? '' }), m.t('common.close'));
        }
      }
      return throwError(() => typed);
    }),
  );
};
