/** Shared constants for every G10 spec. No secret is stored here. */
export const BASE_URL = 'http://localhost:5080';

export type DemoUser = 'adjuster.a' | 'adjuster.b' | 'manager';
export const USERS: readonly DemoUser[] = ['adjuster.a', 'adjuster.b', 'manager'];

/** The public demo password is supplied as `Demo__Password` (same source as the host's `Demo:Password`). */
export function demoPassword(): string {
  const value = process.env['Demo__Password'];
  if (!value) {
    throw new Error('Set the Demo__Password environment variable (the host needs it too) before running Playwright.');
  }
  return value;
}

/** LD-20 CSP of every `index.html` response (design Security "Other controls"). */
export const LD20_CSP =
  "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; font-src 'self'; img-src 'self' data:; connect-src 'self'; object-src 'none'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'";
