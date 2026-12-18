/**
 * Same-origin `/api` test shared by both interceptors (design: Security "Per-tab session", FR-05,
 * DOM-65; Angular "Screen text" "Language on the wire and in the page"). The bearer token and
 * `Accept-Language` go only to the app's own `/api` paths, never to another origin.
 */

const API_PREFIX = '/api';

/** The request URL resolved against the page, or `null` when it cannot be parsed. */
export function resolveRequestUrl(url: string, document: Document): URL | null {
  try {
    return new URL(url, document.baseURI);
  } catch {
    return null;
  }
}

/** True only for a URL on the page's own origin whose path is `/api` or under `/api/`. */
export function isSameOriginApi(url: string, document: Document): boolean {
  const resolved = resolveRequestUrl(url, document);
  if (!resolved) return false;
  const page = resolveRequestUrl(document.baseURI, document);
  if (!page || resolved.origin !== page.origin) return false;
  return resolved.pathname === API_PREFIX || resolved.pathname.startsWith(`${API_PREFIX}/`);
}

/** True when the URL is the same-origin path `path` (for example E01 `/api/auth/sign-in`). */
export function isSameOriginPath(url: string, path: string, document: Document): boolean {
  if (!isSameOriginApi(url, document)) return false;
  return resolveRequestUrl(url, document)?.pathname === path;
}
