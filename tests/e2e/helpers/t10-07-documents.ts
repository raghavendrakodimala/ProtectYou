/**
 * Helpers for T10.07 (documents and messages) and T10.08 (accessibility, keyboard, motion).
 *
 * Test, expect, display text (`t`, exported here as `en`), the sign-in and the RATE-HEADROOM watcher come from the
 * T10.01 harness (`../fixtures`). Only task-specific helpers live here.
 */
import type { Page } from '@playwright/test';
import { expect, signInAs, t, type DemoUser } from '../fixtures';

export { expect };
export { test } from '../fixtures';

/** Looks up a dotted key in en.json and fills `{name}` placeholders. Throws on a missing key. */
export const en = t;

export type Account = DemoUser;

/** Signs in through the sign-in page (S-01) and waits for the start page. */
export const signIn = signInAs;

/** Opens a claim page directly (deep link; the session is per browser tab, so sign in on the same page first). */
export async function openClaim(page: Page, claimNumber: string, section = 'summary'): Promise<void> {
  await page.goto(`/claims/${claimNumber}/${section}`);
  await expect(page.getByRole('heading', { level: 1, name: new RegExp(claimNumber) })).toBeVisible();
}

/** The section tab (a `role="tab"` link) by its catalogue label, with or without a count. */
export function sectionTab(page: Page, key: 'documents' | 'messages' | 'notes') {
  const label = en(`claim.tabs.${key}`);
  return page.getByRole('tab', { name: new RegExp(`^${label}( \\(\\d+\\))?`) });
}

/** The number in a tab label "Documents (3)", or `null` while the tab shows no count. */
export async function tabCount(page: Page, key: 'documents' | 'messages' | 'notes'): Promise<number | null> {
  // includeHidden: a modal dialog makes the page behind it aria-hidden, and the count is still read while one is open.
  const label = en(`claim.tabs.${key}`);
  const tab = page.getByRole('tab', { name: new RegExp(`^${label}( \\(\\d+\\))?`), includeHidden: true });
  const text = (await tab.innerText()).replace(/\s+/g, ' ');
  const match = /\((\d+)\)/.exec(text);
  return match ? Number(match[1]) : null;
}

/** A unique file name per run, so repeated runs never collide and assertions never depend on absolute counts. */
export function uniqueName(stem: string, extension: string): string {
  return `${stem}-${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 6)}.${extension}`;
}

/** A file of an exact size whose leading bytes match its type (the server checks content, not the browser's type). */
export function fileOfSize(name: string, bytes: number, kind: 'pdf' | 'png' | 'jpg' | 'heic' | 'docx' | 'zip') {
  const heads: Record<typeof kind, { mime: string; head: Buffer }> = {
    pdf: { mime: 'application/pdf', head: Buffer.from('%PDF-1.4\n') },
    png: { mime: 'image/png', head: Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]) },
    jpg: { mime: 'image/jpeg', head: Buffer.from([0xff, 0xd8, 0xff, 0xe0]) },
    heic: { mime: 'image/heic', head: Buffer.from('\0\0\0\x18ftypheic') },
    docx: { mime: 'application/vnd.openxmlformats-officedocument.wordprocessingml.document', head: Buffer.from('PK\x03\x04') },
    zip: { mime: 'application/zip', head: Buffer.from('PK\x03\x04') },
  };
  const { mime, head } = heads[kind];
  const buffer = Buffer.alloc(bytes);
  head.copy(buffer);
  return { name, mimeType: mime, buffer };
}

export const MEGABYTE = 1024 * 1024;
/** NFR-12j and AC-44.2: the limit in bytes (10 x 1,048,576). */
export const LIMIT_BYTES = 10 * MEGABYTE;
