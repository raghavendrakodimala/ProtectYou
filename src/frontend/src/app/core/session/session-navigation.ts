import { RedirectCommand, Router, UrlTree } from '@angular/router';
import { MessageKey } from '../i18n/message-key';
import { Role } from '../models/api.models';

/**
 * Navigation helpers of the session (design: Angular "Routes and guards", "Refusal handling";
 * SEC-15). Guards and `problemInterceptor` share them, and the sign-in page (T9.06) uses
 * `safeReturnUrl` and `noticeFrom`.
 */

export const SIGN_IN_PATH = '/sign-in';
export const FORBIDDEN_PATH = '/forbidden';
export const RETURN_URL_PARAM = 'returnUrl';

/** Start page per role (FR-107): Adjuster → My open claims, Manager → Open claims. */
const START_PAGES: { readonly [R in Role]: string } = {
  Adjuster: '/caseload/mine',
  Manager: '/caseload/open',
};

export function startPageFor(role: Role): string {
  return START_PAGES[role];
}

/**
 * The texts a redirect may carry to the page it lands on, all mirrors of the server's English
 * (design: Angular "Screen text" mirrors table): session ended (AC-01.5) and the two role texts
 * of `roleGuard` (AC-04.2, AC-65.3). Only these keys are accepted back from navigation state.
 */
export const NOTICE_KEYS = [
  'mirror.UNAUTHENTICATED.Detail',
  'mirror.ROLE_NOT_PERMITTED.Detail',
  'mirror.MANAGER_ONLY.Detail',
] as const satisfies readonly MessageKey[];

export type NoticeKey = (typeof NOTICE_KEYS)[number];

/** Router navigation state carrying a notice key (never display text). */
export interface NoticeState {
  readonly notice: NoticeKey;
}

/** The notice key in a navigation state (`Navigation.extras.state` or `history.state`), if valid. */
export function noticeFrom(state: unknown): NoticeKey | null {
  if (typeof state !== 'object' || state === null) return null;
  const notice: unknown = (state as { notice?: unknown }).notice;
  return NOTICE_KEYS.find((k) => k === notice) ?? null;
}

/** Characters never accepted in a return URL: controls (incl. tab, newline) and whitespace. */
const UNSAFE_CHARACTERS = /[\u0000-\u001F\u007F\s]/u;

function decodedOnce(url: string): string | null {
  try {
    return decodeURIComponent(url);
  } catch {
    return null;
  }
}

function isRelativeAppPath(url: string): boolean {
  if (!url.startsWith('/') || url.startsWith('//')) return false;
  if (url.includes('//') || url.includes('\\')) return false;
  if (UNSAFE_CHARACTERS.test(url)) return false;
  // No scheme: no colon in the path part (app paths never contain one).
  const path = url.split(/[?#]/u, 1)[0] ?? '';
  return !path.includes(':');
}

/**
 * The `returnUrl` to follow after sign-in, or `null` (SEC-15): only a relative app path that
 * starts with a single `/`, contains no `//`, no `\` and no scheme, checked as given and once
 * percent-decoded. The caller follows it with `Router.navigateByUrl`, never `window.location`,
 * and otherwise goes to the start page.
 */
export function safeReturnUrl(raw: string | null | undefined): string | null {
  if (typeof raw !== 'string' || raw.length === 0) return null;
  const decoded = decodedOnce(raw);
  if (decoded === null) return null;
  return isRelativeAppPath(raw) && isRelativeAppPath(decoded) ? raw : null;
}

/** `/sign-in`, with `returnUrl` when the current URL is a safe app path other than the root. */
export function signInUrl(router: Router, returnUrl: string | null): UrlTree {
  const safe = safeReturnUrl(returnUrl);
  const keep = safe !== null && safe !== '/' && !safe.startsWith(SIGN_IN_PATH);
  return router.createUrlTree([SIGN_IN_PATH], keep ? { queryParams: { [RETURN_URL_PARAM]: safe } } : {});
}

/** The session-ended redirect (AC-01.5): `/sign-in?returnUrl=…` carrying `mirror.UNAUTHENTICATED.Detail`. */
export function sessionEndedRedirect(router: Router, returnUrl: string | null): RedirectCommand {
  const state: NoticeState = { notice: 'mirror.UNAUTHENTICATED.Detail' };
  return new RedirectCommand(signInUrl(router, returnUrl), { state });
}
